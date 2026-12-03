using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Models;
using OpenWinter.Aurora.Resources;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Tileset: a .set file as typed data, read the way Ini reads it.</summary>
public class TilesetModelTests
{
    const string Small = """
        ; a comment
        [GENERAL]
        Name=TST01
        Type=SET
        Version=V1.0
        Interior=1
        HasHeightTransition=1
        EnvMap=tst01__ref01
        Transition=3
        DisplayName=1606
        UnlocalizedName=Test Rooms
        Border=Wall
        Default=floor
        Floor=Floor

        [GRASS]
        Grass=1
        Density=5.000
        Height=1.200
        AmbientRed=0.500
        AmbientGreen=0.600
        AmbientBlue=0.300
        DiffuseRed=0.100
        DiffuseGreen=0.200
        DiffuseBlue=0.400

        [TERRAIN TYPES]
        Count=2
        [TERRAIN0]
        Name=Floor
        StrRef=63290
        [TERRAIN1]
        Name=Wall

        [CROSSER TYPES]
        Count=1
        [CROSSER0]
        Name=Corridor
        StrRef=63291

        [PRIMARY RULES]
        Count=1
        [PRIMARY RULE0]
        Placed=Floor
        PlacedHeight=0
        Adjacent=Wall
        AdjacentHeight=1
        Changed=Floor
        ChangedHeight=2

        [TILES]
        Count=3
        [TILE0]
        Model=tst01_a01_01
        WalkMesh=msb01
        TopLeft=Wall
        TopLeftHeight=0
        TopRight=Floor
        TopRightHeight=1
        BottomLeft=Pit
        BottomLeftHeight=0
        BottomRight=Floor
        BottomRightHeight=2
        Top=Corridor
        Right=
        Bottom=Stream
        Left=
        MainLight1=1
        MainLight2=0
        SourceLight1=1
        SourceLight2=0
        AnimLoop1=1
        AnimLoop2=0
        AnimLoop3=1
        Doors=2
        Sounds=0
        PathNode=A
        Orientation=90
        VisibilityNode=B
        VisibilityOrientation=180
        DoorVisibilityNode=C
        DoorVisibilityOrientation=270
        ImageMap2D=mi_a01
        [TILE0DOOR0]
        Type=3
        X=1.5
        Y=-5
        Z=0.25
        Orientation=90
        [TILE2]
        Model=tst01_a02_01

        [GROUPS]
        Count=2
        [GROUP0]
        Name=Stairs
        StrRef=63678
        Rows=1
        Columns=2
        Tile0=2
        [GROUP1]
        Name=One
        Rows=1
        Columns=1
        Tile0=0
        """;

    static Tileset Parse(string text = Small) => Tileset.Parse(Encoding.UTF8.GetBytes(text), "tst01");

    [Fact]
    public void TheGeneralSectionIsRead()
    {
        var set = Parse();
        Assert.Equal(("tst01", "TST01", "V1.0", "Test Rooms", 1606), (set.ResRef, set.Name, set.Version, set.UnlocalizedName, set.DisplayNameStrRef));
        Assert.Equal((true, true, 3f, "tst01__ref01"), (set.Interior, set.HasHeightTransition, set.Transition, set.EnvMap));
        Assert.Equal(("Wall", "floor", "Floor"), (set.Border, set.Default, set.Floor));
        Assert.Equal(new TilesetGrass(true, 5f, 1.2f, new(0.5f, 0.6f, 0.3f), new(0.1f, 0.2f, 0.4f)), set.Grass);
        Assert.Equal("SET", set.Raw.Get("GENERAL", "Type"));          // what the model leaves out
    }

    [Fact]
    public void WhatTheFileLeavesOutHasItsDefault()
    {
        var set = Parse("[GENERAL]\nName=X\n");
        Assert.Equal((-1, false, 5f, ""), (set.DisplayNameStrRef, set.Interior, set.Transition, set.Border));
        Assert.False(set.Grass.Enabled);
        Assert.Empty(set.Terrains); Assert.Empty(set.Crossers); Assert.Empty(set.PrimaryRules); Assert.Empty(set.Tiles); Assert.Empty(set.Groups);
        Assert.Null(set.Tile(0));
    }

    [Fact]
    public void TerrainsCrossersAndRulesAreRead()
    {
        var set = Parse();
        Assert.Equal([new TilesetTerrain("Floor", 63290), new TilesetTerrain("Wall", -1)], set.Terrains);
        Assert.Equal([new TilesetTerrain("Corridor", 63291)], set.Crossers);
        Assert.Equal([new TilesetRule(new("Floor", 0), new("Wall", 1), new("Floor", 2))], set.PrimaryRules);
        // Names compare without regard to case: the files are uneven about it.
        Assert.Equal((0, 1, -1, 0), (set.TerrainIndex("FLOOR"), set.TerrainIndex("wall"), set.TerrainIndex("Pit"), set.CrosserIndex("corridor")));
        Assert.True(new TileCorner("floor", 1).Matches(new TileCorner("Floor", 1)));
        Assert.False(new TileCorner("Floor", 1).Matches(new TileCorner("Floor", 0)));
    }

    [Fact]
    public void ATileIsReadFieldByField()
    {
        var set = Parse();
        Assert.Equal(3, set.Tiles.Count);
        var t = set.Tiles[0];
        Assert.Same(t, set.Tile(0));
        Assert.Equal((0, "tst01_a01_01", "msb01", "mi_a01"), (t.Id, t.Model, t.WalkMesh, t.ImageMap2D));
        Assert.Equal(new TileCorners(new("Wall", 0), new("Floor", 1), new("Pit", 0), new("Floor", 2)), t.Corners);
        Assert.Equal(new TileEdges("Corridor", "", "Stream", ""), t.Edges);
        Assert.Equal((1, 0, 1, 0), (t.MainLight1, t.MainLight2, t.SourceLight1, t.SourceLight2));
        Assert.Equal((true, false, true, 0), (t.AnimLoop1, t.AnimLoop2, t.AnimLoop3, t.Sounds));
        Assert.Equal(("A", 90, "B", 180, "C", 270), (t.PathNode, t.Orientation, t.VisibilityNode, t.VisibilityOrientation, t.DoorVisibilityNode, t.DoorVisibilityOrientation));
        // The file counts two doors and describes one: the other has type -1, as NWNX_Tileset reads it.
        Assert.Equal([new TileDoor(3, 1.5f, -5f, 0.25f, 90f), new TileDoor(-1, 0, 0, 0, 0)], t.Doors);
        // A height is a "+" on the terrain, as NWNX_Tileset writes it.
        Assert.Equal(("Wall", "Floor+", "Floor++"), (t.Corners.TopLeft.Label, t.Corners.TopRight.Label, t.Corners.BottomRight.Label));

        // A tile the file counts and leaves out is empty; one past the count is not there.
        Assert.Equal((1, "", ""), (set.Tiles[1].Id, set.Tiles[1].Model, set.Tiles[1].Corners.TopLeft.Label));
        Assert.Equal("tst01_a02_01", set.Tiles[2].Model);
        Assert.Null(set.Tile(3)); Assert.Null(set.Tile(-1));
    }

    [Fact]
    public void GroupsHoldTheirTilesAndMinusOneForAnEmptyCell()
    {
        var set = Parse();
        Assert.Equal(2, set.Groups.Count);
        var g = set.Groups[0];
        Assert.Equal(("Stairs", 63678, 1, 2), (g.Name, g.StrRef, g.Rows, g.Columns));
        Assert.Equal([2, -1], g.Tiles);
        Assert.Equal(("One", -1), (set.Groups[1].Name, set.Groups[1].StrRef));
        Assert.Equal([0], set.Groups[1].Tiles);
    }

    [Fact]
    public void ATurnedTileBringsItsRightSideToTheTop()
    {
        var t = Parse().Tiles[0];
        TileCorner wall = new("Wall", 0), floor1 = new("Floor", 1), pit = new("Pit", 0), floor2 = new("Floor", 2);

        Assert.Equal((t.Corners, t.Edges), t.Rotated(0));
        Assert.Equal((new TileCorners(TopLeft: floor1, TopRight: floor2, BottomLeft: wall, BottomRight: pit), new TileEdges(Top: "", Right: "Stream", Bottom: "", Left: "Corridor")), t.Rotated(1));
        Assert.Equal((new TileCorners(TopLeft: floor2, TopRight: pit, BottomLeft: floor1, BottomRight: wall), new TileEdges(Top: "Stream", Right: "", Bottom: "Corridor", Left: "")), t.Rotated(2));
        Assert.Equal((new TileCorners(TopLeft: pit, TopRight: wall, BottomLeft: floor2, BottomRight: floor1), new TileEdges(Top: "", Right: "Corridor", Bottom: "", Left: "Stream")), t.Rotated(3));
        Assert.Equal(t.Rotated(1), t.Rotated(5));
        Assert.Equal(t.Rotated(3), t.Rotated(-1));
    }

    [Fact]
    public void TheTurnIsTheOneTheAreaLoaderGivesTheModel()
    {
        // The loader turns a tile's model by Tile_Orientation quarter turns about +Z. A point on the tile's right
        // side (+X) then lies on the top side (+Y), so the top of the turned tile holds what was on the right.
        var onRight = System.Numerics.Vector3.Transform(new(5, 0, 0), System.Numerics.Matrix4x4.CreateRotationZ(MathF.PI / 2f));
        Assert.Equal((0f, 5f), (MathF.Round(onRight.X, 3), MathF.Round(onRight.Y, 3)));
        var t = Parse("[TILES]\nCount=1\n[TILE0]\nRight=Road\nBottomRight=Water\n").Tiles[0];
        Assert.Equal("Road", t.Rotated(1).Edges.Top);
        Assert.Equal("Water", t.Rotated(1).Corners.TopRight.Terrain);

        // And it is the turn InteriorBorder already reads tiles by: a border terrain on the tile's bottom right,
        // turned once, borders the area on its top right.
        var edges = TwoDA.Parse(Encoding.UTF8.GetBytes("2DA V2.0\n\n  Corner1 Edge Corner2 Height Model\n0 Wall **** Wall 0 cap\n"));
        var ini = Ini.Parse(Encoding.UTF8.GetBytes("[GENERAL]\nInterior=1\nBorder=Wall\n[TILE0]\nBottomRight=Wall\nTopRight=Floor\nTopLeft=Floor\nBottomLeft=Floor\n"));
        var placed = InteriorBorder.Build(ini, edges, 1, 1, [new(0, 1, 0)]);
        Assert.Contains(placed, p => p.X == 1 && p.Y == 1);
        Assert.DoesNotContain(placed, p => p.X == 1 && p.Y == -1);
    }

    /// <summary>Request 235: downloaded tilesets (isc08) hold garbage in Doors= and the counts; only the sections there are count.</summary>
    [Fact]
    public void GarbageCountsAreHeldToTheSectionsTheFileHas()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var set = Parse("[TILES]\nCount=1597059170\n[TILE0]\nModel=a01\nDoors=1597059170\nSounds=14372616\n"
            + "[TILE0DOOR0]\nType=3\nX=1.5\n[TILE0DOOR1]\nType=4\n[TILE0DOOR3]\nType=9\n"
            + "[GROUPS]\nCount=5449476\n[GROUP0]\nRows=100000\nColumns=100000\nTile0=0\n");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5));
        Assert.True(set.Tiles.Count <= 7);                                      // no more than the file has sections
        var t = set.Tiles[0];
        Assert.Equal(new[] { 3, 4 }, t.Doors.Select(d => d.Type));              // DOOR2 is missing: DOOR3 is not reached
        Assert.Equal(1.5f, t.Doors[0].X);
        Assert.Equal(2, TilesetTile.DoorCount(Ini.Parse(Encoding.UTF8.GetBytes("[TILE0]\nDoors=2\n[TILE0DOOR0]\n[TILE0DOOR1]\n[TILE0DOOR2]\n")), 0));
        Assert.Equal(3, TilesetTile.DoorCount(Ini.Parse(Encoding.UTF8.GetBytes("[TILE0]\nDoors=3\n")), 0));   // a few missing stay, as before
        Assert.True(set.Groups.Count <= 10);
    }

    [Fact]
    public void ATilesModelIsAskedByIdEvenPastTheDeclaredCount()
    {
        var set = Parse("[TILES]\nCount=1\n[TILE0]\nModel=a01\n[TILE1]\nModel=a02\n");
        Assert.Equal("a01", set.ModelOf(0));
        Assert.Null(set.Tile(1));
        Assert.Equal("a02", set.ModelOf(1));
        Assert.Equal("", set.ModelOf(2));
        Assert.Equal("", set.ModelOf(-1));
    }

    [Fact]
    public void LoadReadsATilesetOnceAndNullForNone()
    {
        using var rm = new ResMan(new GamePaths("", ""));
        Assert.Null(Tileset.Load(rm, "nothere"));
        Assert.Null(Tileset.Load(rm, ""));
    }

    static ResMan Base => ResMan.ForClient(TestData.Paths, Array.Empty<string>(), "");

    [DataFact]
    public void EveryTilesetOfTheGameReadsAndAgreesWithItsFile()
    {
        using var rm = Base;
        var names = rm.All(ResType.Set).Select(k => k.ResRef).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Assert.NotEmpty(names);
        foreach (var name in names)
        {
            var set = Tileset.Load(rm, name);
            Assert.NotNull(set);
            Assert.Same(set, Tileset.Load(rm, name.ToUpperInvariant()));
            var raw = Ini.Parse(rm.Read(name, ResType.Set)!);

            Assert.Equal(raw.GetInt("TILES", "Count"), set.Tiles.Count);
            Assert.Equal(raw.GetInt("TERRAIN TYPES", "Count"), set.Terrains.Count);
            Assert.Equal(raw.GetInt("CROSSER TYPES", "Count"), set.Crossers.Count);
            Assert.Equal(raw.GetInt("GROUPS", "Count"), set.Groups.Count);
            Assert.Equal(raw.GetInt("PRIMARY RULES", "Count"), set.PrimaryRules.Count);
            Assert.True(set.Transition > 0, name);
            Assert.All(set.Terrains, t => Assert.NotEqual("", t.Name));

            foreach (var t in set.Tiles)
            {
                string s = "TILE" + t.Id;
                Assert.Equal(raw.Get(s, "Model"), t.Model);
                Assert.Equal(raw.GetInt(s, "Doors"), t.Doors.Count);
                Assert.Equal(raw.Get(s, "TopLeft") + new string('+', Math.Max(0, raw.GetInt(s, "TopLeftHeight"))), t.Corners.TopLeft.Label);
                Assert.Equal(raw.Get(s, "Bottom"), t.Edges.Bottom);
                // Four quarter turns bring a tile back.
                var (c, e) = t.Rotated(4);
                Assert.Equal((t.Corners, t.Edges), (c, e));
            }
            foreach (var g in set.Groups)
            {
                Assert.Equal(Math.Max(0, g.Rows) * Math.Max(0, g.Columns), g.Tiles.Count);
                Assert.All(g.Tiles, id => Assert.True(id >= -1 && id < set.Tiles.Count, $"{name} group {g.Name} tile {id}"));
            }
        }
    }
}
