using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Swimming: water too deep to walk in is ground for swimmers only (a fork addition).</summary>
public class SwimTests
{
    /// <summary>10 m square: land for x in 0..4 and 6..10, deep water between.</summary>
    static void Pool(Walkmesh w)
    {
        void Strip(float x0, float x1, bool walkable, bool swimmable)
        {
            w.Add(new(x0, 0, 0), new(x1, 0, 0), new(x1, 10, 0), walkable ? 1 : 17, walkable, 0, swimmable);
            w.Add(new(x0, 0, 0), new(x1, 10, 0), new(x0, 10, 0), walkable ? 1 : 17, walkable, 0, swimmable);
        }
        Strip(0, 4, true, false);
        Strip(4, 6, false, true);
        Strip(6, 10, true, false);
    }

    [Fact]
    public void OnlySwimmersCanCrossDeepWater()
    {
        var land = new Walkmesh();
        Pool(land);
        Assert.Null(land.GroundHeight(5, 5, 0));
        Assert.NotNull(land.Swimming.GroundHeight(5, 5, 0));
        Assert.True(land.Trace(new(2, 5, 0), new(8, 5, 0)) < 0.5f);
        Assert.Equal(1f, land.Swimming.Trace(new(2, 5, 0), new(8, 5, 0)));
        Assert.Equal(17, land.Swimming.SurfaceAt(new(5, 5, 0)));
        Assert.Equal(0, land.SurfaceAt(new(5, 5, 0)));
        Assert.Equal(land.Version, land.Swimming.Version);
    }

    [Fact]
    public void ThePathfinderRoutesSwimmersThroughTheWater()
    {
        var area = new Area { Width = 1, Height = 1 };
        Pool(area.Walkmesh);
        Assert.Null(area.PathfinderFor(false, swim: false).FindPath(new(2, 5, 0), new(8, 5, 0)));
        var path = area.PathfinderFor(false, swim: true).FindPath(new(2, 5, 0), new(8, 5, 0));
        Assert.NotNull(path);
        Assert.Equal(8, path![^1].X, 1);
    }

    [DataFact]
    public void ARaceWithoutASwimSpeedCannotSwim()
    {
        var rm = new OpenWinter.Aurora.Resources.ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        var c = new Creature { Race = 6 };
        Assert.Equal(0, CreatureRules.SwimSpeed(w, c));
    }
}
