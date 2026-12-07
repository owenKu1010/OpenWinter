using OpenWinter.Game.Rules;
using Xunit;
using Scene = OpenWinter.Tests.ForkManeuversTests.Scene;

namespace OpenWinter.Tests;

/// <summary>Request 730: a legend's discount and its bar on luck.</summary>
public sealed class ForkLegend730Tests
{
    [Fact]
    public void ADiscountHasACeilingAndAnEndAndLuckCanBeShut()
    {
        using var s = new Scene();
        Assert.Equal(0, ForkLegendLoc.Discount(s.W, s.Pc, 50000));
        s.Pc.Locals.Ints[ForkLegendLoc.DiscountLocal] = 10;
        s.Pc.Locals.Ints[ForkLegendLoc.DiscountMostLocal] = 1000;
        s.Pc.Locals.Ints[ForkLegendLoc.DiscountUntilLocal] = ForkLegendLoc.HourOf(s.W) + 5;
        Assert.Equal(1000, ForkLegendLoc.Discount(s.W, s.Pc, 50000));
        Assert.Equal(30, ForkLegendLoc.Discount(s.W, s.Pc, 300));
        Assert.False(ForkLegendLoc.NoLuck(s.W, s.Pc));
        s.Pc.Locals.Ints[ForkLegendLoc.NoLuckLocal] = ForkLegendLoc.HourOf(s.W) + 5;
        Assert.True(ForkLegendLoc.NoLuck(s.W, s.Pc));
    }
}
