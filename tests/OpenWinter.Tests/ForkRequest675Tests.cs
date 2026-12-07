using OpenWinter.Game.Combat;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Objects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 675: granted maximum hit points, slippery mind, and next-attack bonuses that go by the target.</summary>
public class ForkRequest675Tests
{
    [DataFact]
    public void GrantedHitPointsRaiseTheMaximumAndGoBackWithTheirSource()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Binder").Item1.Creature!;
        var w = f.Server.World;
        if (!w.System<OpenWinter.Game.Skills.SkillSystem>().PnpRules) return;
        int before = CreatureRules.MaxHitPoints(w, pc);
        ForkBonuses.Grant(w, pc, "pact/vigor/1", "HP", "untyped", 5, "Keep");
        ForkBonuses.Grant(w, pc, "pact/vigor/2", "HP", "untyped", 5, "Keep");
        Assert.Equal(before + 10, CreatureRules.MaxHitPoints(w, pc));
        Assert.Equal(before + 10, pc.MaxHitPoints);
        ForkBonuses.Revoke(w, pc, "pact/");
        Assert.Equal(before, pc.MaxHitPoints);
        ForkBonuses.Grant(w, pc, "pact/mind", "SlipperyMind", "untyped", 1, "Keep");
        Assert.True(ForkBonuses.SlipperyMind(w, pc));
    }

    [DataFact]
    public void ANextAttackBonusCanBeForOneAlignmentOrRaceOnly()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var foe = f.Join("Foe").Item1.Creature!;
        var k = EffectConstants.Of(f.Server.World);
        Effect Tagged(string tag) => new() { Type = k["EFFECT_TYPE_DAMAGE_INCREASE"], Tag = tag };
        foe.GoodEvil = 0;
        Assert.True(ForkNextAttack.Fits(Tagged("OW_NEXT_ATTACK|ONLY:Evil"), foe));
        Assert.False(ForkNextAttack.Fits(Tagged("OW_NEXT_ATTACK|ONLY:Good"), foe));
        Assert.True(ForkNextAttack.Fits(Tagged("OW_NEXT_ATTACK|RACE:" + foe.Race), foe));
        Assert.False(ForkNextAttack.Fits(Tagged("OW_NEXT_ATTACK|RACE:" + (foe.Race + 1)), foe));
        var w = f.Server.World;
        Assert.True(ForkNextAttack.Fits(Tagged("OW_NEXT_ATTACK|TYPE:" + CreatureRules.CreatureType(w, foe)), foe, w));
        Assert.False(ForkNextAttack.Fits(Tagged("OW_NEXT_ATTACK|TYPE:Undead"), foe, w));
    }
}
