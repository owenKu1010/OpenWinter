using System.Text;
using Xunit;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using OpenWinter.Editor.Tiles;

namespace OpenWinter.Editor.Tests;

public class TileTests
{
    /// <summary>A small tileset: grass and water with every way they meet, a road, a hill and a two-tile feature.</summary>
    internal static Tileset Set()
    {
        var text = new StringBuilder("[GENERAL]\nDefault=Grass\nTransition=5.0\nHasHeightTransition=1\n[TERRAIN TYPES]\nCount=2\n[TERRAIN0]\nName=Grass\n[TERRAIN1]\nName=Water\n[CROSSER TYPES]\nCount=1\n[CROSSER0]\nName=Road\n");
        var tiles = new List<string>();
        void Tile(string tl, string tr, string br, string bl, string edges = "", string heights = "0000")
        {
            string[] e = (edges + ",,,").Split(',');
            tiles.Add($"Model=t{tiles.Count:00}\nTopLeft={tl}\nTopRight={tr}\nBottomRight={br}\nBottomLeft={bl}\nTop={e[0]}\nRight={e[1]}\nBottom={e[2]}\nLeft={e[3]}\n" +
                $"TopLeftHeight={heights[0]}\nTopRightHeight={heights[1]}\nBottomRightHeight={heights[2]}\nBottomLeftHeight={heights[3]}\n");
        }
        const string g = "Grass", w = "Water";
        Tile(g, g, g, g);                     // 0 plain grass
        Tile(w, w, w, w);                     // 1 open water
        Tile(w, g, g, g);                     // 2 one corner of water
        Tile(w, w, g, g);                     // 3 a shore
        Tile(w, w, w, g);                     // 4 one corner of grass
        Tile(w, g, w, g);                     // 5 two corners of water across
        Tile(g, g, g, g, "Road,,Road,");      // 6 a road straight through
        Tile(g, g, g, g, "Road,,,");          // 7 a road's end
        Tile(g, g, g, g, "", "1000");         // 8 one corner raised
        Tile(g, g, g, g, "", "1100");         // 9 a slope
        Tile(g, g, g, g, "", "1110");         // 10 three corners raised
        Tile(g, g, g, g, "", "1010");         // 11 two raised across
        Tile(g, g, g, g);                     // 12 a well: the feature's left tile
        Tile(g, g, g, g);                     // 13 the feature's right tile
        text.Append($"[TILES]\nCount={tiles.Count}\n");
        for (int i = 0; i < tiles.Count; i++) text.Append($"[TILE{i}]\n{tiles[i]}");
        text.Append("[GROUPS]\nCount=1\n[GROUP0]\nName=Well\nStrRef=-1\nRows=1\nColumns=2\nTile0=12\nTile1=13\n");
        return Tileset.Parse(Encoding.Latin1.GetBytes(text.ToString()), "test");
    }

    internal static GffDocument Area(int width, int height, int tile = 0)
    {
        var are = new GffDocument { FileType = "ARE " };
        are.Root.Set("Width", GffType.Int, (uint)width);
        are.Root.Set("Height", GffType.Int, (uint)height);
        var list = new List<GffStruct>();
        for (int i = 0; i < width * height; i++)
        {
            var t = new GffStruct { Id = 1 };
            t.Set("Tile_ID", GffType.Int, (uint)tile);
            t.Set("Tile_Orientation", GffType.Int, 0u);
            t.Set("Tile_Height", GffType.Int, 0u);
            list.Add(t);
        }
        are.Root.Set("Tile_List", GffType.List, list);
        return GffDocument.Load(are.Serialize());
    }

    static bool Whole(TileMap map) => Enumerable.Range(0, map.Cells.Length).All(i => map.Fits(i % map.Width, i / map.Width));

    [Fact]
    public void ASetFileIsReadAsTerrainsTilesAndGroups()
    {
        var set = Set();
        Assert.Equal(["grass", "water"], set.Terrains);
        Assert.Equal(["road"], set.Crossers);
        Assert.Equal("Water", set.Spell("water"));
        Assert.Equal("grass", set.Default);
        Assert.True(set.HasHeight);
        Assert.Equal(14, set.Tiles.Count);
        Assert.Equal(["water", "grass", "grass", "grass"], set.Tile(2)!.Corners);
        Assert.Equal(["road", "", "road", ""], set.Tile(6)!.Edges);
        Assert.Equal([1, 1, 0, 0], set.Tile(9)!.Heights);
        var well = Assert.Single(set.Groups);
        Assert.Equal((1, 2), (well.Rows, well.Columns));
        Assert.True(set.Tile(12)!.InGroup);
        Assert.False(set.Tile(0)!.InGroup);
        Assert.Null(set.Tile(99));
    }

    [Fact]
    public void ATurnedTileShowsItsCornersMovedRound()
    {
        var set = Set();
        // Turned once, the corner the file calls top left lies at the bottom left.
        Assert.Equal(["grass", "grass", "grass", "water"], TileMap.Turned(set.Tile(2)!, 1).Corners);
        Assert.Equal(["", "road", "", "road"], TileMap.Turned(set.Tile(6)!, 1).Edges);
        Assert.Equal([0, 0, 1, 1], TileMap.Turned(set.Tile(9)!, 2).Heights);
    }

    [Fact]
    public void ATerrainAtACornerChangesTheFourTilesAroundIt()
    {
        var set = Set();
        var are = Area(4, 4);
        var map = TileMap.Read(are, set)!;
        Assert.True(Whole(map));
        var stroke = new TileStroke(map, new TileSolver(set));
        stroke.SetTerrain(2, 2, "water");
        Assert.True(stroke.Solve());
        Assert.True(Whole(stroke.Map));
        Assert.Equal([5, 6, 9, 10], stroke.Changed().Order());
        Assert.All(stroke.Changed(), i => Assert.Equal(2, stroke.Map.Cells[i].Id));
        Assert.Equal("water", stroke.Map.Terrain[stroke.Map.CornerAt(2, 2)]);
        // The four are the same tile, each turned to put its water at the shared corner.
        Assert.Equal(4, stroke.Changed().Select(i => stroke.Map.Cells[i].Orientation).Distinct().Count());
    }

    [Fact]
    public void AStrokeIsOneChangeThatUndoes()
    {
        var set = Set();
        var are = Area(4, 4);
        var before = are.Serialize();
        var stroke = new TileStroke(TileMap.Read(are, set)!, new TileSolver(set));
        stroke.SetTerrain(1, 1, "water");
        stroke.SetTerrain(2, 1, "water");
        Assert.True(stroke.Solve());
        var history = new CommandStack();
        history.Do(stroke.Command(are, "Paint ground")!);
        var after = TileMap.Read(are, set)!;
        Assert.True(Whole(after));
        Assert.Equal(stroke.Map.Cells, after.Cells);
        Assert.Contains(after.Cells, c => c.Id == 3); // a shore between the two corners
        history.Undo();
        Assert.Equal(before, are.Serialize());
        history.Redo();
        Assert.Equal(stroke.Map.Cells, TileMap.Read(are, set)!.Cells);
    }

    [Fact]
    public void AStrokeThatChangesNothingIsNoChange()
    {
        var set = Set();
        var are = Area(3, 3);
        var stroke = new TileStroke(TileMap.Read(are, set)!, new TileSolver(set));
        stroke.SetTerrain(1, 1, "grass");
        Assert.True(stroke.Solve());
        Assert.Null(stroke.Command(are, "Paint ground"));
    }

    [Fact]
    public void ObjectsGoUpAndDownWithTheGroundUnderThem()
    {
        var set = Set();
        var map = TileMap.Read(Area(4, 4), set)!;
        var git = new GffDocument { FileType = "GIT " };
        GffStruct Thing(uint id, string x, string y, string z, float px, float py, float pz)
        {
            var s = new GffStruct { Id = id };
            s.Set(x, GffType.Float, BitConverter.SingleToUInt32Bits(px));
            s.Set(y, GffType.Float, BitConverter.SingleToUInt32Bits(py));
            s.Set(z, GffType.Float, BitConverter.SingleToUInt32Bits(pz));
            return s;
        }
        git.Root.Set("WaypointList", GffType.List, new List<GffStruct>
        {
            Thing(5, "XPosition", "YPosition", "ZPosition", 20, 20, 0.5f), // on the corner raised
            Thing(5, "XPosition", "YPosition", "ZPosition", 25, 20, 0),    // half way down the slope
            Thing(5, "XPosition", "YPosition", "ZPosition", 5, 5, 0),      // on ground left alone
        });
        git.Root.Set("Placeable List", GffType.List, new List<GffStruct> { Thing(9, "X", "Y", "Z", 20, 15, 1) });
        var stroke = new TileStroke(map, new TileSolver(set));
        stroke.Raise(2, 2, 1);
        Assert.True(stroke.Solve());
        var (lift, count) = stroke.LiftObjects(git, "Paint ground");
        Assert.Equal(3, count);
        var stack = new CommandStack();
        stack.Do(lift!);
        float Z(string list, int i, string z) => BitConverter.UInt32BitsToSingle(git.Root.GetList(list)[i].GetUInt(z));
        Assert.Equal(0.5f + set.Transition, Z("WaypointList", 0, "ZPosition"), 3);
        Assert.Equal(set.Transition / 2, Z("WaypointList", 1, "ZPosition"), 3);
        Assert.Equal(0f, Z("WaypointList", 2, "ZPosition"), 3);
        Assert.Equal(1 + set.Transition / 2, Z("Placeable List", 0, "Z"), 3);
        stack.Undo();
        Assert.Equal(0.5f, Z("WaypointList", 0, "ZPosition"), 3);
        // A stroke that changes no height moves nothing.
        var flat = new TileStroke(map, new TileSolver(set));
        Assert.Equal(0, flat.LiftObjects(git, "Paint ground").Count);
    }

    [Fact]
    public void ARaisedCornerLiftsTheGroundAroundIt()
    {
        var set = Set();
        var map = TileMap.Read(Area(4, 4), set)!;
        var stroke = new TileStroke(map, new TileSolver(set));
        stroke.Raise(2, 2, 1);
        Assert.True(stroke.Solve());
        Assert.True(Whole(stroke.Map));
        Assert.Equal(1, stroke.Map.Level[stroke.Map.CornerAt(2, 2)]);
        Assert.All(stroke.Changed(), i => Assert.Equal(8, stroke.Map.Cells[i].Id));
        // Raised again, the corner stands two levels up: no tile shows that, so its neighbours come up with it.
        var again = new TileStroke(stroke.Map, new TileSolver(set));
        again.Raise(2, 2, 1);
        Assert.True(again.Solve());
        Assert.True(Whole(again.Map));
        Assert.Equal(2, again.Map.Level[again.Map.CornerAt(2, 2)]);
    }

    [Fact]
    public void ARoadRunsAcrossTheEdgesAsked()
    {
        var set = Set();
        var map = TileMap.Read(Area(3, 3), set)!;
        var stroke = new TileStroke(map, new TileSolver(set));
        stroke.SetEdge(1, 1, 0, "road");
        stroke.SetEdge(1, 1, 2, "road");
        Assert.True(stroke.Solve());
        Assert.True(Whole(stroke.Map));
        Assert.Equal(6, stroke.Map.Cells[1 + 1 * 3].Id);
        Assert.Equal(7, stroke.Map.Cells[1 + 2 * 3].Id); // the road ends in the tiles above and below
        Assert.Equal(7, stroke.Map.Cells[1 + 0 * 3].Id);
    }

    [Fact]
    public void AFeatureIsPlacedWholeOrNotAtAll()
    {
        var set = Set();
        var map = TileMap.Read(Area(3, 2), set)!;
        var stroke = new TileStroke(map, new TileSolver(set));
        Assert.False(stroke.PlaceGroup(set.Groups[0], 2, 0, 0)); // its right tile would lie outside
        Assert.True(stroke.PlaceGroup(set.Groups[0], 1, 1, 0));
        Assert.True(stroke.Solve());
        Assert.Equal((12, 13), (stroke.Map.Cells[1 + 3].Id, stroke.Map.Cells[2 + 3].Id));
        // Turned a quarter, it stands upright: two rows of one tile.
        var turned = new TileStroke(map, new TileSolver(set));
        Assert.False(turned.PlaceGroup(set.Groups[0], 0, 1, 1));
        Assert.True(turned.PlaceGroup(set.Groups[0], 0, 0, 1));
        Assert.Equal(2, turned.Changed().Count());
        Assert.All(turned.Changed(), i => Assert.Equal(1, turned.Map.Cells[i].Orientation));
    }

    [Fact]
    public void PlainGroundIsPickedBeforeFeatures()
    {
        var set = Set();
        var solver = new TileSolver(set);
        var map = TileMap.Read(Area(2, 2), set)!;
        var choices = solver.Choices(map, 0, 0);
        Assert.Contains(choices, c => c.Id == 12);
        for (int x = 0; x < 20; x++) Assert.Equal(0, TileSolver.Pick(choices, set, x, 3).Id);
        Assert.Equal(3, TileStroke.Variants(map, solver, 0, 0).Count); // plain grass and the feature's two tiles
    }
}
