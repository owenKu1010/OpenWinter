using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Two things a feat changes that the original has no table for (a fork addition, request 128).
///
/// fork_favored.2da, columns Feat, Class and Deity: while the creature holds the feat, the class is a favoured class of
/// its own as well as its race's, so its levels don't count for the multiclass experience penalty (Frostburn p.49, Mark
/// of Hleid: "cleric is now a favored class for you"). Deity, when filled in, lists the patron deities the benefit
/// needs (names split at |, an underscore for a space, as a DEITY prerequisite row): another deity and the row doesn't
/// count. Both sets of rules read it.
///
/// fork_synergy.2da, columns Skill, FromSkill, Ranks, Bonus, Feat, Pnp and (request 456) Group, rows of one Group counting once, the best: Bonus more in Skill for a creature with at
/// least Ranks base ranks in FromSkill (5 without the column; Bonus 2 without it) - and, when Feat is filled in, only
/// for a holder of that feat (bardic knowledge with 5 ranks of Knowledge (history), PHB p.28). Pnp 1 only under the
/// tabletop rules, 2 only under the classic ones, **** under both.
/// </summary>
public static class ForkFavored
{
    public const string Table = "fork_favored", SynergyTable = "fork_synergy";

    /// <summary>The classes the creature's feats make favoured ones.</summary>
    public static HashSet<int> Classes(World w, Creature c)
    {
        var found = new HashSet<int>();
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            int feat = t.GetInt(r, "Feat", -1), cls = t.GetInt(r, "Class", -1);
            if (feat < 0 || cls < 0 || !c.Feats.Contains(feat)) continue;
            string deity = t.Get(r, "Deity");
            if (deity.Length > 0 && !Progression.ProgressionRules.HasDeity(c, deity)) continue;
            found.Add(cls);
        }
        return found;
    }

    public const string SituationLocal = "OW_SYNERGY_SITUATION";

    /// <summary>Request 456, 4: a fork_synergy row's optional Situation (a scroll, a rope, a secret door...): it counts while the creature's string OW_SYNERGY_SITUATION (";" between) names it, which the script of the check sets before and clears after, or while a <see cref="ForkSkillIf"/> condition (grass, water, terrain:Name) holds.</summary>
    static bool InSituation(World w, Creature c, string situation) =>
        c.Locals.Strings.GetValueOrDefault(SituationLocal) is { Length: > 0 } list
            && list.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(x => x.Equals(situation.Trim(), StringComparison.OrdinalIgnoreCase))
        || ForkSkillIf.Holds(w, c, situation);

    /// <summary>What other skills' ranks add to a skill (fork_synergy.2da).</summary>
    public static int SkillBonus(World w, Creature c, int skill, HashSet<int> owned)
    {
        var t = w.Resources.TwoDA(SynergyTable);
        if (t.RowCount == 0) return 0;
        bool tabletop = ForkRaceGaps.Tabletop(w);
        int total = 0;
        Dictionary<string, int>? groups = null;   // request 456, 4: rows of one Group give the best of them once, not each
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "Skill", -1) != skill) continue;
            int from = t.GetInt(r, "FromSkill", -1);
            if (from < 0) continue;
            int rules = t.GetInt(r, "Pnp", 0);
            if (rules != 0 && rules != (tabletop ? 1 : 2)) continue;
            int feat = t.GetInt(r, "Feat", -1);
            if (feat >= 0 && !owned.Contains(feat)) continue;
            if (CreatureRules.SkillRankBase(c, from) < t.GetInt(r, "Ranks", 5)) continue;
            if (t.Get(r, "Situation") is { Length: > 0 } situation && situation != "****" && !InSituation(w, c, situation)) continue;
            int bonus = t.GetInt(r, "Bonus", 2);
            if (t.Get(r, "Group") is { Length: > 0 } group && group != "****") (groups ??= new())[group] = Math.Max(bonus, groups.GetValueOrDefault(group));
            else total += bonus;
        }
        if (groups != null) total += groups.Values.Sum();
        return total;
    }
}
