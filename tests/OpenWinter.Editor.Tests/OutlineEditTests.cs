using System.Text;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public class OutlineEditTests
{
    static uint Bits(float f) => BitConverter.SingleToUInt32Bits(f);

    static GffStruct Corner(float x, float y)
    {
        var corner = new GffStruct { Id = 3 };
        corner.Set("PointX", GffType.Float, Bits(x));
        corner.Set("PointY", GffType.Float, Bits(y));
        corner.Set("PointZ", GffType.Float, Bits(0));
        return corner;
    }

    /// <summary>An area with one trigger at 10, 20: a triangle (0,0) (4,0) (0,4) from there.</summary>
    static (GffDocument Git, AreaObject Trigger) Area()
    {
        var doc = new GffDocument { FileType = "GIT " };
        var trigger = new GffStruct { Id = 1 };
        trigger.Set("XPosition", GffType.Float, Bits(10));
        trigger.Set("YPosition", GffType.Float, Bits(20));
        trigger.Set("ZPosition", GffType.Float, Bits(0));
        trigger.Set("Geometry", GffType.List, new List<GffStruct> { Corner(0, 0), Corner(4, 0), Corner(0, 4) });
        doc.Root.Set("TriggerList", GffType.List, new List<GffStruct> { trigger });
        var git = GffDocument.Load(doc.Serialize());
        return (git, AreaObjects.Read(git).Single());
    }

    [Fact]
    public void A_point_moves_in_area_coordinates_and_undo_puts_it_back()
    {
        var (git, trigger) = Area();
        var stack = new CommandStack();
        stack.Do(OutlineEdit.MovePoint(trigger, 1, 16, 21, 0)!);
        Assert.Equal((16f, 21f, 0f), trigger.Outline()[1]);
        Assert.Equal((10f, 20f, 0f), trigger.Outline()[0]);
        stack.Undo();
        Assert.False(git.IsModified());
        Assert.Null(OutlineEdit.MovePoint(trigger, 3, 0, 0, 0));
    }

    [Fact]
    public void Points_are_added_and_removed_but_never_below_three()
    {
        var (git, trigger) = Area();
        var stack = new CommandStack();
        Assert.Null(OutlineEdit.RemovePoint(trigger, 0));
        stack.Do(OutlineEdit.InsertPoint(trigger, 2, 14, 24, 0)!);
        Assert.Equal(4, trigger.Outline().Count);
        Assert.Equal((14f, 24f, 0f), trigger.Outline()[2]);
        Assert.Equal(3u, trigger.Node.GetList("Geometry")[2].Id);
        stack.Do(OutlineEdit.RemovePoint(trigger, 0)!);
        Assert.Equal((14f, 20f, 0f), trigger.Outline()[0]);
        stack.Undo();
        stack.Undo();
        Assert.False(git.IsModified());
    }

    [Fact]
    public void A_new_outline_moves_the_position_to_its_first_point()
    {
        var (git, trigger) = Area();
        var stack = new CommandStack();
        Assert.Null(OutlineEdit.Replace(trigger, [(1, 1, 0), (2, 2, 0)]));
        stack.Do(OutlineEdit.Replace(trigger, [(30, 40, 1), (35, 40, 1), (35, 45, 1), (30, 45, 1)])!);
        Assert.Equal((30f, 40f, 1f), (trigger.X, trigger.Y, trigger.Z));
        Assert.Equal([(30f, 40f, 1f), (35f, 40f, 1f), (35f, 45f, 1f), (30f, 45f, 1f)], trigger.Outline());
        var first = trigger.Node.GetList("Geometry")[0];
        Assert.Equal(0u, first.GetUInt("PointX", 99));
        stack.Undo();
        Assert.False(git.IsModified());
        stack.Redo();
        Assert.Equal(4, trigger.Outline().Count);
        // What was written reads back the same.
        var again = AreaObjects.Read(GffDocument.Load(git.Serialize())).Single();
        Assert.Equal(trigger.Outline(), again.Outline());
    }

    [Fact]
    public void A_trigger_and_an_encounter_placed_from_a_blueprint_start_with_a_square()
    {
        var (git, _) = Area();
        var blueprint = new GffStruct { Id = 0xFFFFFFFF };
        blueprint.Set("Tag", GffType.String, Encoding.ASCII.GetBytes("Trap"));
        blueprint.Set("Comment", GffType.String, Encoding.ASCII.GetBytes("note"));
        blueprint.Set("PaletteID", GffType.Byte, 3u);

        var (place, node) = ObjectEdit.Place(git, AreaObjectKind.Trigger, blueprint, "MyTrap", 5, 6, 0);
        place.Do();
        var placed = AreaObjects.Read(git).Last(o => o.Kind == AreaObjectKind.Trigger);
        Assert.Same(node, placed.Node);
        Assert.Equal(1u, node.Id);
        Assert.Null(node.Find("Comment"));
        Assert.Equal("mytrap", Encoding.ASCII.GetString(node.GetRaw("TemplateResRef")!));
        Assert.Equal([(5f, 6f, 0f), (9f, 6f, 0f), (9f, 10f, 0f), (5f, 10f, 0f)], placed.Outline());

        var (placeEncounter, encounter) = ObjectEdit.Place(git, AreaObjectKind.Encounter, blueprint, "pack", 1, 2, 0);
        placeEncounter.Do();
        var met = AreaObjects.Read(git).Single(o => o.Kind == AreaObjectKind.Encounter);
        Assert.Equal(7u, encounter.Id);
        Assert.Equal(4, met.Outline().Count);
        Assert.Equal(1u, encounter.GetList("Geometry")[0].Id);
        Assert.NotNull(encounter.Find("SpawnPointList"));

        placeEncounter.Undo();
        place.Undo();
        Assert.False(git.IsModified());
    }

    [Fact]
    public void A_creature_and_a_store_are_placed_facing_east()
    {
        var (git, _) = Area();
        var blueprint = new GffStruct { Id = 0xFFFFFFFF };
        blueprint.Set("Tag", GffType.String, Encoding.ASCII.GetBytes("Guard"));
        Assert.Equal(AreaObjectKind.Creature, ObjectEdit.PlacedKind("UTC"));
        Assert.Equal(AreaObjectKind.Store, ObjectEdit.PlacedKind("utm"));
        Assert.Null(ObjectEdit.PlacedKind("nss"));

        var (place, node) = ObjectEdit.Place(git, AreaObjectKind.Creature, blueprint, "guard", 3, 4, 0.5f);
        place.Do();
        var creature = AreaObjects.Read(git).Single(o => o.Kind == AreaObjectKind.Creature);
        Assert.Equal((3f, 4f, 0.5f), (creature.X, creature.Y, creature.Z));
        Assert.Equal(0f, ObjectEdit.Facing(node));
        Assert.Equal(4u, node.Id);
    }

    [Fact]
    public void A_palette_reads_its_names_and_drops_empty_categories()
    {
        var doc = new GffDocument { FileType = "ITP " };
        GffStruct Node(string? name, uint? strref, string? resref, params GffStruct[] under)
        {
            var node = new GffStruct();
            if (name != null) node.Set("NAME", GffType.String, Encoding.UTF8.GetBytes(name));
            if (strref is { } id) node.Set("STRREF", GffType.Dword, id);
            if (resref != null) node.Set("RESREF", GffType.ResRef, Encoding.ASCII.GetBytes(resref));
            if (resref == null) node.Set("LIST", GffType.List, under.ToList());
            return node;
        }
        doc.Root.Set("MAIN", GffType.List, new List<GffStruct>
        {
            Node(null, 100, null, Node("守卫", null, "NW_Guard"), Node(null, 7, "nw_dog"), Node(null, null, "plain")),
            Node("Empty", null, null),
            Node("Outer", null, null, Node("Inner", null, null)),
        });
        var itp = GffDocument.Load(doc.Serialize());
        var rows = BlueprintPalette.Read(itp, id => id == 100 ? "Animals" : id == 7 ? "Dog" : null, Encoding.UTF8.GetString);

        var animals = Assert.Single(rows);
        Assert.Equal("Animals", animals.Name);
        Assert.Equal(3, animals.Count());
        Assert.Equal(["守卫", "Dog", "plain"], animals.Children.Select(c => c.Name));
        Assert.Equal(["nw_guard", "nw_dog", "plain"], BlueprintPalette.Blueprints(rows).Select(b => b.ResRef));
        Assert.Equal(2027, BlueprintPalette.Of(AreaObjectKind.Creature).Type);
    }
}
