using OpenWinter.Game;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The two clocks (action time and rule time) of turn-based combat: the same unless a step hook holds the rule clock.</summary>
public class ForkTurnClockTests
{
    static World Fresh(ModuleTransitionTests.Fixture f) => f.Server.World;

    [Fact]
    public void WithoutAHookBothClocksRunTogether()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = Fresh(f);
        double t0 = w.Time, a0 = w.ActionTime;
        for (int i = 0; i < 20; i++) w.Step(0.05f);
        Assert.Equal(w.Time - t0, w.ActionTime - a0, 6);
        Assert.True(w.Time > t0);
    }

    [Fact]
    public void HeldRuleClockStopsTimersButNotActionTime()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = Fresh(f);
        bool fired = false;
        w.After(0.5, () => fired = true);
        w.RuleStep = _ => 0;
        double t = w.Time, a = w.ActionTime;
        for (int i = 0; i < 40; i++) w.Step(0.05f);
        Assert.False(fired);
        Assert.Equal(t, w.Time);
        Assert.True(w.ActionTime > a + 1.9);
        w.RuleStep = null;
        for (int i = 0; i < 20; i++) w.Step(0.05f);
        Assert.True(fired);
    }
}
