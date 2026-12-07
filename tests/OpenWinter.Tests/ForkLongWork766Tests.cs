using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 766 item 3: a long job, done, broken off, passed at once and taken up again after a load.</summary>
public class ForkLongWork766Tests
{
    static (World W, Creature C) Make()
    {
        var w = new World(new OpenWinter.Aurora.Resources.ResMan(new OpenWinter.Aurora.Resources.GamePaths("", "")));
        w.Register(w.Module);
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10 };
        w.Register(c);
        return (w, c);
    }

    static void Run(World w, Creature c, int seconds)
    {
        for (int i = 0; i < seconds; i++)
        {
            w.System<ForkLongWork>().Step(1f);
            if (c.Actions.FirstOrDefault() is { } a && a.Step(w, c, 1f) != ActionStatus.InProgress) c.Actions.Remove(a);
        }
    }

    [Fact]
    public void AJobIsWorkedThroughToItsEnd()
    {
        var (w, c) = Make();
        Assert.Equal(ForkLongWork.Started, ForkLongWork.Begin(w, c, "劈开荆棘", 5, "", GameObject.InvalidId, 3, true));
        Assert.Equal(ForkLongWork.Busy, ForkLongWork.Begin(w, c, "x", 5, "", GameObject.InvalidId, 3, true));
        Run(w, c, 3);
        Assert.Equal(2, ForkLongWork.Left(c));
        Run(w, c, 3);
        Assert.False(ForkLongWork.Has(c));
        Assert.Empty(c.Actions);
    }

    [Fact]
    public void AnotherOrderBreaksItOffAndAForcedSkipEndsIt()
    {
        var (w, c) = Make();
        ForkLongWork.Begin(w, c, "x", 600, "", GameObject.InvalidId, 3, true);
        ActionQueues.Clear(w, c);
        Assert.False(ForkLongWork.Has(c));
        ForkLongWork.Begin(w, c, "x", 600, "", GameObject.InvalidId, 3, false);
        Assert.False(ForkLongWork.Skip(w, c));
        Assert.True(ForkLongWork.Skip(w, c, force: true));
        Assert.False(ForkLongWork.Has(c));
        Run(w, c, 1);
        Assert.Empty(c.Actions);
    }

    [Fact]
    public void AJobLeftOnTheWorkerByALoadGoesOn()
    {
        var (w, c) = Make();
        c.Locals.Ints[ForkLongWork.JobLeft] = 4;
        Run(w, c, 1);
        Assert.Equal(3, ForkLongWork.Left(c));
        Run(w, c, 4);
        Assert.False(ForkLongWork.Has(c));
    }

    [Fact]
    public void TheThingWorkedOnMustBeThere()
    {
        var (w, c) = Make();
        Assert.Equal(ForkLongWork.TooFar, ForkLongWork.Begin(w, c, "x", 5, "", 0xdead, 3, true));
        Assert.Equal(ForkLongWork.Bad, ForkLongWork.Begin(w, c, "x", 0, "", GameObject.InvalidId, 3, true));
    }
}
