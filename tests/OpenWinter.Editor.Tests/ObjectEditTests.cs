using System.Text;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public class ObjectEditTests
{
    static uint Bits(float f) => BitConverter.SingleToUInt32Bits(f);

    static GffStruct Waypoint(string tag, float x, float y)
    {
        var w = new GffStruct { Id = 5 };
        w.Set("Tag", GffType.String, Encoding.ASCII.GetBytes(tag));
        w.Set("XOrientation", GffType.Float, Bits(1));
        w.Set("YOrientation", GffType.Float, Bits(0));
        w.Set("XPosition", GffType.Float, Bits(x));
        w.Set("YPosition", GffType.Float, Bits(y));
        w.Set("ZPosition", GffType.Float, Bits(0));
        return w;
    }

    /// <summary>An area file as loaded from disk, so "unchanged" means equal to the stored bytes.</summary>
    static GffDocument Git(params GffStruct[] waypoints)
    {
        var doc = new GffDocument { FileType = "GIT " };
        doc.Root.Set("WaypointList", GffType.List, waypoints.ToList());
        var trigger = new GffStruct { Id = 1 };
        trigger.Set("XPosition", GffType.Float, Bits(10));
        trigger.Set("YPosition", GffType.Float, Bits(20));
        trigger.Set("ZPosition", GffType.Float, Bits(0));
        var corner = new GffStruct { Id = 3 };
        corner.Set("PointX", GffType.Float, Bits(2));
        corner.Set("PointY", GffType.Float, Bits(3));
        corner.Set("PointZ", GffType.Float, Bits(0));
        trigger.Set("Geometry", GffType.List, new List<GffStruct> { corner });
        doc.Root.Set("TriggerList", GffType.List, new List<GffStruct> { trigger });
        return GffDocument.Load(doc.Serialize());
    }

    static AreaObject Object(GffDocument git, AreaObjectKind kind, int index) => AreaObjects.Read(git).First(o => o.Kind == kind && o.Index == index);

    [Fact]
    public void A_copy_shares_nothing_with_what_it_was_copied_from()
    {
        var git = Git(Waypoint("a", 1, 2));
        var original = git.Root.GetList("TriggerList")[0];
        var copy = original.Clone();
        Assert.True(GffDocument.DeepEquals(original, copy));
        copy.GetList("Geometry")[0].Set("PointX", GffType.Float, Bits(9));
        ((byte[])git.Root.GetList("WaypointList")[0].Clone().Find("Tag")!.Value)[0] = (byte)'z';
        Assert.False(git.IsModified());
    }

    [Fact]
    public void Moving_carries_an_outline_along_and_undoes_to_the_file_as_it_was()
    {
        var git = Git();
        var trigger = Object(git, AreaObjectKind.Trigger, 0);
        var stack = new CommandStack();
        stack.Do(ObjectEdit.Move(trigger, 30, 40, 1));
        Assert.Equal((32f, 43f, 1f), trigger.Outline()[0]);
        Assert.True(git.IsModified());
        stack.Undo();
        Assert.False(git.IsModified());
        stack.Redo();
        Assert.Equal(30f, trigger.X);
    }

    [Fact]
    public void Deleting_and_undoing_puts_the_same_object_back_in_its_place()
    {
        var git = Git(Waypoint("a", 1, 1), Waypoint("b", 2, 2), Waypoint("c", 3, 3));
        var b = Object(git, AreaObjectKind.Waypoint, 1);
        var stack = new CommandStack();
        stack.Do(ObjectEdit.Delete(git, b));
        Assert.Equal(["a", "c"], AreaObjects.Read(git).Where(o => o.Kind == AreaObjectKind.Waypoint).Select(o => o.Tag));
        stack.Undo();
        Assert.Same(b.Node, git.Root.GetList("WaypointList")[1]);
        Assert.False(git.IsModified());
    }

    [Fact]
    public void A_duplicate_follows_its_original_and_stands_beside_it()
    {
        var git = Git(Waypoint("a", 1, 1), Waypoint("b", 2, 2));
        var stack = new CommandStack();
        var (command, copy) = ObjectEdit.Duplicate(git, Object(git, AreaObjectKind.Waypoint, 0), 1.5f, 0);
        stack.Do(command);
        var list = git.Root.GetList("WaypointList");
        Assert.Equal(3, list.Count);
        Assert.Same(copy, list[1]);
        Assert.Equal(2.5f, new AreaObject(AreaObjectKind.Waypoint, 1, copy).X);
        Assert.Equal(1f, Object(git, AreaObjectKind.Waypoint, 0).X);
        stack.Undo();
        Assert.False(git.IsModified());
    }

    [Fact]
    public void A_first_waypoint_adds_the_list_and_undo_takes_the_list_away_again()
    {
        var bare = new GffDocument { FileType = "GIT " };
        bare.Root.Set("Creature List", GffType.List, new List<GffStruct>());
        var git = GffDocument.Load(bare.Serialize());
        var stack = new CommandStack();
        var (command, node) = ObjectEdit.NewWaypoint(git, 5, 6, 7, "WP_001");
        stack.Do(command);
        var made = Assert.Single(AreaObjects.Read(git));
        Assert.Same(node, made.Node);
        Assert.Equal((5f, 6f, 7f, "WP_001"), (made.X, made.Y, made.Z, made.Tag));
        Assert.Equal(5u, node.Id);
        // What was written reads back the same.
        var again = GffDocument.Load(git.ToBytes());
        Assert.True(GffDocument.DeepEquals(git.Root, again.Root));
        stack.Undo();
        Assert.Null(git.Root.Find("WaypointList"));
        Assert.False(git.IsModified());
        stack.Redo();
        Assert.Single(git.Root.GetList("WaypointList"));
    }

    [Fact]
    public void Turning_writes_a_bearing_or_a_direction_by_what_the_object_has()
    {
        var waypoint = Waypoint("a", 0, 0);
        var stack = new CommandStack();
        stack.Do(ObjectEdit.Face(waypoint, MathF.PI / 2)!);
        Assert.Equal(MathF.PI / 2, ObjectEdit.Facing(waypoint)!.Value, 4);
        Assert.Equal(0f, BitConverter.UInt32BitsToSingle(waypoint.GetUInt("XOrientation")), 4);
        stack.Undo();
        Assert.Equal(0f, ObjectEdit.Facing(waypoint)!.Value, 4);

        var door = new GffStruct { Id = 8 };
        door.Set("Bearing", GffType.Float, Bits(3));
        stack.Do(ObjectEdit.Face(door, 3 + MathF.PI / 2)!);
        // Kept within a half turn of east.
        Assert.Equal(3 + MathF.PI / 2 - MathF.Tau, ObjectEdit.Facing(door)!.Value, 4);

        var sound = new GffStruct { Id = 6 };
        Assert.Null(ObjectEdit.Facing(sound));
        Assert.Null(ObjectEdit.Face(sound, 1));
    }

    [Fact]
    public void A_placed_blueprint_drops_what_only_a_blueprint_has_and_gains_a_position()
    {
        var blueprint = new GffStruct { Id = 0xFFFFFFFF };
        blueprint.Set("Tag", GffType.String, "Chest"u8.ToArray());
        blueprint.Set("Appearance", GffType.Dword, 2u);
        blueprint.Set("Comment", GffType.String, "for the cellar"u8.ToArray());
        blueprint.Set("PaletteID", GffType.Byte, 4u);
        blueprint.Set("TemplateResRef", GffType.ResRef, "old"u8.ToArray());
        var git = Git();
        var (command, node) = ObjectEdit.Place(git, AreaObjectKind.Placeable, blueprint, "My_Chest", 4, 5, 6);
        new CommandStack().Do(command);
        var placed = Object(git, AreaObjectKind.Placeable, 0);
        Assert.Same(node, placed.Node);
        Assert.Equal((4f, 5f, 6f, "Chest"), (placed.X, placed.Y, placed.Z, placed.Tag));
        Assert.Equal(9u, node.Id);
        Assert.Null(node.Find("Comment"));
        Assert.Null(node.Find("PaletteID"));
        Assert.Equal("my_chest", Encoding.ASCII.GetString(node.GetRaw("TemplateResRef")!));
        Assert.Equal(0f, ObjectEdit.Facing(node));
        // The blueprint itself is untouched.
        Assert.NotNull(blueprint.Find("Comment"));

        Assert.Equal(AreaObjectKind.Waypoint, ObjectEdit.PlacedKind("UTW"));
        Assert.Null(ObjectEdit.PlacedKind("utc"));
    }

    [Fact]
    public void List_entries_come_and_go_through_the_history()
    {
        var git = Git(Waypoint("a", 1, 1));
        var trigger = git.Root.GetList("TriggerList")[0];
        var corner = trigger.GetList("Geometry")[0];
        var stack = new CommandStack();
        stack.Do(new InsertStructCommand(trigger, "Geometry", 1, corner.Clone(), "Duplicate list entry"));
        stack.Do(new RemoveStructCommand(trigger, "Geometry", corner, "Remove list entry"));
        Assert.Single(trigger.GetList("Geometry"));
        Assert.NotSame(corner, trigger.GetList("Geometry")[0]);
        stack.Undo();
        stack.Undo();
        Assert.Same(corner, Assert.Single(trigger.GetList("Geometry")));
        Assert.False(git.IsModified());
    }

    [Fact]
    public void A_free_tag_takes_the_first_number_not_in_use()
    {
        var git = Git(Waypoint("WP_001", 1, 1), Waypoint("wp_002", 2, 2));
        Assert.Equal("WP_003", ObjectEdit.FreeTag(AreaObjects.Read(git), "WP_"));
    }
}
