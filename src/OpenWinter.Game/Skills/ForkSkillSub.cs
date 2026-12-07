using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Skills;

/// <summary>
/// A skill check made with something else (request 393, E27; tabletop rules only): the bard's Jack of All Trades variant that
/// counts half the bard level for ranks, a performer whose check stands in for a save. Rows of fork_skillsub.2da: Feat (the
/// creature has it), Skill (the skills.2da row the check is of; blank = every skill), Mode (Skill: the check uses the modifier
/// of UseSkill in its place; Level: the ranks are the creature's Class level divided by Div, in place of the ranks it has),
/// UseSkill, Class (classes.2da row; blank = all its levels), Div (blank = 1). It only ever helps: the better of what the
/// creature has and what the row says counts, and of several rows the best.
/// Request 605, optional: Adjust (a number added to what the row gives: -5 for Trap Killer's Survival in place of Search, 0 without it);
/// in Level mode a skill that can't be used untrained (skills.2da Untrained 0) is only helped when the creature has a rank in it of its own
/// (the half-level ranks of Bardic Knack are no training), and Trained 1 asks that of any skill.
/// </summary>
public static class ForkSkillSub
{
    public const string Table = "fork_skillsub";

    /// <summary>What a row adds to the creature's own modifier for the skill (never below 0).</summary>
    public static int Bonus(World w, SkillSystem skills, Creature c, int skill)
    {
        if (!ForkClassRules.Pnp(w)) return 0;
        var t = w.Resources.TwoDA(Table);
        int best = 0;
        for (int i = 0; i < t.RowCount; i++)
        {
            if (t.GetInt(i, "Skill", skill) != skill || !CreatureRules.HasFeat(w, c, t.GetInt(i, "Feat", -1), ignoreUses: true)) continue;
            int gain, adjust = t.GetInt(i, "Adjust", 0);
            if (t.Get(i, "Mode").Trim().Equals("Level", StringComparison.OrdinalIgnoreCase))
            {
                if (SkillSystem.Ranks(c, skill) <= 0 && (t.GetInt(i, "Trained", 0) != 0 || w.Resources.TwoDA("skills").GetInt(skill, "Untrained", 1) == 0)) continue;
                int cls = t.GetInt(i, "Class", -1), level = cls >= 0 ? CreatureRules.ClassLevel(c, cls) : c.TotalLevel;
                gain = level / Math.Max(1, t.GetInt(i, "Div", 1)) - SkillSystem.Ranks(c, skill) + adjust;
            }
            else if (t.GetInt(i, "UseSkill", -1) is >= 0 and var use && use != skill) gain = skills.Bonus(c, use) - skills.Bonus(c, skill) + adjust;
            else continue;
            best = Math.Max(best, gain);
        }
        return best;
    }
}
