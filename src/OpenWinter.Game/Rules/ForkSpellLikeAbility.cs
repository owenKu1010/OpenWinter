using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 408 (true dragons), tabletop rules only: the caster level and save DC of spell-like-ability casts (a SpecAbilityList /
/// NWNX AddSpecialAbility entry, or a feat-granted innate cast that no class slot pays for), worked out at every use.
/// Creature int OW_SLA_CL above 0: the caster level is the higher of it and the creature's best spell-casting class caster level
/// (the level stored with the ability is not used). Creature int OW_SLA_DC_ABILITY (ABILITY_*, 0 = Strength ... 5 = Charisma;
/// absent or negative = unchanged): the ability whose modifier is in the save DC in place of Charisma. Neither set: no change.
/// Class spell slots, items, powers and copied casts are never touched.
/// </summary>
public static class ForkSpellLikeAbility
{
    public const string ClLocal = "OW_SLA_CL", DcAbilityLocal = "OW_SLA_DC_ABILITY", HalfLevelLocal = "OW_SLA_DC_HALF", FixedDcLocal = "OW_SLA_DC_FIXED";

    /// <summary>Creature int OW_SLA_DC_HALF above 0 (request 438, tabletop rules): the save DC of its spell-like abilities is 10 plus half the spell level, no ability modifier, as a magic item's.</summary>
    public static bool HalfLevelDc(World w, Creature c) => Combat.ForkClassRules.Pnp(w) && c.Locals.Ints.GetValueOrDefault(HalfLevelLocal) > 0;

    /// <summary>The caster level of a spell-like-ability cast by <paramref name="c"/>, or -1 to leave it alone.</summary>
    public static int CasterLevel(World w, Creature c)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return -1;
        int floor = c.Locals.Ints.GetValueOrDefault(ClLocal);
        if (floor <= 0) return -1;
        int best = 0;
        foreach (var cc in c.Classes)
            if (CreatureRules.IsSpellCaster(w, cc.Class))
                best = Math.Max(best, Spells.SpellSlots.ClassCasterLevel(w, c, cc.Class) + ForkLevelBoost.Caster(c));
        return Math.Max(floor, best);
    }

    /// <summary>The ability index for the save DC of a spell-like-ability cast, or -1 for the engine's own (Charisma).</summary>
    public static int DcAbility(World w, Creature c) =>
        Combat.ForkClassRules.Pnp(w) && c.Locals.Ints.TryGetValue(DcAbilityLocal, out int a) && a is >= 0 and <= 5 ? a : -1;
}
