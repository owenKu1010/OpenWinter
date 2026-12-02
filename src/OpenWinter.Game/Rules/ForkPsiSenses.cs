using System.Globalization;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 175: an energized natural weapon (XPH Claw of Energy) and sight that illusions can't mislead (XPH Steadfast
/// Perception). Both rules sets.
/// <list type="bullet">
/// <item>Energy strike: an effect on the attacker tagged <see cref="StrikeTag"/>DAMAGETYPE (cold 32, electricity 256,
/// fire 128...) energizes its natural weapons (creature weapons); the weapon item's local int <see cref="StrikeTag"/>
/// (without the trailing _) = the damage type energizes that weapon, whatever it is. A hit deals 1d6 more of that
/// energy; a critical hit 1d10 more again, 2d10 with a x3 multiplier, 3d10 with x4 (and so on). Not multiplied on a
/// critical. With several such effects only the newest counts (the newer manifestation supersedes the older).</item>
/// <item>Steadfast sight: the creature's local int <see cref="SteadfastName"/>, or an effect tagged with it: immune to
/// figments and glamers. Invisibility (not magical darkness) doesn't hide anything from it, and concealment from an
/// illusion spell (spells.2da School I: blur, displacement) doesn't make it miss. Scripts can ask for it
/// (OpenWinter.SteadfastSight) for figments the engine doesn't know of (mirror image's images).</item>
/// <item>接口 195, a psionic static field (XPH Catapsi; tabletop rules only, the classic rules keep a module's own
/// scripts): the field's scripts leave the creature's local int <see cref="StaticDcName"/> (the Will DC) and local object
/// <see cref="StaticByName"/> (whose field it is). Each manifestation of anyone else in it first rolls a Will save; a
/// failed one costs 4 points more, and if the manifester can't pay them, or the cost would pass its manifester level,
/// the manifestation fails and nothing is spent. Overlapping fields don't stack: one DC, one surcharge.</item>
/// </list>
/// </summary>
public static class ForkPsiSenses
{
    public const string StrikeTag = "OW_ENERGY_STRIKE_", SteadfastName = "OW_STEADFAST_SIGHT";
    const string StrikeLocal = "OW_ENERGY_STRIKE";

    /// <summary>The energy a hit with this weapon adds (DAMAGE_TYPE_*), or 0: the item's own local, else the attacker's newest effect for a natural weapon.</summary>
    public static int StrikeType(Creature attacker, Item? weapon, bool natural)
    {
        if (weapon != null && weapon.Locals.Ints.GetValueOrDefault(StrikeLocal) is > 0 and var own) return own;
        if (!natural) return 0;
        for (int i = attacker.Effects.Count - 1; i >= 0; i--)
        {
            string tag = attacker.Effects[i].Tag;
            if (tag.Length > StrikeTag.Length && tag.StartsWith(StrikeTag, StringComparison.Ordinal)
                && int.TryParse(tag.AsSpan(StrikeTag.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int type) && type > 0)
                return type;
        }
        return 0;
    }

    /// <summary>Adds an energized weapon's damage to a hit: 1d6, and (multiplier − 1)d10 more on a critical hit.</summary>
    public static void AddStrike(AttackContext a, DamageRoll d, bool critical, int multiplier)
    {
        int type = StrikeType(a.Attacker, a.Weapon, a.CreatureWeapon);
        if (type <= 0) return;
        d.Add(type, a.Dice.Roll(1, 6));
        if (critical && multiplier > 1) d.Add(type, a.Dice.Roll(multiplier - 1, 10));
    }

    public const string StaticDcName = "OW_PSI_STATIC_DC", StaticByName = "OW_PSI_STATIC_BY";
    public const int StaticExtra = 4;

    /// <summary>
    /// Asks a power about to be manifested for a static field's surcharge: false when the manifestation fails (the
    /// manifester can't pay or would pass its limit), else true, with <see cref="StaticExtra"/> added to the slot's
    /// points after a failed Will save.
    /// </summary>
    public static bool PayStatic(World w, Creature c, Spells.SpellSlot slot, Func<int, int>? random = null)
    {
        if (slot.Kind != Spells.SlotKind.Power || !ForkClassRules.Pnp(w)) return true;
        int dc = c.Locals.Ints.GetValueOrDefault(StaticDcName);
        if (dc <= 0) return true;
        uint by = c.Locals.Objects.GetValueOrDefault(StaticByName, GameObject.InvalidId);
        if (by == c.Id) return true;                                     // the field's own manifester
        if (CreatureRules.RollSave(w, c, NwRules.SaveWill, dc, NwRules.SaveTypeAll, w.Get(by), random) != CreatureRules.SaveFailed) return true;
        int cost = slot.Points + StaticExtra;
        if (cost > slot.CasterLevel || cost > ForkPsionics.PointsLeft(w, c)) return false;
        slot.Points = cost;
        return true;
    }

    /// <summary>Whether the creature's sight is immune to figments and glamers.</summary>
    public static bool SteadfastSight(GameObject c) =>
        c.Locals.Ints.GetValueOrDefault(SteadfastName) != 0
        || c.Effects.Any(e => e.Tag.StartsWith(SteadfastName, StringComparison.Ordinal));

    /// <summary>Whether a concealment effect comes from an illusion spell (spells.2da School I), which steadfast sight ignores.</summary>
    public static bool IllusionConcealment(World w, Effect e) =>
        e.SpellId >= 0 && w.Resources.TwoDA("spells").Get(e.SpellId, "School").Trim().Equals("I", StringComparison.OrdinalIgnoreCase);

    /// <summary>SteadfastSight (push the creature; pops 1 when its sight is immune to figments and glamers, 2 when not).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "SteadfastSight")]
    static void SteadfastCall(Nwnx.NwnxCall n) => n.Push(n.PopObject() is { } c && SteadfastSight(c) ? 1 : 2);

    /// <summary>PsionicPowerLost (push the creature, the power's spells.2da row; pops 1 when a negative level has taken it for now, 2 when not).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "PsionicPowerLost")]
    static void PowerLostCall(Nwnx.NwnxCall n)
    {
        int spell = n.PopInt();
        n.Push(n.PopObject() is Creature c && ForkPsionics.LostPowers(n.World, c).Any(p => p.Spell == spell) ? 1 : 2);
    }
}
