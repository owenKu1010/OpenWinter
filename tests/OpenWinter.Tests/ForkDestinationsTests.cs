using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 546: the list of places a character could set out for (PHB p.225, CAd p.43).</summary>
public sealed class ForkDestinationsTests
{
    static Area MakeArea(World w, string name)
    {
        var a = new Area { ResRef = name, Tag = name.ToUpperInvariant(), Width = 3, Height = 3 };
        w.Register(a);
        w.Areas.Add(a);
        float s = 3 * Area.TileSize;
        a.Walkmesh.Add(new(0, 0, 0), new(s, 0, 0), new(s, s, 0), 4, true);
        a.Walkmesh.Add(new(0, 0, 0), new(s, s, 0), new(0, s, 0), 4, true);
        return a;
    }

    static void Link(World w, Area a, Vector2 at, Area b, Vector2 to, string tag)
    {
        var d1 = new Door { Tag = tag, LinkedTo = tag + "_R", LinkedToFlags = 1, IsOpen = true };
        var d2 = new Door { Tag = tag + "_R", LinkedTo = tag, LinkedToFlags = 1, IsOpen = true };
        w.AddToArea(d1, a, new Vector3(at, 0), 0);
        w.AddToArea(d2, b, new Vector3(to, 0), 0);
    }

    [Fact]
    public void ThePlacesAreTheExitsAndLandmarksOfWhereTheCharacterHasBeen()
    {
        var res = new ResMan(TestData.Paths);
        res.AddBaseGame(includeUserOverride: false);
        var w = new World(res);
        w.Register(w.Module);
        Area a = MakeArea(w, "da"), b = MakeArea(w, "db"), c = MakeArea(w, "dc"), never = MakeArea(w, "dd");
        Link(w, a, new(10, 10), b, new(10, 10), "D1");
        Link(w, a, new(25, 25), c, new(5, 5), "D2");
        Link(w, never, new(5, 20), c, new(20, 5), "D3");
        var note = new Waypoint { Tag = "DB_MARK", HasMapNote = true, MapNote = new LocString("The old well") };
        w.AddToArea(note, b, new Vector3(20, 20, 0), 0);
        var pc = new Creature { Tag = "DEST_PC", AILevel = 2 };
        w.AddToArea(pc, a, new Vector3(24, 24, 0), 0);
        pc.Locals.Strings[ServerEvents.SeenLocal] = "|db|";

        var list = ForkDestinations.Build(w, pc);
        var here = list.Where(e => e.Here).ToList();
        Assert.Equal(2, here.Count);                                   // the two doors of the area it stands in
        Assert.Single(here, e => e.Nearest);
        Assert.Equal(a.Id, here.Single(e => e.Nearest).Where.Area);
        Assert.True(Vector2.Distance(new(here.Single(e => e.Nearest).Where.Position.X, here.Single(e => e.Nearest).Where.Position.Y), new(25, 25)) < 4f);
        Assert.Contains(list, e => !e.Here && e.Kind == ForkDestinations.KindLandmark && e.Name == "The old well" && e.Where.Area == b.Id);
        Assert.Contains(list, e => !e.Here && e.Kind == ForkDestinations.KindExit && e.Where.Area == b.Id);   // the way back
        Assert.DoesNotContain(list, e => e.Where.Area == never.Id || e.Where.Area == c.Id);                    // never been there
        Assert.Equal("D2", ForkDestinations.NearestExit(w, pc)!.Value.Via.Tag);
    }
}
