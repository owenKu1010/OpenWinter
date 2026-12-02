using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Areas;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 167: terrain painted by corners, the tiles picked from the tileset.</summary>
public class TerrainPainterTests
{
    static string Tile(int id, string tl, string tr, string bl, string br, string top = "", string model = "m") =>
        $"[TILE{id}]\nModel={model}{id}\nTopLeft={Name(tl)}\nTopLeftHeight={High(tl)}\nTopRight={Name(tr)}\nTopRightHeight={High(tr)}\n"
        + $"BottomLeft={Name(bl)}\nBottomLeftHeight={High(bl)}\nBottomRight={Name(br)}\nBottomRightHeight={High(br)}\nTop={top}\nRight=\nBottom=\nLeft=\n";
    static string Name(string corner) => corner.TrimEnd('+');
    static int High(string corner) => corner.Length - corner.TrimEnd('+').Length;

    // Grass with water (one corner, one side, three corners; no diagonal) and a slope (one side up, one corner up).
    static readonly Tileset Set = Tileset.Parse(Encoding.UTF8.GetBytes(
        "[GENERAL]\nName=TST\nDefault=Grass\n[TERRAIN TYPES]\nCount=3\n[TERRAIN0]\nName=Grass\n[TERRAIN1]\nName=Water\n[TERRAIN2]\nName=Lava\n"
        + "[CROSSER TYPES]\nCount=1\n[CROSSER0]\nName=Road\n[TILES]\nCount=11\n"
        + Tile(0, "Grass", "Grass", "Grass", "Grass")
        + Tile(1, "Grass", "Grass", "Grass", "Grass")
        + Tile(2, "Water", "Water", "Water", "Water")
        + Tile(3, "Water", "Grass", "Grass", "Grass")
        + Tile(4, "Water", "Water", "Grass", "Grass")
        + Tile(5, "Grass", "Water", "Water", "Water")
        + Tile(6, "Grass+", "Grass+", "Grass", "Grass")
        + Tile(7, "Grass+", "Grass", "Grass", "Grass")
        + Tile(8, "Grass", "Grass", "Grass", "Grass", top: "Road")       // a crosser: never picked
        + Tile(9, "Water", "Grass", "Grass", "Water")                   // the diagonal exists only as a feature
        + Tile(10, "Grass", "Grass+", "Grass+", "Grass+")
        + "[GROUPS]\nCount=1\n[GROUP0]\nName=Pond\nRows=1\nColumns=1\nTile0=9\n"), "tst");

    static TerrainGrid Flat(int w, int h) => new(w, h, new TileCorner(TerrainPainter.Default(Set), 0));

    static void Joins(TerrainGrid g, TerrainTile[] tiles)
    {
        for (int y = 0; y < g.Height; y++)
            for (int x = 0; x < g.Width; x++)
            {
                var t = tiles[y * g.Width + x];
                var tile = Set.Tile(t.Id)!;
                Assert.DoesNotContain(t.Id, new[] { 8, 9 });
                var c = tile.Rotated(t.Orientation).Corners;
                TileCorner Lift(TileCorner k) => new(k.Terrain, k.Height + t.Height);
                Assert.True(new TileCorners(Lift(c.TopLeft), Lift(c.TopRight), Lift(c.BottomLeft), Lift(c.BottomRight)).Matches(g.Of(x, y)), $"tile {x},{y}");
            }
    }

    [Fact]
    public void CommonNamesFindTheSetsOwnTerrain()
    {
        Assert.Equal("Grass", TerrainPainter.Default(Set));
        Assert.Equal("Water", TerrainPainter.Terrain(Set, "water"));
        Assert.Equal("Lava", TerrainPainter.Terrain(Set, "LAVA"));
        Assert.Equal("Grass", TerrainPainter.Terrain(Set, "snow"));
        Assert.Equal("Grass", TerrainPainter.Terrain(Set, "ground"));
    }

    [Fact]
    public void APondAndAHillGetTilesThatJoin()
    {
        var g = Flat(8, 6);
        Assert.True(TerrainPainter.Paint(Set, g, "rect=2,2,4,4,water; circle=6.5,1.5,0.8,hill", out _));
        var tiles = TerrainPainter.Solve(Set, g)!;
        Assert.NotNull(tiles);
        Joins(g, tiles);
        Assert.Equal("Water", g[3, 3].Terrain);
        Assert.Equal(2, tiles[2 * 8 + 2].Id);                           // all four corners in the water
        Assert.Contains(tiles, t => t.Id is 3);
        Assert.Contains(tiles, t => t.Id is 4);
        Assert.Contains(tiles, t => t.Id is 6 or 7 or 10);
        Assert.Contains(tiles, t => t.Id == 0); Assert.Contains(tiles, t => t.Id == 1);   // both plain tiles are used
        // Reading the tiles back gives the corners that were solved.
        var back = TerrainPainter.Read(Set, 8, 6, i => tiles[i]);
        for (int y = 0; y <= 6; y++) for (int x = 0; x <= 8; x++) Assert.True(back[x, y].Matches(g[x, y]), $"corner {x},{y}");
    }

    [Fact]
    public void WhatTheSetCannotJoinIsMovedToWhatItCan()
    {
        // Two water corners on a diagonal, a terrain with no tiles at all, a step of three: all come to rest.
        var g = Flat(6, 6);
        Assert.True(TerrainPainter.Paint(Set, g, "at=2,2,water; at=3,3,water; at=5,1,Lava; at=1,5,ground+3", out _));
        var tiles = TerrainPainter.Solve(Set, g)!;
        Assert.NotNull(tiles);
        Joins(g, tiles);
        Assert.NotEqual("Lava", g[5, 1].Terrain);
    }

    [Fact]
    public void ACommandThatCannotBeReadChangesNothing()
    {
        var g = Flat(4, 4);
        Assert.False(TerrainPainter.Paint(Set, g, "fill=water; rect=1,2,water", out string error));
        Assert.Equal("rect=1,2,water", error);
        Assert.Equal("Grass", g[0, 0].Terrain);
        Assert.False(TerrainPainter.Paint(Set, g, "dig=1,1,water", out _));
        Assert.True(TerrainPainter.Paint(Set, g, "", out _));
        Assert.True(TerrainPainter.Paint(Set, g, "at=99,99,water;fill=water+2", out _));   // outside is skipped
        Assert.Equal(new TileCorner("Water", 2), g[4, 4]);
    }

    [DataFact]
    public void AnAreaIsMadeFromTerrainAndPaintedAgain()
    {
        using var f = new ModuleTransitionTests.Fixture(); f.Join("Alice");
        var w = f.Server.World;
        Assert.Null(AreaInstancing.CreateTerrain(w, "no_such_set", 4, 4, "", "t", "n"));
        Assert.Null(AreaInstancing.CreateTerrain(w, "ttr01", 65, 4, "", "t", "n"));
        Assert.Null(AreaInstancing.CreateTerrain(w, "ttr01", 4, 4, "nonsense", "t", "n"));

        int before = w.Areas.Count();
        var area = AreaInstancing.CreateTerrain(w, "ttr01", 8, 8, "circle=4,4,2,water", "demiplane", "Demiplane")!;
        Assert.NotNull(area);
        Assert.Equal(before + 1, w.Areas.Count());
        Assert.StartsWith("nw_", area.ResRef);
        Assert.Equal(("demiplane", 8, 8, 64), (area.Tag, area.Width, area.Height, area.Tiles.Length));
        Assert.True(area.Walkmesh.TriangleCount > 0);
        var set = w.Resources.Tileset("ttr01")!;
        Assert.All(area.Tiles, t => Assert.NotNull(set.Tile(t.Id)));
        string water = TerrainPainter.Terrain(set, "water");
        Assert.NotEqual(TerrainPainter.Default(set), water);
        TerrainGrid Shown() => TerrainPainter.Read(set, 8, 8, i => new TerrainTile(area.Tiles[i].Id, area.Tiles[i].Orientation, area.Tiles[i].Height));
        Assert.Equal(water, Shown()[4, 4].Terrain);
        Assert.NotEqual(water, Shown()[0, 0].Terrain);

        var was = (OpenWinter.Net.TileInfo[])area.Tiles.Clone();
        Assert.Equal(-2, AreaInstancing.PaintTerrain(w, area, "nonsense"));
        Assert.Equal(1, AreaInstancing.PaintTerrain(w, area, "rect=0,0,2,2,hill"));
        Assert.NotEqual(was[0], area.Tiles[0]);
        Assert.Equal(was[7 * 8 + 7], area.Tiles[7 * 8 + 7]);            // what was not painted keeps its tile
        Assert.Equal(1, Shown()[1, 1].Height);
        Assert.Equal(water, Shown()[4, 4].Terrain);

        // It is saved like any run-time area.
        var snapshot = OpenWinter.Game.SaveGames.WorldSnapshot.Capture(w, out _);
        Assert.Contains(area.ResRef, snapshot.ToJsonString());
        Assert.Equal(1, AreaInstancing.Destroy(w, area));
    }

    [DataFact]
    public void APaintedAreaMayBeLargerThanTheToolsetMakes()
    {
        var rm = new OpenWinter.Aurora.Resources.ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new OpenWinter.Game.World(rm);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var area = AreaInstancing.CreateTerrain(w, "ttr01", 64, 64, "circle=32,32,6,water", "big", "Big")!;
        Assert.NotNull(area);
        Assert.Equal(4096, area.Tiles.Length);
        Assert.Null(AreaInstancing.CreateTerrain(w, "ttr01", 65, 64, "", "", ""));
        float Z(float x, float y) => area.Walkmesh.HighestGround(x, y) ?? 0;
        var near = area.PathfinderFor(false, swim: false).FindPath(new(585, 585, Z(585, 585)), new(625, 625, Z(625, 625)));
        Assert.NotNull(near);
        Assert.Equal(1, AreaInstancing.PaintTerrain(w, area, "rect=60,60,63,63,hill"));
        Assert.True(clock.Elapsed.TotalSeconds < 30, $"{clock.Elapsed.TotalSeconds:0.0} s");
    }
}
