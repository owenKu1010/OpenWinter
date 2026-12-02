using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Consecrate and desecrate as the engine sees them (接口 228, 229). Both rule sets.
/// <list type="bullet">
/// <item>Desecrated: a creature carries an effect of PRC desecrate (spell 2342, 3987, 3988, or tagged EFFECT_DESECRATE_AURA):
/// it stands in the area or was its target.</item>
/// <item>A consecrating presence: a living creature with Consecrated Presence (feat 27050) that isn't desecrated (Complete
/// Divine p.58: entering a desecrated area, or being targeted by desecrate, suppresses it).</item>
/// <item>Undead creation blocked (PH p.212 consecrate): inside a consecrate area (spell 2167) or within 20 feet of a
/// consecrating presence, no undead can be created or summoned. The engine checks every summoning effect (EffectSummonCreature):
/// an undead creature that would appear there doesn't, and its master is told. Scripts that raise undead some other way
/// (CreateObject) ask OW_UndeadCreationBlocked(location) first.</item>
/// </list>
/// </summary>
public static class ForkConsecration
{
    public const int SpellConsecrate = 2167, SpellDesecrate = 2342, SpellDesecrate100 = 3987, SpellDesecrate20 = 3988;
    public const int FeatConsecratedPresence = 27050;
    public const string DesecrateTag = "EFFECT_DESECRATE_AURA";
    public const string Refusal = "这里被祝圣了，不死生物无法出现。";
    const float Reach = 20 * 0.3048f;

    static bool IsDesecrate(Effect e) =>
        e.SpellId is SpellDesecrate or SpellDesecrate100 or SpellDesecrate20 || e.Tag == DesecrateTag;

    /// <summary>Whether a desecrate effect is on the creature.</summary>
    public static bool Desecrated(GameObject? c)
    {
        if (c == null || c.Effects.Count == 0) return false;
        foreach (var e in c.Effects)
            foreach (var leaf in e.Leaves)
                if (IsDesecrate(leaf)) return true;
        return false;
    }

    /// <summary>The bonus desecrate gives an undead creature (its attack increase), 0 if none.</summary>
    public static int DesecrateBonus(GameObject? c)
    {
        int best = 0;
        if (c == null) return 0;
        foreach (var e in c.Effects)
            foreach (var leaf in e.Leaves)
                if (leaf.Type == NwRules.EffectAttackIncrease && IsDesecrate(leaf)) best = Math.Max(best, leaf.Ints[0]);
        return best;
    }

    /// <summary>
    /// The Consecrated Presence holders within 20 feet of a point (not the subject itself): whether one is consecrating
    /// and whether one is held down by desecration.
    /// </summary>
    public static (bool Consecrating, bool Suppressed) PresenceNear(World w, Area? area, Vector3 pos, GameObject? except = null)
    {
        bool consecrating = false, suppressed = false;
        if (area == null) return (false, false);
        foreach (var o in area.Objects)
            if (o is Creature { IsDead: false, IsDestroyed: false } other && other != except
                && Vector3.Distance(other.Position, pos) <= Reach && CreatureRules.HasFeat(w, other, FeatConsecratedPresence, ignoreUses: true))
            {
                if (Desecrated(other)) suppressed = true; else consecrating = true;
            }
        return (consecrating, suppressed);
    }

    static bool InConsecrateArea(Area area, Vector3 pos)
    {
        foreach (var o in area.Objects)
            if (o is AreaOfEffect { IsDestroyed: false } aoe && aoe.SpellId == SpellConsecrate && aoe.Contains(pos)) return true;
        return false;
    }

    /// <summary>Whether something in the area could block undead creation (a cheap check before the real one).</summary>
    public static bool AnyGuard(World w, Area area)
    {
        foreach (var o in area.Objects)
            if (o is AreaOfEffect { IsDestroyed: false, SpellId: SpellConsecrate }
                || o is Creature { IsDead: false } c && CreatureRules.HasFeat(w, c, FeatConsecratedPresence, ignoreUses: true))
                return true;
        return false;
    }

    /// <summary>Whether undead can't be created or summoned at this point.</summary>
    public static bool UndeadCreationBlocked(World w, Area? area, Vector3 pos) =>
        area != null && (InConsecrateArea(area, pos) || PresenceNear(w, area, pos).Consecrating);

    /// <summary>UndeadCreationBlocked (push the location; pops OW_YES, then 1 or 0).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "UndeadCreationBlocked")]
    static void BlockedCall(Nwnx.NwnxCall n)
    {
        var l = n.PopLocation();
        bool blocked = n.World.Get(l.Area) is Area area && UndeadCreationBlocked(n.World, area, l.Position);
        n.Push(blocked ? 1 : 0);
        n.Push(1);
    }
}
