using OpenWinter.Game;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 563 item 11: a forced hold brings a flier down and keeps a swimmer at the surface until it ends.</summary>
public class ForkGroundTests
{
    [DataFact]
    public void AHoldBringsAFlierDownAndEndsByItself()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Flier").Session.Creature!;
        var w = f.Server.World;
        pc.Locals.Ints[CreatureRules.FlyLocal] = 10;
        Assert.True(CreatureRules.IsFlying(pc));
        Assert.True(ForkGround.Force(w, pc, 30));
        Assert.True(ForkGround.Active(w, pc));
        Assert.False(CreatureRules.IsFlying(pc));
        // a shorter hold doesn't cut a longer one short
        int until = pc.Locals.Ints[ForkGround.UntilLocal];
        ForkGround.Force(w, pc, 3);
        Assert.Equal(until, pc.Locals.Ints[ForkGround.UntilLocal]);
        // the end: the system lets it fly again
        pc.Locals.Ints[ForkGround.UntilLocal] = -1;
        new ForkGround(w).Step(1f);
        Assert.False(pc.Locals.Ints.ContainsKey(CreatureRules.NoFlyLocal));
        Assert.True(CreatureRules.IsFlying(pc));
    }

    [DataFact]
    public void AFormThatCantFlyKeepsItsNoFlyWhenTheHoldEnds()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Wingless").Session.Creature!;
        var w = f.Server.World;
        pc.Locals.Ints[CreatureRules.NoFlyLocal] = 1;
        ForkGround.Force(w, pc, 10);
        ForkGround.Force(w, pc, 0);
        Assert.False(ForkGround.Active(w, pc));
        Assert.Equal(1, pc.Locals.Ints[CreatureRules.NoFlyLocal]);
    }

    [DataFact]
    public void ASwimmerHeldAtTheSurfaceDoesNotGoUnder()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Swimmer").Session.Creature!;
        var w = f.Server.World;
        var swim = w.System<SwimmingSystem>();
        pc.Locals.Ints[CreatureRules.LocalUnderwater] = 1;
        pc.Locals.Ints[CreatureRules.LocalBreath] = 5;
        ForkGround.Force(w, pc, 20);
        swim.Round(pc, 1, 1);                                   // a failed Swim check would sink it
        Assert.Equal(0, pc.Locals.Ints[CreatureRules.LocalUnderwater]);
        Assert.Equal(0, pc.Locals.Ints[CreatureRules.LocalBreath]);
    }
}
