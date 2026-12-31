using System.Numerics;
using OpenWinter.Game.Areas;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Creatures' planning circles can only narrow a way through, never close it for good: when the grid search finds no
/// route past them, the circles are cut down and searched again, and if they still seal the way the bare walkmesh is
/// searched so the walk bumps into them and lets OnBlocked deal with it. (In the 冒泡锅炉 tavern the cook boxed in by
/// the kobolds and the crowd got no path at all, then charged the crowd and lost the order; parity suite cook_blocked,
/// lane D.)
/// </summary>
public sealed class PathfinderObstaclesTests
{
    /// <summary>40 m square of open floor.</summary>
    static Area Floor()
    {
        var area = new Area { ResRef = "obs_test", Tag = "obs_test", Width = 4, Height = 4 };
        area.Walkmesh.Add(new(0, 0, 0), new(40, 0, 0), new(40, 40, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(40, 40, 0), new(0, 40, 0), 4, true);
        return area;
    }

    /// <summary>Six 0.82 m circles (two 0.4 m CREPERSPACE creatures plus the planning margin) in a 1.05 m hexagon
    /// round (14, 22): every neighbour of the start cell is covered, as in cook_blocked lane D.</summary>
    static List<(Vector2, float)> Ring(float radius) => new()
    {
        (new Vector2(15.05f, 22f), radius),
        (new Vector2(14.525f, 22.909f), radius),
        (new Vector2(13.475f, 22.909f), radius),
        (new Vector2(12.95f, 22f), radius),
        (new Vector2(13.475f, 21.091f), radius),
        (new Vector2(14.525f, 21.091f), radius),
    };

    [Fact]
    public void CirclesSealingTheStartDoNotLoseTheRoute()
    {
        var area = Floor();
        var start = new Vector3(14, 22, 0);
        var goal = new Vector3(34, 22, 0);
        Assert.NotNull(area.Pathfinder.FindPath(start, goal, 60000, null, 0.25f)); // the bare floor is open
        var path = area.Pathfinder.FindPath(start, goal, 60000, Ring(0.82f), 0.25f);
        Assert.NotNull(path);
        Assert.Equal(goal, path![^1]);
    }

    [Fact]
    public void CirclesSealingADoorwayDoNotLoseTheRoute()
    {
        var area = Floor();
        // A 1.0 m doorway at x = 20 (wall either side, y < 19.5 and y > 20.5), two 0.92 m circles filling it.
        area.Walkmesh.Add(new(20, 0, 0), new(20.25f, 0, 0), new(20.25f, 19.5f, 0), 7, false);
        area.Walkmesh.Add(new(20, 20.5f, 0), new(20.25f, 20.5f, 0), new(20.25f, 40, 0), 7, false);
        var circles = new List<(Vector2, float)> { (new Vector2(20f, 19.5f), 0.92f), (new Vector2(20f, 20.5f), 0.92f) };
        Assert.NotNull(area.Pathfinder.FindPath(new Vector3(14, 20, 0), new Vector3(28, 20, 0), 60000, null, 0.25f));
        var path = area.Pathfinder.FindPath(new Vector3(14, 20, 0), new Vector3(28, 20, 0), 60000, circles, 0.25f);
        Assert.NotNull(path);
        Assert.Equal(new Vector3(28, 20, 0), path![^1]);
    }

    [Fact]
    public void AFreeWayRoundIsStillWalkedAtTheFullCircle()
    {
        // A single busy creature in the open: the route goes round its whole circle, not a cut-down one.
        var area = Floor();
        var obstacles = new List<(Vector2, float)> { (new Vector2(20, 20), 0.82f) };
        var path = area.Pathfinder.FindPath(new Vector3(14, 20, 0), new Vector3(28, 20, 0), 60000, obstacles, 0.25f);
        Assert.NotNull(path);
        var closest = path!.Min(p => Vector2.Distance(new(p.X, p.Y), new Vector2(20, 20)));
        Assert.True(closest >= 0.80f, $"passed {closest:0.00} m from the creature's centre");
    }
}
