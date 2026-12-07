using OpenWinter.Game.Rules;
using Xunit;
using Scene = OpenWinter.Tests.ForkManeuversTests.Scene;

namespace OpenWinter.Tests;

/// <summary>Request 743.</summary>
public class ForkLuck743Tests
{
    [Fact]
    public void NothingHappensToOneWhoIsNotDyingAndItemSavesAreOffByDefault()
    {
        using var s = new Scene();
        s.W.System<EffectSystem>().StabilizeRoll(s.Pc);
        ForkItemSaves.Struck(s.W, s.Pc, 0, 20);
        Assert.Equal(0, ForkLuckFeats.ItemGuard(s.W, s.Pc));
    }
}
