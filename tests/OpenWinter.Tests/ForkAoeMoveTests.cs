using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 565 item 9: an area of effect that is already there is moved and resized, and who is inside follows.</summary>
public class ForkAoeMoveTests
{
    [DataFact]
    public void AMovedOrResizedAreaOfEffectTakesInWhoIsInsideNow()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Fire").Session.Creature!;
        var w = f.Server.World;
        var aoe = new AreaOfEffect { Radius = 2f, Shape = 'C' };
        w.AddToArea(aoe, pc.Area!, pc.Position + new Vector3(10, 0, 0), 0);
        Assert.False(aoe.Contains(pc.Position));
        aoe.Radius = 12f;                                  // what the resize call sets
        Assert.True(aoe.Contains(pc.Position));
    }
}
