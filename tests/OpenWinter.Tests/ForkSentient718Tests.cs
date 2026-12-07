using OpenWinter.Game.Rules;
using Xunit;
using Scene = OpenWinter.Tests.ForkManeuversTests.Scene;

namespace OpenWinter.Tests;

/// <summary>Request 718: a sentient legacy item's alignment and Ego.</summary>
public sealed class ForkSentient718Tests
{
    [Fact]
    public void TheEngineTakesSentientAndTheBookCountsItsEgo()
    {
        using var s = new Scene();
        Assert.True(LegacyAbilities.Handles("sentient"));
        var item = s.Make(0);
        item.Properties.Clear();
        Assert.Equal(2, LegacyAbilities.Ego(s.W, item, 13));
        Assert.Equal(11, LegacyAbilities.Ego(s.W, item, 19));
    }

    [Fact]
    public void ANeutralPartnerOfAnAlignmentIsLenient()
    {
        using var s = new Scene();
        var item = s.Make(0);
        item.Locals.Ints[LegacyAbilities.ItemLawLocal] = 3;    // chaotic neutral
        item.Locals.Ints[LegacyAbilities.ItemGoodLocal] = 2;
        s.Pc.LawfulChaotic = 0;
        s.Pc.GoodEvil = 100;
        Assert.True(LegacyAbilities.Suits(item, s.Pc));
        item.Locals.Ints[LegacyAbilities.ItemGoodLocal] = 3;   // chaotic evil
        Assert.False(LegacyAbilities.Suits(item, s.Pc));
    }
}
