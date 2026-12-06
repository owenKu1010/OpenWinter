using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 427: Combat Reflexes (attacks of opportunity per round, by feat or local) and Flyby Attack (move-attack-move in flight).</summary>
public class ForkReflexesFlybyTests
{
    [DataFact]
    public void CombatReflexesAddsTheDexterityBonusToTheAttacksOfOpportunity()
    {
        using var s = new ForkManeuversTests.Scene();
        s.Pc.Abilities[NwRules.AbilityDex] = 18;
        int plain = s.Combat.MaxAttacksOfOpportunity(s.Pc);
        s.Pc.Locals.Ints[CombatSystem.CombatReflexesLocal] = 1;
        Assert.Equal(plain + 4, s.Combat.MaxAttacksOfOpportunity(s.Pc));
        s.Pc.Abilities[NwRules.AbilityDex] = 6;                      // a negative bonus takes nothing off
        Assert.Equal(plain, s.Combat.MaxAttacksOfOpportunity(s.Pc));
    }

    [DataFact]
    public void FlybyAttackNeedsFlightAndTheFeatAndKeepsTheFoesOpportunity()
    {
        using var s = new ForkManeuversTests.Scene();
        var foe = s.Foe(4f, 0);
        var back = s.Pc.Position - new System.Numerics.Vector3(1f, 0, 0);
        Assert.Equal(CombatSystem.FlybyNotFlying, s.Combat.FlybyAttack(s.Pc, foe, null, back));
        s.Pc.Locals.Ints[CreatureRules.FlyLocal] = 20;
        Assert.Equal(CombatSystem.FlybyNoFeat, s.Combat.FlybyAttack(s.Pc, foe, null, back));
        s.Pc.Locals.Ints[CombatSystem.FlybyLocal] = 1;
        Assert.Equal(CombatSystem.MoveAttackQueued, s.Combat.FlybyAttack(s.Pc, foe, null, back));
        Assert.Contains(s.Pc.Actions, a => a is ForkMoveAttackAction { Flyby: true });
        s.Classic();
        Assert.Equal(CombatSystem.MoveAttackOldRules, s.Combat.FlybyAttack(s.Pc, foe, null, back));
    }
}
