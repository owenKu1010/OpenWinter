using OpenWinter.Game.Objects;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A skill check in place of a spell the making of an item needs (request 625; CAr p.8, the warlock's Imbue Item). fork_craftskill.2da, one row a way:
/// Feat (held), Class and MinLevel (class level reached), both given means both must hold; Skill (skills.2da row or Label), DcArcane and DcDivine (the base DC; the spell's level
/// is added), ForkSystemOnly (as the other tables: blank always, "CODE" only with that system, "!CODE" only without). Tabletop rules only.
/// <list type="bullet">
/// <item>Asked by <see cref="ItemCreationJobs"/> as its last source of a spell, after the maker's own spell, scrolls, charges, daily items and helpers. Only looking (can it be had?) takes 20
/// without a roll and spends nothing; the work itself rolls once for the spell (taking 10 where the creature's take-10 allows it, as any check does).</item>
/// <item>A failed check means the item can't be finished with it (what the making cost is not lost: the work simply waits) and the check can't be tried again for that spell until the
/// creature gains a level (the creature int <see cref="FailPrefix"/>+spell remembers its total level then).</item>
/// <item>A spell on an arcane list (Bard, Wiz_Sorc) uses DcArcane + its lowest level there; else one on a divine list (Cleric, Druid, Ranger, Paladin) uses DcDivine + its lowest level; any other spell can't be had this way.</item>
/// </list>
/// </summary>
public static class ForkCraftSkill
{
    public const string Table = "fork_craftskill", FailPrefix = "OW_CRAFTSKILL_FAIL_";
    static readonly string[] ArcaneColumns = { "Bard", "Wiz_Sorc" }, DivineColumns = { "Cleric", "Druid", "Ranger", "Paladin" };

    /// <summary>The skill, and the DC for the spell, of the first row that fits the maker; Skill -1 when none does.</summary>
    public static (int Skill, int Dc) For(World w, Creature maker, int spell)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return (-1, 0);
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            int feat = t.GetInt(r, "Feat", -1), cls = t.GetInt(r, "Class", -1);
            if (feat < 0 && cls < 0) continue;
            if (feat >= 0 && !CreatureRules.HasFeat(w, maker, feat, ignoreUses: true)) continue;
            if (cls >= 0 && CreatureRules.ClassLevel(maker, cls) < Math.Max(1, t.GetInt(r, "MinLevel", 1))) continue;
            if (t.ColumnIndex("ForkSystemOnly") >= 0 && !ForkSystems.Allows(w, t.Get(r, "ForkSystemOnly"))) continue;
            string label = t.Get(r, "Skill").Trim();
            int skill = int.TryParse(label, out int row) ? row : SkillRow(w, label);
            if (skill < 0) continue;
            int level = Lowest(w, spell, ArcaneColumns);
            int dc;
            if (level >= 0) dc = t.GetInt(r, "DcArcane", 0) + level;
            else if ((level = Lowest(w, spell, DivineColumns)) >= 0) dc = t.GetInt(r, "DcDivine", 0) + level;
            else continue;
            if (dc - level <= 0) continue;
            return (skill, dc);
        }
        return (-1, 0);
    }

    static int SkillRow(World w, string label)
    {
        var s = w.Resources.TwoDA("skills");
        for (int i = 0; i < s.RowCount; i++) if (s.Get(i, "Label").Equals(label, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    static int Lowest(World w, int spell, string[] columns)
    {
        int best = -1;
        foreach (var c in columns)
            if (Spells.ForkSpellLevels.ColumnLevel(w, spell, c) is >= 0 and var l && (best < 0 || l < best)) best = l;
        return best;
    }

    /// <summary>Whether an earlier failure for this spell still holds (no level gained since).</summary>
    public static bool Locked(Creature maker, int spell) =>
        maker.Locals.Ints.TryGetValue(FailPrefix + spell, out int at) && maker.TotalLevel <= at;

    /// <summary>
    /// The spell supplied by a skill check: false when there is no way, no ranks to use it with or the last try failed this level; with <paramref name="consume"/> false only whether it could
    /// succeed (taking 20); with true a check is made, and a failure is remembered.
    /// </summary>
    public static bool Supply(World w, Creature maker, int spell, bool consume)
    {
        var (skill, dc) = For(w, maker, spell);
        if (skill < 0 || Locked(maker, spell) || maker.Skills.ElementAtOrDefault(skill) <= 0) return false;
        var skills = w.System<SkillSystem>();
        if (!consume) return skills.Check(maker, skill, dc, take20: true, feedback: false).Success;
        if (skills.Check(maker, skill, dc).Success) return true;
        maker.Locals.Ints[FailPrefix + spell] = maker.TotalLevel;
        maker.Locals.Touch(FailPrefix + spell);
        w.Output?.SendMessage(maker, "The item can't be finished: the check in place of the spell failed. It can be tried again at the next level.");
        return false;
    }
}
