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

    /// <summary>
    /// Request 634 (the prerequisite column ForkMinSlaLevel): the highest caster level among the creature's spell-like abilities,
    /// 0 when it has none: the invoker level of a warlock, dragonfire adept or dragon shaman; fork_spelllike abilities; its own
    /// special abilities (not psi-like ones); a feat of its race that casts a spell, at its hit dice. OW_SLA_CL raises it.
    /// </summary>
    public static int HighestLevel(World w, Creature c)
    {
        int best = ForkSpellLikeTable.HighestCasterLevel(w, c);
        foreach (int cls in new[] { PrcKnownLearning.Warlock, PrcKnownLearning.DragonfireAdept, PrcKnownLearning.DragonShaman })
            if (CreatureRules.ClassLevel(c, cls) > 0) best = Math.Max(best, PrcKnownLearning.Level(w, c, cls));
        foreach (var a in c.SpellAbilities)
            if (a.TableRow < 0 && !a.Psionic) best = Math.Max(best, a.CasterLevel);
        if (w.Resources.TwoDA("racialtypes").Get(ForkRaceOverlay.TraitRace(c), "FeatsTable") is { Length: > 0 } name)
        {
            var race = w.Resources.TwoDA(name.ToLowerInvariant());
            var feats = w.Resources.TwoDA("feat");
            for (int r = 0; r < race.RowCount; r++)
                if (race.GetInt(r, "FeatIndex", -1) is >= 0 and var feat && c.Feats.Contains(feat) && feats.GetInt(feat, "SPELLID", -1) >= 0)
                    best = Math.Max(best, Math.Max(1, c.TotalLevel));
        }
        return best > 0 ? Math.Max(best, CasterLevel(w, c)) : 0;
    }

    /// <summary>The ability index for the save DC of a spell-like-ability cast, or -1 for the engine's own (Charisma).</summary>
    public static int DcAbility(World w, Creature c) =>
        Combat.ForkClassRules.Pnp(w) && c.Locals.Ints.TryGetValue(DcAbilityLocal, out int a) && a is >= 0 and <= 5 ? a : -1;
}
