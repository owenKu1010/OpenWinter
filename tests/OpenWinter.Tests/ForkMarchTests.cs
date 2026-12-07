using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 629: the game seconds a player has walked since the last rest.</summary>
public class ForkMarchTests
{
    [DataFact]
    public void OnlyWalkingCountsAndARestStartsItOver()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Walker").Session.Creature!;
        var w = f.Server.World;
        var march = new ForkMarch(w);
        march.Step(0.5f);                                                          // the first look: nowhere to measure from
        for (int i = 0; i < 4; i++)
        {
            pc.Position += new Vector3(1, 0, 0);                                    // a metre in half a second
            march.Step(0.5f);
        }
        Assert.Equal(2, ForkMarch.Walked(pc));
        march.Step(0.5f);                                                          // stood still
        Assert.Equal(2, ForkMarch.Walked(pc));
        // a rest takes the marker away
        pc.Locals.Ints.Remove(ForkMarch.RestMark);
        march.Step(0.5f);
        Assert.Equal(0, ForkMarch.Walked(pc));
    }
}
