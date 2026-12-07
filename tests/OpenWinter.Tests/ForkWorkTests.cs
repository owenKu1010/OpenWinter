using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 766 item 3: long work that finishes or is broken off.</summary>
public class ForkWorkTests
{
    [DataFact]
    public void ItFinishesInItsTimeAndDamageOrAnotherOrderBreaksItOff()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Worker").Item1.Creature!;
        pc.Actions.Clear();

        Assert.True(ForkWork.Start(w, pc, "thorns", 10f, ""));
        var work = ForkWork.Of(pc)!;
        Assert.Equal(OpenWinter.Game.ActionStatus.InProgress, work.Step(w, pc, 0));
        w.SkipTime(11);
        Assert.Equal(OpenWinter.Game.ActionStatus.Done, work.Step(w, pc, 0));

        pc.Actions.Clear();
        ForkWork.Start(w, pc, "thorns", 10f, "");
        work = ForkWork.Of(pc)!;
        work.Step(w, pc, 0);
        pc.CurrentHitPoints -= 1;
        Assert.Equal(OpenWinter.Game.ActionStatus.Failed, work.Step(w, pc, 0));

        pc.Actions.Clear();
        ForkWork.Start(w, pc, "thorns", 600f, "");
        work = ForkWork.Of(pc)!;
        work.Step(w, pc, 0);
        Assert.True(ForkWork.Hurry(w, pc, force: true));
        Assert.Equal(OpenWinter.Game.ActionStatus.Done, work.Step(w, pc, 0));
    }
}
