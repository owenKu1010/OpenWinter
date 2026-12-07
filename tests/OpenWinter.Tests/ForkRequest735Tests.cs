using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 735 items 1, 2 and 6: believed danger, minimizing other variable values, fires of the scene.</summary>
public class ForkRequest735Tests
{
    [DataFact]
    public void OnlyDiceAValueCanHoldAreItsOwnAndTheyAreTakenOffIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Dampener").Item1.Creature!;
        var k = OpenWinter.Game.Scripting.EffectConstants.Of(w);
        var effects = w.System<EffectSystem>();

        ForkMinimizeNext.NoteRoll(w, pc.Id, 1, 6);                          // a d6 that came up 6
        Assert.Equal(0, ForkMinimizeNext.TakeWithin(w, pc.Id, 2));           // a flat 2 is not made of it
        Assert.Equal(5, ForkMinimizeNext.TakeWithin(w, pc.Id, 6));

        effects.Apply(ForkMinimizeNext.Make(w), k.Temporary, pc, 12);
        var drain = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Magical, SpellId = 100, DiceExcess = 5 };
        drain.Ints[0] = 0;
        drain.Ints[1] = 6;
        effects.Apply(drain, k.Permanent, pc, 0);
        Assert.Equal(1, Assert.Single(pc.Effects, e => e.Type == k["EFFECT_TYPE_ABILITY_DECREASE"]).Ints[1]);
    }

    [DataFact]
    public void ASceneFireRunsOutOfFuelOrIsPutOutByWater()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Firewatch").Item1.Creature!;
        var fires = w.System<ForkSceneFire>();
        var camp = new Placeable { Appearance = 4 };
        w.AddToArea(camp, pc.Area!, pc.Position, 0, exact: true, enterEvent: false);

        Assert.True(fires.Light(camp, 3));
        fires.Step(1);
        fires.Step(1);
        Assert.True(ForkSceneFire.Burning(camp));
        Assert.True(fires.Light(camp, 3));                  // fed again
        for (int i = 0; i < 2; i++) fires.Step(1);
        Assert.True(ForkSceneFire.Burning(camp));
        for (int i = 0; i < 3; i++) fires.Step(1);
        Assert.False(ForkSceneFire.Burning(camp));

        fires.Light(camp, 0);
        Assert.Equal(0, fires.Water(pc.Area!, camp.Position + new Vector3(20, 0, 0)));
        Assert.Equal(1, fires.Water(pc.Area!, camp.Position));
        Assert.False(ForkSceneFire.Burning(camp));
    }

    [DataFact]
    public void BelievedDangerIsAWallOnlyForAComputerCreature()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Illusionist").Item1.Creature!;
        var fooled = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10 };
        w.AddToArea(fooled, pc.Area!, pc.Position, 0, exact: true, enterEvent: false);
        var wall = fooled.Position + new Vector3(5, 0, 0);

        ForkBelieved.Believe(w, fooled, wall, 2, 60);
        Assert.True(ForkBelieved.Blocks(w, fooled, wall));
        Assert.Single(ForkBelieved.Circles(w, fooled));
        ForkBelieved.Believe(w, pc, wall, 2, 60);
        Assert.False(ForkBelieved.Blocks(w, pc, wall));
        ForkBelieved.Believe(w, fooled, default, 0, 0);
        Assert.False(ForkBelieved.Blocks(w, fooled, wall));
    }
}
