using OpenWinter.Game;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The two clocks of turn-based combat: Time runs always, RuleTime (effects, timers, heartbeats) is the same unless a step hook holds it.</summary>
public class ForkTurnClockTests
{
    [Fact]
    public void WithoutAHookBothClocksRunTogether()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        double t0 = w.Time, r0 = w.RuleTime;
        for (int i = 0; i < 20; i++) w.Step(0.05f);
        Assert.Equal(w.Time - t0, w.RuleTime - r0, 6);
        Assert.True(w.Time > t0);
        Assert.Equal(w.GameTime, w.ActionGameTime, 6);
    }

    [Fact]
    public void HeldRuleClockStopsTimersAndEffectsButNotTime()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        bool fired = false;
        w.After(0.5, () => fired = true);
        w.RuleStep = _ => 0;
        double t = w.Time, r = w.RuleTime;
        for (int i = 0; i < 40; i++) w.Step(0.05f);
        Assert.False(fired);
        Assert.Equal(r, w.RuleTime);
        Assert.True(w.Time > t + 1.9);
        w.RuleStep = null;
        for (int i = 0; i < 20; i++) w.Step(0.05f);
        Assert.True(fired);
    }
}
