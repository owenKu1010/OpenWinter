using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 167 item 4: two areas joined edge to edge.</summary>
public class ForkAreaLinkTests
{
    static (World W, Area A, Area B) Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        Area One(string tag)
        {
            var area = new Area { ResRef = tag, Tag = tag, Width = 4, Height = 4 };
            w.Register(area);
            w.Areas.Add(area);
            float s = 4 * Area.TileSize;
            area.Walkmesh.Add(new(0, 0, 0), new(s, 0, 0), new(s, s, 0), 4, true);
            area.Walkmesh.Add(new(0, 0, 0), new(s, s, 0), new(0, s, 0), 4, true);
            return area;
        }
        return (w, One("plane_a"), One("plane_b"));
    }

    [DataFact]
    public void AnEdgeCanBeLinkedAndUnlinkedFromBothEnds()
    {
        var (w, a, b) = Make();
        Assert.False(AreaLinks.Link(a, 1, a, 3, 0));
        Assert.False(AreaLinks.Link(a, 7, b, 3, 0));
        Assert.True(AreaLinks.Link(a, AreaLinks.East, b, AreaLinks.West, 5f));
        Assert.Equal(new AreaLinks.Edge(1, "plane_b", 3, 0), AreaLinks.Of(a).Select(l => l with { Offset = 0 }).Single());
        Assert.Equal(-5f, AreaLinks.Of(b).Single().Offset);
        Assert.True(AreaLinks.Unlink(a, AreaLinks.East, w));
        Assert.Empty(AreaLinks.Of(a));
        Assert.Empty(AreaLinks.Of(b));
        Assert.False(AreaLinks.Unlink(a, AreaLinks.East, w));
    }

    [DataFact]
    public void ACreatureWalkingIntoTheEdgeComesOutOfTheOthersAndTheOffsetShiftsIt()
    {
        var (w, a, b) = Make();
        AreaLinks.Link(a, AreaLinks.East, b, AreaLinks.West, 3f);
        var link = AreaLinks.Of(a).Single();
        var spot = AreaLinks.Destination(w, a, link, new Vector3(39.5f, 12f, 0), out var to);
        Assert.Same(b, to);
        Assert.Equal(1.4f, spot!.Value.X, 3);          // just inside the west edge
        Assert.Equal(15f, spot.Value.Y, 3);            // 12 + 3
        var c = w.Creatures.FromTemplate(new GffStruct());
        w.Register(c);
        w.AddToArea(c, a, new Vector3(39.5f, 12f, 0), 0);
        c.MoveDirection = new Vector3(1, 0, 0);
        w.System<AreaLinks>().Step(1f);
        Assert.Same(b, c.Area);
    }
}
