using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Buried under snow or rubble (request 125; SRD Avalanches / Cave-ins, Frostburn's Iceberg). Under the tabletop rules
/// a buried creature can't move and, every minute (ten rounds), takes 1d6 nonlethal damage; once it is unconscious it
/// makes a DC 15 Constitution check each minute or takes 1d6 lethal damage. While it is awake it tries to get out with a
/// DC 25 Strength check each minute. Others dig it out: each minute of digging clears five times the digger's heavy load
/// (encumbrance.2da Heavy for its Strength), twice that with tools; when the weight over it is gone it is free.
/// Death, leaving the area or <see cref="Free"/> ends it. The classic rules: knocked down for a round and slowed for a minute.
/// </summary>
public static class ForkBury
{
    /// <summary>The tag of the effect that holds the buried creature in place.</summary>
    public const string Tag = "OW_BURIED";
    /// <summary>Creature int: what it is buried under (0 snow, 1 rubble; the caller's own numbers beyond that).</summary>
    public const string KindLocal = "OW_BURIED_KIND";
    /// <summary>Creature int: pounds still over it; 0 or unset when it isn't buried.</summary>
    public const string LeftLocal = "OW_BURIED_LEFT";
    const string AreaLocal = "OW_BURIED_AREA";
    public const int Snow = 0, Rubble = 1;
    public const float MinuteSeconds = 60;
    const int ConDc = 15, StrDc = 25, HandsTimes = 5;

    public static bool Buried(Creature c) => c.Locals.Ints.GetValueOrDefault(LeftLocal) > 0;

    /// <summary>
    /// Buries <paramref name="c"/> under <paramref name="pounds"/> of <paramref name="kind"/>. Under the classic rules it is
    /// knocked down for a round and slowed for a minute instead. False when it can't be (dead, no area, no weight).
    /// </summary>
    public static bool Bury(World w, Creature c, int kind, int pounds)
    {
        if (c.IsDead || c.IsDestroyed || c.Area == null || pounds <= 0) return false;
        var fx = w.System<EffectSystem>();
        var k = EffectConstants.Of(w);
        if (!ForkClassRules.Pnp(w))
        {
            fx.Apply(new Effect { Type = k.Knockdown, SubType = k.Extraordinary, Creator = c.Id, Tag = Tag }, k.Temporary, c, CombatSystem.RoundSeconds);
            fx.Apply(new Effect { Type = k["EFFECT_TYPE_SLOW"], SubType = k.Extraordinary, Creator = c.Id, Tag = Tag }, k.Temporary, c, MinuteSeconds);
            return true;
        }
        bool was = Buried(c);
        c.Locals.Ints[KindLocal] = kind;
        c.Locals.Ints[LeftLocal] = Math.Max(pounds, c.Locals.Ints.GetValueOrDefault(LeftLocal));
        c.Locals.Ints[AreaLocal] = (int)c.Area.Id;
        if (!c.Effects.Any(e => e.Tag == Tag))
            fx.Apply(new Effect { Type = k["EFFECT_TYPE_CUTSCENEIMMOBILIZE"], SubType = k.Extraordinary, Creator = c.Id, Tag = Tag }, k.Permanent, c, 0);
        ActionQueues.Clear(w, c);
        if (!was) Schedule(w, c.Id);
        return true;
    }

    static void Schedule(World w, uint id) => w.After(MinuteSeconds, () =>
    {
        if (w.Get<Creature>(id) is { } c && Minute(w, c)) Schedule(w, id);
    });

    /// <summary>
    /// One minute under the snow: the nonlethal damage, the Constitution check once unconscious, the Strength check to get
    /// out while awake. True while it is still buried.
    /// </summary>
    public static bool Minute(World w, Creature c)
    {
        if (!Buried(c)) return false;
        if (c.IsDead || c.IsDestroyed || c.Area == null || (int)c.Area.Id != c.Locals.Ints.GetValueOrDefault(AreaLocal))
        {
            Free(w, c);
            return false;
        }
        var dice = w.System<CombatSystem>().Dice;
        bool awake = Nonlethal.Of(c) <= HitPoints.Current(c);
        Nonlethal.Add(w, c, dice.Roll(6));
        if (!awake && dice.Roll(20) + Mod(w, c, NwRules.AbilityCon) < ConDc)
            HitPoints.Damage(w, c, GameObject.InvalidId, new Dictionary<int, int> { [1] = dice.Roll(6) }, 0, ignoreReductions: true);
        if (c.IsDead) { Free(w, c); return false; }
        if (Nonlethal.Of(c) <= HitPoints.Current(c) && dice.Roll(20) + Mod(w, c, NwRules.AbilityStr) >= StrDc)
        {
            Free(w, c);
            return false;
        }
        return true;
    }

    static int Mod(World w, Creature c, int ability) =>
        CreatureRules.Modifier(CreatureRules.AbilityScore(w, c, ability)) + ForkClassRules.AbilityCheckPenalty(c);

    /// <summary>Pounds one minute of digging clears: five times the digger's heavy load, twice that with tools.</summary>
    public static int DigPounds(World w, Creature digger, bool tools)
    {
        var t = w.Resources.TwoDA("encumbrance");
        int str = Math.Clamp(w.Inventory.Rules.CarryStrength(digger), 0, Math.Max(0, t.RowCount - 1));
        int heavy = t.GetInt(str, "Heavy", 0) / 10;
        return heavy * HandsTimes * (tools ? 2 : 1);
    }

    /// <summary>
    /// <paramref name="digger"/> spends a minute digging <paramref name="buried"/> out. Returns the pounds still over it
    /// (0 = free), or -1 when it isn't buried or the digger can't dig (dead, buried itself, elsewhere).
    /// </summary>
    public static int Dig(World w, Creature digger, Creature buried, bool tools)
    {
        if (!Buried(buried) || digger.IsDead || Buried(digger) || digger.Area == null || digger.Area != buried.Area) return -1;
        int left = Math.Max(0, buried.Locals.Ints[LeftLocal] - DigPounds(w, digger, tools));
        if (left == 0) Free(w, buried);
        else buried.Locals.Ints[LeftLocal] = left;
        return left;
    }

    /// <summary>Lets the creature out.</summary>
    public static void Free(World w, Creature c)
    {
        c.Locals.Ints.Remove(LeftLocal);
        c.Locals.Ints.Remove(KindLocal);
        c.Locals.Ints.Remove(AreaLocal);
        w.System<EffectSystem>().RemoveWhere(c, e => e.Tag == Tag);
    }
}
