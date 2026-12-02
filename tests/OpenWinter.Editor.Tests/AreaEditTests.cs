using System.Text;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using OpenWinter.Editor.Tiles;
using Xunit;

namespace OpenWinter.Editor.Tests;

public sealed class AreaEditTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "ow-area-" + Guid.NewGuid().ToString("N"));

    public AreaEditTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    static uint Bits(float f) => BitConverter.SingleToUInt32Bits(f);

    static GffDocument Git(params (float X, float Y)[] waypoints)
    {
        var doc = new GffDocument { FileType = "GIT " };
        doc.Root.Set("WaypointList", GffType.List, waypoints.Select(p =>
        {
            var w = new GffStruct { Id = 5 };
            w.Set("XPosition", GffType.Float, Bits(p.X));
            w.Set("YPosition", GffType.Float, Bits(p.Y));
            w.Set("ZPosition", GffType.Float, Bits(0));
            return w;
        }).ToList());
        return GffDocument.Load(doc.Serialize());
    }

    static bool Whole(TileMap map) => Enumerable.Range(0, map.Cells.Length).All(i => map.Fits(i % map.Width, i / map.Width));

    [Fact]
    public void An_area_grows_at_two_sides_with_ground_like_what_was_there()
    {
        var set = TileTests.Set();
        var are = TileTests.Area(2, 2, 1); // open water
        var before = are.Root.GetList("Tile_List");
        var stack = new CommandStack();
        var result = AreaEdit.Resize(are, null, set, new TileSolver(set), 0, 1, 0, 2);
        Assert.Null(result.Error);
        Assert.Equal((3, 4, 8, 0), (result.Width, result.Height, result.NewTiles, result.ChangedTiles));
        stack.Do(result.Command!);

        var map = TileMap.Read(are, set)!;
        Assert.Equal((3, 4), (map.Width, map.Height));
        Assert.All(map.Cells, c => Assert.Equal(1, c.Id));
        Assert.True(Whole(map));
        // The cells that were there are the same entries, at their new places in the list.
        var after = are.Root.GetList("Tile_List");
        Assert.Same(before[0], after[0]);
        Assert.Same(before[3], after[1 + 1 * 3]);

        stack.Undo();
        Assert.Equal(2u, are.Root.GetUInt("Width"));
        Assert.Same(before, are.Root.GetList("Tile_List"));
        Assert.Equal(TileTests.Area(2, 2, 1).Serialize(), are.Serialize());
    }

    [Fact]
    public void New_ground_joins_a_shore_at_the_side_it_is_added_to()
    {
        var set = TileTests.Set();
        var are = TileTests.Area(2, 1);
        // The east cell is a shore: water at its north side.
        are.Root.GetList("Tile_List")[1].Set("Tile_ID", GffType.Int, 3u);
        var map = TileMap.Read(are, set)!;
        // The west cell has to meet it; let a stroke settle the area first.
        var stroke = new TileStroke(map, new TileSolver(set));
        stroke.SetTerrain(1, 1, "water");
        stroke.SetTerrain(2, 1, "water");
        Assert.True(stroke.Solve());
        new CommandStack().Do(stroke.Command(are, "Paint")!);

        var result = AreaEdit.Resize(are, null, set, new TileSolver(set), 0, 2, 0, 1);
        Assert.Null(result.Error);
        new CommandStack().Do(result.Command!);
        var grown = TileMap.Read(are, set)!;
        Assert.Equal((4, 2), (grown.Width, grown.Height));
        Assert.True(Whole(grown));
        Assert.DoesNotContain(grown.Cells, c => c.Id < 0);
    }

    [Fact]
    public void Tiles_added_at_the_west_or_south_move_every_object_with_the_ground()
    {
        var set = TileTests.Set();
        var are = TileTests.Area(2, 2);
        var git = Git((5, 15), (15, 5));
        var stack = new CommandStack();
        var result = AreaEdit.Resize(are, git, set, new TileSolver(set), 1, 0, 2, 0);
        Assert.Equal(0, result.Outside);
        stack.Do(result.Command!);
        var objects = AreaObjects.Read(git);
        Assert.Equal((15f, 35f), (objects[0].X, objects[0].Y));
        Assert.Equal((25f, 25f), (objects[1].X, objects[1].Y));
        stack.Undo();
        Assert.Equal((5f, 15f), (AreaObjects.Read(git)[0].X, AreaObjects.Read(git)[0].Y));
        Assert.Equal(Git((5, 15), (15, 5)).Serialize(), git.Serialize());
    }

    [Fact]
    public void A_smaller_area_keeps_the_objects_left_outside_and_counts_them()
    {
        var set = TileTests.Set();
        var are = TileTests.Area(3, 3);
        var git = Git((5, 5), (25, 25), (15, 15));
        var result = AreaEdit.Resize(are, git, set, new TileSolver(set), -1, -1, 0, 0);
        Assert.Null(result.Error);
        Assert.Equal((1, 3, 0, 2), (result.Width, result.Height, result.NewTiles, result.Outside));
        new CommandStack().Do(result.Command!);
        Assert.Equal(3, are.Root.GetList("Tile_List").Count);
        Assert.Equal(3, AreaObjects.Read(git).Count);
        Assert.Equal(-5f, AreaObjects.Read(git)[0].X);
    }

    [Fact]
    public void Sizes_out_of_range_are_refused()
    {
        var set = TileTests.Set();
        var solver = new TileSolver(set);
        Assert.NotNull(AreaEdit.Resize(TileTests.Area(2, 2), null, set, solver, 0, 0, 0, 0).Error);
        Assert.NotNull(AreaEdit.Resize(TileTests.Area(2, 2), null, set, solver, -2, 0, 0, 0).Error);
        Assert.NotNull(AreaEdit.Resize(TileTests.Area(2, 2), null, set, solver, 0, 31, 0, 0).Error);
        Assert.Null(AreaEdit.Resize(TileTests.Area(2, 2), null, set, solver, 0, 30, 0, 0).Error);
    }

    [Fact]
    public void Area_names_are_cleaned_and_numbered()
    {
        using var erf = ErfArchive.FromBytes(ErfArchiveTests.Build(("cave", AreaEdit.Are, [1]), ("mill", AreaEdit.Git, [1])));
        Assert.Equal("old_mill_2", AreaEdit.CleanName(" Old Mill-2! "));
        Assert.Equal("cave001", AreaEdit.FreeAreaName(erf, "Cave"));
        Assert.Equal("mill001", AreaEdit.FreeAreaName(erf, "mill"));
        Assert.Equal("area", AreaEdit.FreeAreaName(erf, "新区域"));
        Assert.Equal("barn", AreaEdit.FreeAreaName(erf, "barn"));
    }

    string Module()
    {
        var ifo = new GffDocument { FileType = "IFO " };
        var first = new GffStruct { Id = 6 };
        first.Set("Area_Name", GffType.ResRef, "cave"u8.ToArray());
        ifo.Root.Set("Mod_Area_list", GffType.List, new List<GffStruct> { first });
        var cave = TileTests.Area(2, 2);
        cave.Root.Set("Tileset", GffType.ResRef, "test"u8.ToArray());
        cave.Root.Set("Flags", GffType.Dword, 4u);
        cave.Root.Set("SunFogAmount", GffType.Byte, 7u);
        cave.Root.Set("Name", GffType.LocString, new GffLocString { Texts = [new GffLocText { Id = 0, Raw = "Cave"u8.ToArray() }] });
        string path = Path.Combine(_dir, "m.mod");
        File.WriteAllBytes(path, ErfArchiveTests.Build(("module", AreaEdit.Ifo, ifo.Serialize()), ("cave", AreaEdit.Are, cave.Serialize()), ("cave", AreaEdit.Git, Git().Serialize())));
        return path;
    }

    [Fact]
    public void A_new_area_is_three_files_and_an_entry_in_the_module_and_is_saved()
    {
        var set = TileTests.Set();
        string path = Module();
        using (var module = ModuleFile.Open(path))
        {
            var stack = new CommandStack();
            var made = AreaEdit.Create(module, set, new TileSolver(set), "test", "Old Mill", "", 4, 3);
            Assert.Null(made.Error);
            Assert.Equal("old_mill", made.ResRef);
            stack.Do(made.Command!);

            var index = ModuleIndex.Build(module);
            var area = index.Areas.Single(a => a.ResRef == "old_mill");
            Assert.Equal(("Old Mill", 4, 3, "test"), (area.Name, area.Width, area.Height, area.Tileset));
            var are = module.Gff(module.Archive.Find("old_mill", AreaEdit.Are)!);
            var map = TileMap.Read(are, set)!;
            Assert.All(map.Cells, c => Assert.Equal(0, c.Id));
            Assert.True(Whole(map));
            Assert.Equal(7u, are.Root.GetUInt("SunFogAmount")); // lit as the module's other area of this tileset
            Assert.NotNull(module.Archive.Find("old_mill", AreaEdit.Gic));
            Assert.Empty(AreaObjects.Read(module.Gff(module.Archive.Find("old_mill", AreaEdit.Git)!)));
            // A second of the same name gets a number.
            Assert.Equal("old_mill001", AreaEdit.Create(module, set, new TileSolver(set), "test", "Old Mill", "", 2, 2).ResRef);

            stack.Undo();
            Assert.Equal(3, module.Archive.Items.Count);
            Assert.Single(ModuleIndex.Build(module).Areas);
            stack.Redo();
            module.Save();
        }
        using var saved = ModuleFile.Open(path);
        Assert.Equal(6, saved.Archive.Items.Count);
        Assert.Equal(["cave", "old_mill"], ModuleIndex.Build(saved).Areas.Select(a => a.ResRef));
    }

    [Fact]
    public void A_new_area_is_refused_when_too_large()
    {
        var set = TileTests.Set();
        using var module = ModuleFile.Open(Module());
        Assert.NotNull(AreaEdit.Create(module, set, new TileSolver(set), "test", "Big", "", 33, 2).Error);
        Assert.NotNull(AreaEdit.Create(module, set, new TileSolver(set), "test", "Flat", "", 4, 0).Error);
    }

    [Fact]
    public void A_copied_area_has_the_tiles_and_objects_of_the_first_under_a_new_name()
    {
        string path = Module();
        using (var module = ModuleFile.Open(path))
        {
            var stack = new CommandStack();
            int files = module.Archive.Items.Count;
            var git = module.Gff(module.Archive.Find("cave", AreaEdit.Git)!);
            int objects = AreaObjects.Read(git).Count;
            var made = AreaEdit.Copy(module, "cave", "Second Cave", "");
            Assert.Null(made.Error);
            Assert.Equal("cave001", made.ResRef);
            stack.Do(made.Command!);

            var index = ModuleIndex.Build(module);
            var first = index.Areas.Single(a => a.ResRef == "cave");
            var second = index.Areas.Single(a => a.ResRef == "cave001");
            Assert.Equal(("Second Cave", first.Width, first.Height, first.Tileset), (second.Name, second.Width, second.Height, second.Tileset));
            var are = module.Gff(module.Archive.Find("cave001", AreaEdit.Are)!);
            Assert.Equal("cave001", Encoding.ASCII.GetString(are.Root.GetRaw("Tag")!));
            Assert.Equal(module.Gff(module.Archive.Find("cave", AreaEdit.Are)!).Root.GetList("Tile_List").Count, are.Root.GetList("Tile_List").Count);
            Assert.Equal(objects, AreaObjects.Read(module.Gff(module.Archive.Find("cave001", AreaEdit.Git)!)).Count);
            Assert.NotEqual("Second Cave", first.Name);
            Assert.Equal("mill", AreaEdit.Copy(module, "cave", "", "Mill").ResRef);
            Assert.NotNull(AreaEdit.Copy(module, "nowhere", "x", "").Error);

            stack.Undo();
            Assert.Equal(files, module.Archive.Items.Count);
            stack.Redo();
            module.Save();
        }
        using var saved = ModuleFile.Open(path);
        Assert.Equal(["cave", "cave001"], ModuleIndex.Build(saved).Areas.Select(a => a.ResRef));
    }

    [Fact]
    public void An_area_is_deleted_with_its_files_and_comes_back_on_undo_but_not_the_start_or_the_only_one()
    {
        string path = Module();
        using (var module = ModuleFile.Open(path))
        {
            var stack = new CommandStack();
            Assert.NotNull(AreaEdit.Delete(module, "cave").Error); // the only one
            stack.Do(AreaEdit.Copy(module, "cave", "Second Cave", "")!.Command!);
            int files = module.Archive.Items.Count;
            var ifo = module.Gff(module.Archive.Find("module", AreaEdit.Ifo)!);
            ifo.Root.Set("Mod_Entry_Area", GffType.ResRef, Encoding.ASCII.GetBytes("cave"));
            Assert.NotNull(AreaEdit.Delete(module, "cave").Error); // the module starts there
            Assert.NotNull(AreaEdit.Delete(module, "nowhere").Error);

            // An unsaved change to the area comes back with it.
            var are = module.Gff(module.Archive.Find("cave001", AreaEdit.Are)!);
            are.Root.Set("ChanceRain", GffType.Int, 55u);
            var gone = AreaEdit.Delete(module, "cave001");
            Assert.Null(gone.Error);
            stack.Do(gone.Command!);
            Assert.Equal(["cave"], ModuleIndex.Build(module).Areas.Select(a => a.ResRef));
            Assert.Null(module.Archive.Find("cave001", AreaEdit.Are));
            Assert.Null(module.Archive.Find("cave001", AreaEdit.Git));
            Assert.True(module.Archive.Items.Count < files);

            stack.Undo();
            Assert.Equal(files, module.Archive.Items.Count);
            Assert.Equal(["cave", "cave001"], ModuleIndex.Build(module).Areas.Select(a => a.ResRef));
            Assert.Equal(55u, module.Gff(module.Archive.Find("cave001", AreaEdit.Are)!).Root.GetUInt("ChanceRain"));
            stack.Redo();
            module.Save();
            stack.Undo(); // after the save, the area still comes back
            Assert.Equal(55u, module.Gff(module.Archive.Find("cave001", AreaEdit.Are)!).Root.GetUInt("ChanceRain"));
            stack.Redo();
            module.Save();
        }
        using var saved = ModuleFile.Open(path);
        Assert.Equal(["cave"], ModuleIndex.Build(saved).Areas.Select(a => a.ResRef));
        Assert.Null(saved.Archive.Find("cave001", AreaEdit.Gic));
    }
}
