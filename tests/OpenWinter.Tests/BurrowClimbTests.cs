using System.Numerics;
using OpenWinter.Game.Areas;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The ground as spider climbers and burrowers cross it (a made-up strip: floor, an obstacle, floor).</summary>
public class BurrowClimbTests
{
    const int Stone = 4, Nonwalk = 7, DeepWater = 17;

    static void Quad(Walkmesh m, float x0, float x1, float z0, float z1, int surface, bool walkable, bool swimmable = false, bool flyable = false)
    {
        m.Add(new(x0, 0, z0), new(x1, 0, z1), new(x1, 4, z1), surface, walkable, 0, swimmable, flyable);
        m.Add(new(x0, 0, z0), new(x1, 4, z1), new(x0, 4, z0), surface, walkable, 0, swimmable, flyable);
    }

    static Walkmesh Strip(Action<Walkmesh> middle, float farHeight = 0)
    {
        var m = new Walkmesh();
        Quad(m, 0, 4, 0, 0, Stone, true);
        middle(m);
        Quad(m, 6, 10, farHeight, farHeight, Stone, true);
        return m;
    }

    static bool Crosses(Walkmesh m, float farHeight, float maxStep) =>
        m.Trace(new Vector3(1, 2, 0), new Vector3(9, 2, farHeight), maxStep) >= 0.999f;

    [Fact]
    public void ABurrowerPassesUnderAWallThatStopsEveryoneElse()
    {
        var m = Strip(x => Quad(x, 4, 6, 0, 0, Nonwalk, false));
        Assert.False(Crosses(m, 0, 0.9f));
        Assert.False(Crosses(m.Flying, 0, 4f));
        Assert.False(Crosses(m.Climbing, 0, 8f));                       // a flat footing is no rock face
        Assert.True(Crosses(m.Burrowing, 0, 0.9f));
    }

    [Fact]
    public void ABurrowerCannotCrossDeepWater()
    {
        var m = Strip(x => Quad(x, 4, 6, 0, 0, DeepWater, false, swimmable: true));
        Assert.False(Crosses(m.Burrowing, 0, 0.9f));
        Assert.True(Crosses(m.Flying, 0, 4f));
    }

    [Fact]
    public void ABurrowerPassesUnderAPlaceable()
    {
        var m = Strip(x => Quad(x, 4, 6, 0, 0, Stone, true));
        m.SetPlaceableOwner(7);
        m.Add(new(4.5f, 0, 0), new(5.5f, 0, 0), new(5.5f, 4, 0), Nonwalk, false, 7);
        m.Add(new(4.5f, 0, 0), new(5.5f, 4, 0), new(4.5f, 4, 0), Nonwalk, false, 7);
        Assert.False(Crosses(m, 0, 0.9f));
        Assert.True(Crosses(m.Burrowing, 0, 0.9f));
    }

    [Fact]
    public void AClimberIsStoppedByAPlaceableLikeAnyoneOnFoot()
    {
        // a brazier's footprint (Nonwalk faces owned by a placeable) on the way: not a rock face, not a way through
        var m = Strip(x => Quad(x, 4, 6, 0, 0, Stone, true));
        m.SetPlaceableOwner(7);
        m.Add(new(4.5f, 0, 0), new(5.5f, 0, 0), new(5.5f, 4, 0), Nonwalk, false, 7);
        m.Add(new(4.5f, 0, 0), new(5.5f, 4, 0), new(4.5f, 4, 0), Nonwalk, false, 7);
        Assert.Null(m.GroundHeight(5, 2, 0));
        Assert.Null(m.Climbing.GroundHeight(5, 2, 0));                   // so nobody is "climbing" there
        Assert.False(Crosses(m.Climbing, 0, 8f));
        Assert.True(Crosses(m.Flying, 0, 4f));                          // a flier still goes over it
    }

    [Fact]
    public void AClimberGoesUpASteepRockFace()
    {
        var m = Strip(x => Quad(x, 4, 6, 0, 3, Nonwalk, false), farHeight: 3);   // 56 degrees
        Assert.False(Crosses(m, 3, 0.9f));
        Assert.False(Crosses(m.Flying, 3, 4f));                         // flight here only hovers
        Assert.True(Crosses(m.Climbing, 3, 8f));
    }

    [Fact]
    public void AClimberGoesOverAWallOnlyUnderTheOpenSky()
    {
        // a sheer wall with a flat top 3 m up (its faces have no extent seen from above)
        var m = Strip(x => Quad(x, 4, 6, 3, 3, 2, false));
        Assert.False(Crosses(m.Climbing, 0, 8f));
        m.OpenSky = true;
        Assert.True(Crosses(m.Climbing, 0, 8f));
        Assert.False(Crosses(m, 0, 0.9f));
        Assert.False(Crosses(m.Flying, 0, 4f));
        var footing = Strip(x => Quad(x, 4, 6, 0, 0, Nonwalk, false));
        footing.OpenSky = true;
        Assert.False(Crosses(footing.Climbing, 0, 8f));                 // a building's footing is not a wall top
    }
}
