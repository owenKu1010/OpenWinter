using OpenWinter.Game;
using OpenWinter.Game.Combat;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 626: incorporeal for a while, and what the creature was before comes back.</summary>
public class ForkIncorporealTimerTests
{
    [DataFact]
    public void ATimedIncorporealGivesBackWhatTheCreatureWasBefore()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Ghost").Session.Creature!;
        var w = f.Server.World;
        Assert.True(ForkIncorporealTimer.Begin(w, pc, 12));
        Assert.True(pc.Locals.Ints[ForkIncorporeal.Local] > 0);
        Assert.True(ForkIncorporealTimer.Active(w, pc));
        pc.Locals.Ints[ForkIncorporealTimer.UntilLocal] = -1;
        new ForkIncorporealTimer(w).Step(1f);
        Assert.False(pc.Locals.Ints.ContainsKey(ForkIncorporeal.Local));
        // one that is never incorporeal (-1) is that again afterwards
        pc.Locals.Ints[ForkIncorporeal.Local] = -1;
        ForkIncorporealTimer.Begin(w, pc, 12);
        Assert.Equal(1, pc.Locals.Ints[ForkIncorporeal.Local]);
        ForkIncorporealTimer.Begin(w, pc, 0);
        Assert.Equal(-1, pc.Locals.Ints[ForkIncorporeal.Local]);
        Assert.False(ForkIncorporealTimer.Active(w, pc));
    }
}
