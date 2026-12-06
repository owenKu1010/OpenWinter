using System.Text;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public class SpawnPointEditTests
{
    static uint Bits(float f) => BitConverter.SingleToUInt32Bits(f);

    static GffStruct Spawn(float x, float y, float facing)
    {
        var p = new GffStruct { Id = 0 };
        p.Set("X", GffType.Float, Bits(x));
        p.Set("Y", GffType.Float, Bits(y));
        p.Set("Z", GffType.Float, Bits(0));
        p.Set("Orientation", GffType.Float, Bits(facing));
        return p;
    }

    /// <summary>An area with one encounter at 10, 20 and two spawn points, at (30, 40) and (50, 60).</summary>
    static (GffDocument Git, AreaObject Encounter) Area(bool withPoints = true)
    {
        var doc = new GffDocument { FileType = "GIT " };
        var encounter = new GffStruct { Id = 7 };
        encounter.Set("XPosition", GffType.Float, Bits(10));
        encounter.Set("YPosition", GffType.Float, Bits(20));
        encounter.Set("ZPosition", GffType.Float, Bits(0));
        encounter.Set("Geometry", GffType.List, OutlineEdit.Square(AreaObjectKind.Encounter, 4));
        if (withPoints) encounter.Set("SpawnPointList", GffType.List, new List<GffStruct> { Spawn(30, 40, 1.5f), Spawn(50, 60, 2.5f) });
        doc.Root.Set("Encounter List", GffType.List, new List<GffStruct> { encounter });
        var git = GffDocument.Load(doc.Serialize());
        return (git, AreaObjects.Read(git).Single());
    }

    [Fact]
    public void Spawn_points_are_read_in_area_coordinates()
    {
        var (_, encounter) = Area();
        Assert.Equal([(30f, 40f, 0f, 1.5f), (50f, 60f, 0f, 2.5f)], SpawnPointEdit.Points(encounter));
    }

    [Fact]
    public void A_spawn_point_moves_and_undo_puts_it_back()
    {
        var (git, encounter) = Area();
        var before = git.Serialize();
        var stack = new CommandStack();
        stack.Do(SpawnPointEdit.Move(encounter, 1, 5, 6, 1)!);
        Assert.Equal((5f, 6f, 1f, 2.5f), SpawnPointEdit.Points(encounter)[1]);
        Assert.Equal((30f, 40f, 0f, 1.5f), SpawnPointEdit.Points(encounter)[0]);
        stack.Undo();
        Assert.Equal(before, git.Serialize());
        Assert.Null(SpawnPointEdit.Move(encounter, 2, 0, 0, 0));
    }

    [Fact]
    public void A_spawn_point_is_added_facing_as_the_last_and_removed_again()
    {
        var (git, encounter) = Area();
        var before = git.Serialize();
        var stack = new CommandStack();
        stack.Do(SpawnPointEdit.Add(encounter, 7, 8, 9)!);
        Assert.Equal(3, SpawnPointEdit.Points(encounter).Count);
        Assert.Equal((7f, 8f, 9f, 2.5f), SpawnPointEdit.Points(encounter)[2]);
        stack.Do(SpawnPointEdit.Remove(encounter, 0)!);
        Assert.Equal([(50f, 60f, 0f, 2.5f), (7f, 8f, 9f, 2.5f)], SpawnPointEdit.Points(encounter));
        stack.Undo();
        stack.Undo();
        Assert.Equal(before, git.Serialize());
    }

    [Fact]
    public void An_encounter_without_the_list_gets_it_with_its_first_point()
    {
        var (git, encounter) = Area(withPoints: false);
        var before = git.Serialize();
        Assert.Empty(SpawnPointEdit.Points(encounter));
        var stack = new CommandStack();
        stack.Do(SpawnPointEdit.Add(encounter, 1, 2, 3)!);
        var point = Assert.Single(encounter.Node.GetList("SpawnPointList"));
        Assert.Equal(0u, point.Id);
        Assert.Equal((1f, 2f, 3f, 0f), SpawnPointEdit.Points(encounter)[0]);
        stack.Undo();
        Assert.Equal(before, git.Serialize());
    }

    [Fact]
    public void Moving_the_encounter_takes_its_spawn_points_along()
    {
        var (git, encounter) = Area();
        var before = git.Serialize();
        var stack = new CommandStack();
        stack.Do(ObjectEdit.Move(encounter, 13, 18, 0));
        Assert.Equal([(33f, 38f, 0f, 1.5f), (53f, 58f, 0f, 2.5f)], SpawnPointEdit.Points(encounter));
        stack.Undo();
        Assert.Equal(before, git.Serialize());
    }

    [Fact]
    public void A_copied_encounter_has_its_own_spawn_points_beside_the_original()
    {
        var (git, encounter) = Area();
        var (command, _) = ObjectEdit.Duplicate(git, encounter, 1, 0);
        command.Do();
        var both = AreaObjects.Read(git);
        Assert.Equal([(30f, 40f, 0f, 1.5f), (50f, 60f, 0f, 2.5f)], SpawnPointEdit.Points(both[0]));
        Assert.Equal([(31f, 40f, 0f, 1.5f), (51f, 60f, 0f, 2.5f)], SpawnPointEdit.Points(both[1]));
    }

    [Fact]
    public void Other_kinds_have_no_spawn_points()
    {
        var doc = new GffDocument { FileType = "GIT " };
        var waypoint = new GffStruct { Id = 5 };
        waypoint.Set("XPosition", GffType.Float, Bits(1));
        doc.Root.Set("WaypointList", GffType.List, new List<GffStruct> { waypoint });
        var o = AreaObjects.Read(GffDocument.Load(doc.Serialize())).Single();
        Assert.Empty(SpawnPointEdit.Points(o));
        Assert.Null(SpawnPointEdit.Add(o, 0, 0, 0));
    }
}

public sealed class ResourceEditTests : IDisposable
{
    const ushort Utc = 2027;
    readonly string _dir = Path.Combine(Path.GetTempPath(), "ow-resource-" + Guid.NewGuid().ToString("N"));

    public ResourceEditTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    static byte[] Blueprint(string tag, string resref)
    {
        var utc = new GffDocument { FileType = "UTC " };
        utc.Root.Set("Tag", GffType.String, Encoding.ASCII.GetBytes(tag));
        utc.Root.Set("TemplateResRef", GffType.ResRef, Encoding.ASCII.GetBytes(resref));
        return utc.Serialize();
    }

    string Module(params (string Name, ushort Type, byte[] Data)[] items)
    {
        string path = Path.Combine(_dir, "m.mod");
        File.WriteAllBytes(path, ErfArchiveTests.Build(items));
        return path;
    }

    [Fact]
    public void A_free_name_takes_the_first_free_number_and_fits()
    {
        using var erf = ErfArchive.FromBytes(ErfArchiveTests.Build(("goblin001", Utc, [1]), ("goblin002", 2025, [1])));
        Assert.Equal("goblin002", ResourceEdit.FreeName(erf, "Goblin", Utc)); // the other goblin002 is an item
        Assert.Equal("nw_averylongn001", ResourceEdit.FreeName(erf, "nw_averylongname1", Utc));
        Assert.Equal("copy001", ResourceEdit.FreeName(erf, "", Utc));
    }

    [Fact]
    public void A_copied_blueprint_is_a_new_resource_that_names_itself()
    {
        using var module = ModuleFile.Open(Module(("other", Utc, Blueprint("x", "other"))));
        var stack = new CommandStack();
        var (command, name) = ResourceEdit.CopyBlueprint(module, "nw_goblina", Utc, Blueprint("NW_GOBLINA", "nw_goblina"));
        Assert.Equal("nw_goblina001", name);
        stack.Do(command);
        var item = module.Archive.Find(name, Utc)!;
        var root = module.Gff(item).Root;
        Assert.Equal("nw_goblina001", Encoding.ASCII.GetString(root.GetRaw("TemplateResRef")!));
        Assert.Equal("NW_GOBLINA", Encoding.ASCII.GetString(root.GetRaw("Tag")!));
        Assert.True(module.Changed);
        // The next copy of the same blueprint gets the next number.
        Assert.Equal("nw_goblina002", ResourceEdit.CopyBlueprint(module, "nw_goblina", Utc, Blueprint("NW_GOBLINA", "nw_goblina")).Name);

        stack.Undo();
        Assert.Null(module.Archive.Find(name, Utc));
        Assert.Single(module.Archive.Items);
    }

    [Fact]
    public void Undo_and_redo_keep_what_was_changed_in_the_copy()
    {
        using var module = ModuleFile.Open(Module(("other", Utc, Blueprint("x", "other"))));
        var stack = new CommandStack();
        var (command, name) = ResourceEdit.CopyBlueprint(module, "nw_goblina", Utc, Blueprint("NW_GOBLINA", "nw_goblina"));
        stack.Do(command);
        var root = module.Gff(module.Archive.Find(name, Utc)!).Root;
        stack.Do(new SetFieldCommand(root, "Tag", GffType.String, "CHIEF"u8.ToArray(), "Change Tag"));

        stack.Undo(); // the tag
        stack.Undo(); // the copy
        Assert.Null(module.Archive.Find(name, Utc));
        stack.Redo();
        stack.Redo();
        var again = module.Gff(module.Archive.Find(name, Utc)!).Root;
        Assert.Same(root, again); // the history's changes still act on the tree that is shown
        Assert.Equal("CHIEF", Encoding.ASCII.GetString(again.GetRaw("Tag")!));
    }

    [Fact]
    public void The_copy_is_saved_and_can_still_be_undone_after_the_save()
    {
        string path = Module(("other", Utc, Blueprint("x", "other")));
        using (var module = ModuleFile.Open(path))
        {
            var stack = new CommandStack();
            var (command, name) = ResourceEdit.CopyBlueprint(module, "nw_goblina", Utc, Blueprint("NW_GOBLINA", "nw_goblina"));
            stack.Do(command);
            module.Save();
            Assert.False(module.Changed);
            using (var saved = ModuleFile.Open(path))
            {
                Assert.Equal(2, saved.Archive.Items.Count);
                Assert.Equal("NW_GOBLINA", Encoding.ASCII.GetString(saved.Gff(saved.Archive.Find(name, Utc)!).Root.GetRaw("Tag")!));
            }
            // The save reopened the file; the copy is found by its name and taken out all the same.
            stack.Undo();
            Assert.Null(module.Archive.Find(name, Utc));
            Assert.True(module.Changed);
            module.Save();
        }
        using var back = ModuleFile.Open(path);
        Assert.Equal("other", Assert.Single(back.Archive.Items).Name);
    }
}
