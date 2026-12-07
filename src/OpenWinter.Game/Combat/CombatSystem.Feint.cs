using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Feinting in combat (tabletop rules; PHB p.68, p.95): the feinter's Bluff check against the target's Sense Motive
/// check plus its base attack bonus. On success the target loses its Dexterity bonus to AC against the feinter's next
/// melee attack (local object OW_FEINT_BY on the target, as before). −4 against a nonhumanoid, −8 against a creature
/// of animal Intelligence (1–2); a nonintelligent creature can't be feinted.
///
/// The target rolls d20 + base attack bonus + its Sense Motive: the skills.2da row labelled SenseMotive (request 206;
/// its whole rank, Wisdom and skill effects included), + its local int OW_SENSE_MOTIVE (a bonus or penalty a script
/// lends). A module without that row: Wisdom modifier + the ranks of the row named by the module int
/// OW_SENSE_MOTIVE_SKILL (when one is set); that int also overrides the row when set. The feinter adds its local int OW_FEINT_BONUS to its Bluff,
/// and with local int OW_FEINT_TAKE10 = 1 takes 10 instead of rolling.
/// A standard action, a move action with Improved Feint (fork_maneuver.2da Kind ImprovedFeint); the feinter's local
/// int OW_FEINT_COST (a TurnEconomy number: 1 standard, 2 move, 3 swift, 5 free) overrides either.
/// </summary>
public sealed partial class CombatSystem
{
    public const string FeintBonusLocal = "OW_FEINT_BONUS", FeintTakeTenLocal = "OW_FEINT_TAKE10", FeintCostLocal = "OW_FEINT_COST",
        SenseMotivePurpose = "sense_motive", SenseMotiveLocal = "OW_SENSE_MOTIVE", SenseMotiveSkillVariable = "OW_SENSE_MOTIVE_SKILL", MindlessLocal = "OW_MINDLESS",
        SenseMotiveLabel = "SenseMotive";

    /// <summary>The penalty to feint <paramref name="target"/>: 0, −4 or −8; null when it can't be feinted at all.</summary>
    public int? FeintPenalty(Creature target)
    {
        int intel = CreatureRules.AbilityScore(_world, target, NwRules.AbilityInt, baseOnly: true);   // its wit, not drained below 3
        if (intel <= 0 || target.Locals.Ints.GetValueOrDefault(MindlessLocal) == 1 || target.Race is CombatK.RaceConstruct or CombatK.RaceVermin or CombatK.RaceOoze)
            return null;
        if (intel <= 2) return -8;
        return IsHumanoid(target) ? 0 : -4;
    }

    /// <summary>Humanoid races: the player races and the goblinoid, orc and reptilian humanoids.</summary>
    static bool IsHumanoid(Creature c) => c.Race is <= 6 and >= 0 or CombatK.RaceGoblinoid or CombatK.RaceOrc or CombatK.RaceReptilian;

    /// <summary>The favoured enemy bonus against this target, 0 for none (the blow condition "Favored", request 630).</summary>
    public int FavoredAgainst(Creature attacker, Creature target) => Creature?.FavoredEnemyBonus(attacker, target) ?? 0;

    /// <summary>The target's side of the check, before the d20.</summary>
    public int SenseMotive(Creature target, Creature? feinter = null)
    {
        int total = CreatureRules.BaseAttackBonus(_world, target) + target.Locals.Ints.GetValueOrDefault(SenseMotiveLocal);
        int skill = _world.Module.Locals.Ints.GetValueOrDefault(SenseMotiveSkillVariable, -1);
        if (skill < 0 && _world.System<Skills.SkillSystem>().Found(SenseMotiveLabel) is var row and >= 0)
            return total + CreatureRules.SkillRank(_world, target, row, SenseMotivePurpose)   // a real skill: Wisdom, ranks, effects
                + ForkVersusCreature.SkillBonus(_world, target, row, feinter);   // 接口 289: and what counts only against this one
        total += CreatureRules.AbilityModifier(_world, target, NwRules.AbilityWis);
        if (skill >= 0) total += Math.Max(0, CreatureRules.SkillRank(_world, target, skill, baseOnly: true))
            + ForkVersusCreature.SkillBonus(_world, target, skill, feinter);
        // Effects tagged for this contest (request 113): Distract's -4 and the like.
        return total + CreatureRules.PurposeSkillBonus(_world, target, skill >= 0 ? skill : NwRules.SkillAll, SenseMotivePurpose);
    }

    readonly Dictionary<(uint, int), double> _feintFeatUsed = new();

    /// <summary>Request 545: why a feint made with the feat in fork_maneuver row <paramref name="row"/> can't be made now, or null: NeedBlade 1 wants a fork_blade weapon in the main hand, PerRound 1 once a round.</summary>
    public string? FeintRowRefusal(Creature c, int feat, int row)
    {
        var t = _world.Resources.TwoDA("fork_maneuver");
        if (t.GetInt(row, "NeedBlade", 0) == 1 && !ForkClassRules.IsBlade(_world, Creature?.Weapons(c).Main)) return "You need a dagger-type blade in hand for that.";
        if (t.GetInt(row, "PerRound", 0) == 1 && _feintFeatUsed.TryGetValue((c.Id, feat), out var at) && _world.Time - at < RoundSeconds) return "You have already done that this round.";
        return null;
    }

    /// <summary>The feint made with this feat goes off: it counts for the round (request 545).</summary>
    public void NoteFeintRow(Creature c, int feat) { if (feat > 0) _feintFeatUsed[(c.Id, feat)] = _world.Time; }

    /// <summary>What a feint costs <paramref name="c"/> (TurnEconomy).</summary>
    public int FeintCost(Creature c)
    {
        int cost = c.Locals.Ints.GetValueOrDefault(FeintCostLocal);
        if (cost > 0) return cost;
        return ForkManeuvers.Has(_world, c, ForkManeuvers.Kind.ImprovedFeint) ? TurnEconomy.Move : TurnEconomy.Standard;
    }

    /// <summary>
    /// <paramref name="c"/> feints <paramref name="target"/>: rolls the checks, tells both, and on success marks the
    /// target (OW_FEINT_BY). False when it fails or can't be done.
    /// </summary>
    public bool Feint(Creature c, Creature target, bool? takeTen = null)
    {
        if (FeintPenalty(target) is not { } penalty) { ForkManeuvers.Tell(_world, c, "The target can't be feinted."); return false; }
        bool ten = takeTen ?? c.Locals.Ints.GetValueOrDefault(FeintTakeTenLocal) == 1;
        int bluff = Math.Max(0, CreatureRules.SkillRank(_world, c, SkillIds.Bluff, SenseMotivePurpose))
            + ForkVersusCreature.SkillBonus(_world, c, SkillIds.Bluff, target);   // 接口 289
        int die = ten ? 10 : Dice.Roll(20), mine = die + bluff + penalty + c.Locals.Ints.GetValueOrDefault(FeintBonusLocal)
            + KensaiRules.DoubtPenalty(_world, c, target, SkillIds.Bluff) + OpenWinter.Game.Rules.ForkBonuses.Extra(_world, c, "Feint");   // request 630
        int theirDie = Dice.Roll(20), sense = SenseMotive(target, c), theirs = theirDie + sense;
        bool won = mine > theirs || (mine == theirs && bluff > sense);
        if (won) target.Locals.Objects[ForkClassRules.FeintByLocal] = c.Id;
        string text = $"Feint : {die} + {mine - die} = {mine} vs {theirDie} + {theirs - theirDie} = {theirs} : {(won ? "success" : "failure")}";
        ForkManeuvers.Tell(_world, c, text);
        ForkManeuvers.Tell(_world, target, text);
        return won;
    }
}
