using OpenWinter.Game.Combat;
using OpenWinter.Game.Rules;
using Xunit;
using Scene = OpenWinter.Tests.ForkManeuversTests.Scene;

namespace OpenWinter.Tests;

/// <summary>Request 736: luck taken for initiative.</summary>
public class ForkLuck736Tests
{
    [Fact]
    public void WithoutAFeatNothingIsTakenAndTheDieStands()
    {
        using var s = new Scene();
        s.Pc.Locals.Ints[ForkLuckFeats.AutoLocal] = 1;
        Assert.True(ForkLuckFeats.Wants(s.W, s.Pc, "init"));
        Assert.False(ForkLuckFeats.Take(s.W, s.Pc, "init"));
        Assert.Equal(3, ForkLuckFeats.Die(s.W, s.Pc, "init", 3, () => 20));
        Assert.Equal(0, ForkLuckFeats.LowSave(s.W, s.Pc, 1));
        var order = new ForkTurnOrder { Reroll = (_, _) => 20 };
        order.Start([(s.Pc.Id, 1, true)], new ScriptedDice(1));
        Assert.Equal(21, order.Entries[0].Total);
    }
}
