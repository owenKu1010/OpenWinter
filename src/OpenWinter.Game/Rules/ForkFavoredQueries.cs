using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 77: what a script that runs its own attacks or opposed checks needs about one particular opponent: the ranger's
/// favoured enemy bonus against it, and a skill's total against it.
/// </summary>
public static class ForkFavoredQueries
{
    /// <summary>
    /// The favoured enemy bonus (weapon damage) <paramref name="c"/> has against <paramref name="target"/>: by the book
    /// each enemy's own; under the classic rules 1 + ranger level / 5 against any of them. 0 against anything else.
    /// </summary>
    public static int Bonus(World w, Creature c, GameObject? target) =>
        target is Creature t && t != c && w.System<CombatSystem>().Rules is CreatureCombatRules rules ? rules.FavoredEnemyBonus(c, t) : 0;

    /// <summary>
    /// <paramref name="c"/>'s rank in a skill, with what counts only against <paramref name="target"/> (favoured enemy,
    /// fork_foe, race versus, effects kept to one creature and the like); -1 for a skill it can't use. Nothing is used up.
    /// </summary>
    public static int SkillRank(World w, Creature c, int skill, GameObject? target)
    {
        int rank = CreatureRules.SkillRank(w, c, skill);
        if (rank == -1 && !CreatureRules.HasSkill(w, c, skill)) return -1;
        if (target == null || target == c) return rank;
        return rank + ForkRaceGaps.SkillVersus(w, c, skill, target) + SavantForm.CharismaBonus(w, c, target, skill) + ForkTemplates.SkillVs(w, c, skill, target)
            + ForkVersusCreature.SkillBonus(w, c, skill, target) + ForkRaceFeats.SkillVersus(w, c, target, skill)
            + ForkClassRules.FoeSkillBonus(w, c, target, skill) + KensaiRules.DoubtPenalty(w, c, target, skill) + ForkDragonCraft.Intimidate(w, c, target, skill)
            + (target is Item ? ForkRaceSkill.Bonus(w, c, skill, target) : 0);
    }

    /// <summary>FavoredEnemyBonus (push the creature, the opponent; pops the bonus).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "FavoredEnemyBonus")]
    static void BonusCall(Nwnx.NwnxCall n)
    {
        var target = n.PopObject<GameObject>();
        n.Push(n.PopObject<Creature>() is { } c ? Bonus(n.World, c, target) : 0);
    }

    /// <summary>SkillRankVersus (push the creature, the skill, the opponent; pops the rank).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "SkillRankVersus")]
    static void RankCall(Nwnx.NwnxCall n)
    {
        var target = n.PopObject<GameObject>();
        int skill = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? SkillRank(n.World, c, skill, target) : -1);
    }
}
