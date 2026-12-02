using System.Text;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// Puts a struct into a list field of <paramref name="owner"/>, adding the list when the
/// struct has none. Undo takes the entry out again, and the list with it when this added it.
/// </summary>
public sealed class InsertStructCommand(GffStruct owner, string listField, int index, GffStruct item, string label) : IEditCommand
{
    bool _addedList;

    public string Label => label;

    public void Do()
    {
        if (owner.Find(listField)?.Value is not List<GffStruct> list)
        {
            if (owner.Find(listField) != null) throw new InvalidOperationException(listField + " is not a list");
            owner.Set(listField, GffType.List, list = new List<GffStruct>());
            _addedList = true;
        }
        list.Insert(Math.Clamp(index, 0, list.Count), item);
    }

    public void Undo()
    {
        if (owner.Find(listField)?.Value is not List<GffStruct> list) return;
        int at = list.FindIndex(e => ReferenceEquals(e, item));
        if (at >= 0) list.RemoveAt(at);
        if (_addedList && list.Count == 0) owner.Fields.RemoveAll(f => f.Label == listField);
        _addedList = false;
    }
}

/// <summary>Takes one entry out of a list field. Undo puts the same struct back where it was.</summary>
public sealed class RemoveStructCommand(GffStruct owner, string listField, GffStruct item, string label) : IEditCommand
{
    int _at = -1;

    public string Label => label;

    public void Do()
    {
        var list = owner.Find(listField)?.Value as List<GffStruct>;
        _at = list?.FindIndex(e => ReferenceEquals(e, item)) ?? -1;
        if (_at >= 0) list!.RemoveAt(_at);
    }

    public void Undo()
    {
        if (_at < 0 || owner.Find(listField)?.Value is not List<GffStruct> list) return;
        list.Insert(Math.Min(_at, list.Count), item);
        _at = -1;
    }
}

/// <summary>
/// Changes to the objects placed in an area, as commands for the edit history. Field names
/// and struct ids follow BioWare's published GIT and blueprint format documents.
/// </summary>
public static class ObjectEdit
{
    /// <summary>The struct id each kind's entries carry in an area's <c>.git</c>.</summary>
    public static uint StructId(AreaObjectKind kind) => kind switch
    {
        AreaObjectKind.Creature => 4,
        AreaObjectKind.Door => 8,
        AreaObjectKind.Encounter => 7,
        AreaObjectKind.Item => 0,
        AreaObjectKind.Placeable => 9,
        AreaObjectKind.Sound => 6,
        AreaObjectKind.Store => 11,
        AreaObjectKind.Trigger => 1,
        _ => 5,
    };

    public static string ListOf(AreaObjectKind kind) => AreaObjects.Lists.First(l => l.Kind == kind).List;

    static uint Bits(float f) => BitConverter.SingleToUInt32Bits(f);

    static float Float(GffStruct node, string label) =>
        node.Find(label) is { Type: GffType.Float, Value: uint bits } ? BitConverter.UInt32BitsToSingle(bits) : 0;

    /// <summary>
    /// Moves an object. The outline of a trigger or an encounter is stored relative to its
    /// position and goes with it; an encounter's spawn points are stored in area coordinates
    /// and are moved by as much.
    /// </summary>
    public static IEditCommand Move(AreaObject o, float x, float y, float z, string label = "Move object") => new CompositeCommand(label,
    [
        new SetFieldCommand(o.Node, o.XLabel, GffType.Float, Bits(x), label),
        new SetFieldCommand(o.Node, o.YLabel, GffType.Float, Bits(y), label),
        new SetFieldCommand(o.Node, o.ZLabel, GffType.Float, Bits(z), label),
        .. SpawnPointEdit.Shift(o, x - o.X, y - o.Y, z - o.Z, label),
    ]);

    /// <summary>
    /// The way an object faces, in radians counter-clockwise from east; null for a kind that
    /// faces no way. Doors and placeables store it as Bearing, other kinds as a direction.
    /// </summary>
    public static float? Facing(GffStruct node)
    {
        if (node.Find("Bearing") is { Type: GffType.Float }) return Float(node, "Bearing");
        if (node.Find("XOrientation") is { Type: GffType.Float } && node.Find("YOrientation") is { Type: GffType.Float })
            return MathF.Atan2(Float(node, "YOrientation"), Float(node, "XOrientation"));
        return null;
    }

    /// <summary>Turns an object to face <paramref name="radians"/>; null when its kind faces no way.</summary>
    public static IEditCommand? Face(GffStruct node, float radians, string label = "Turn object")
    {
        if (node.Find("Bearing") is { Type: GffType.Float })
            return new SetFieldCommand(node, "Bearing", GffType.Float, Bits(Wrap(radians)), label);
        if (node.Find("XOrientation") is { Type: GffType.Float } && node.Find("YOrientation") is { Type: GffType.Float })
            return new CompositeCommand(label,
            [
                new SetFieldCommand(node, "XOrientation", GffType.Float, Bits(MathF.Cos(radians)), label),
                new SetFieldCommand(node, "YOrientation", GffType.Float, Bits(MathF.Sin(radians)), label),
            ]);
        return null;
    }

    /// <summary>The same angle within a half turn either side of east.</summary>
    static float Wrap(float radians)
    {
        float r = radians % MathF.Tau;
        return r > MathF.PI ? r - MathF.Tau : r < -MathF.PI ? r + MathF.Tau : r;
    }

    /// <summary>Takes an object out of its area.</summary>
    public static IEditCommand Delete(GffDocument git, AreaObject o, string label = "Delete object") =>
        new RemoveStructCommand(git.Root, ListOf(o.Kind), o.Node, label);

    /// <summary>A copy of an object, placed right after it in its list and <paramref name="dx"/>, <paramref name="dy"/> metres away.</summary>
    public static (IEditCommand Command, GffStruct Copy) Duplicate(GffDocument git, AreaObject o, float dx, float dy, string label = "Duplicate object")
    {
        var copy = o.Node.Clone();
        copy.Set(o.XLabel, GffType.Float, Bits(o.X + dx));
        copy.Set(o.YLabel, GffType.Float, Bits(o.Y + dy));
        // An encounter's spawn points are in area coordinates: the copy's go with it.
        foreach (var shift in SpawnPointEdit.Shift(new AreaObject(o.Kind, o.Index + 1, copy), dx, dy, 0, label)) shift.Do();
        return (new InsertStructCommand(git.Root, ListOf(o.Kind), o.Index + 1, copy, label), copy);
    }

    /// <summary>A new waypoint at a position, added to the end of the area's waypoints.</summary>
    public static (IEditCommand Command, GffStruct Node) NewWaypoint(GffDocument git, float x, float y, float z, string tag, string label = "Add waypoint")
    {
        var name = new GffLocString();
        name.Texts.Add(new GffLocText { Id = 0, Raw = Encoding.ASCII.GetBytes("Waypoint") });
        var node = new GffStruct { Id = StructId(AreaObjectKind.Waypoint) };
        node.Set("Appearance", GffType.Byte, 1u);
        node.Set("Description", GffType.LocString, new GffLocString());
        node.Set("HasMapNote", GffType.Byte, 0u);
        node.Set("LinkedTo", GffType.String, Array.Empty<byte>());
        node.Set("LocalizedName", GffType.LocString, name);
        node.Set("MapNote", GffType.LocString, new GffLocString());
        node.Set("MapNoteEnabled", GffType.Byte, 0u);
        node.Set("Tag", GffType.String, Encoding.ASCII.GetBytes(tag));
        node.Set("TemplateResRef", GffType.ResRef, Encoding.ASCII.GetBytes("nw_waypoint001"));
        node.Set("XOrientation", GffType.Float, Bits(1));
        node.Set("YOrientation", GffType.Float, Bits(0));
        node.Set("XPosition", GffType.Float, Bits(x));
        node.Set("YPosition", GffType.Float, Bits(y));
        node.Set("ZPosition", GffType.Float, Bits(z));
        int end = git.Root.GetList(ListOf(AreaObjectKind.Waypoint)).Count;
        return (new InsertStructCommand(git.Root, ListOf(AreaObjectKind.Waypoint), end, node, label), node);
    }

    /// <summary>
    /// The kind of object a blueprint resource places, by its file extension; null for a
    /// resource that is no blueprint.
    /// </summary>
    public static AreaObjectKind? PlacedKind(string extension) => extension.ToLowerInvariant() switch
    {
        "utp" => AreaObjectKind.Placeable,
        "utd" => AreaObjectKind.Door,
        "uti" => AreaObjectKind.Item,
        "uts" => AreaObjectKind.Sound,
        "utw" => AreaObjectKind.Waypoint,
        "utc" => AreaObjectKind.Creature,
        "utm" => AreaObjectKind.Store,
        "utt" => AreaObjectKind.Trigger,
        "ute" => AreaObjectKind.Encounter,
        _ => null,
    };

    /// <summary>
    /// Places a blueprint in an area: the blueprint's fields without the two only a blueprint
    /// has, with the resource it came from and a position, at the end of its kind's list.
    /// A trigger or an encounter starts with a square outline of <see cref="NewOutlineSide"/>
    /// metres, its first corner on the position.
    /// </summary>
    public static (IEditCommand Command, GffStruct Node) Place(GffDocument git, AreaObjectKind kind, GffStruct blueprint, string resRef, float x, float y, float z, string label = "Place blueprint")
    {
        var node = blueprint.Clone();
        node.Id = StructId(kind);
        node.Fields.RemoveAll(f => f.Label is "Comment" or "PaletteID");
        node.Set("TemplateResRef", GffType.ResRef, Encoding.ASCII.GetBytes(resRef.ToLowerInvariant()));
        var at = new AreaObject(kind, 0, node);
        node.Set(at.XLabel, GffType.Float, Bits(x));
        node.Set(at.YLabel, GffType.Float, Bits(y));
        node.Set(at.ZLabel, GffType.Float, Bits(z));
        if (kind is AreaObjectKind.Door or AreaObjectKind.Placeable) node.Set("Bearing", GffType.Float, Bits(0));
        else if (kind is AreaObjectKind.Item or AreaObjectKind.Waypoint or AreaObjectKind.Creature or AreaObjectKind.Store)
        {
            node.Set("XOrientation", GffType.Float, Bits(1));
            node.Set("YOrientation", GffType.Float, Bits(0));
        }
        else if (kind == AreaObjectKind.Sound) node.Set("GeneratedType", GffType.Dword, 0u);
        else if (kind == AreaObjectKind.Trigger)
        {
            foreach (var axis in new[] { "XOrientation", "YOrientation", "ZOrientation" }) node.Set(axis, GffType.Float, Bits(0));
            node.Set("Geometry", GffType.List, OutlineEdit.Square(kind, NewOutlineSide));
        }
        else if (kind == AreaObjectKind.Encounter)
        {
            node.Set("Geometry", GffType.List, OutlineEdit.Square(kind, NewOutlineSide));
            if (node.Find("SpawnPointList") == null) node.Set("SpawnPointList", GffType.List, new List<GffStruct>());
        }
        int end = git.Root.GetList(ListOf(kind)).Count;
        return (new InsertStructCommand(git.Root, ListOf(kind), end, node, label), node);
    }

    /// <summary>The side of the square a newly placed trigger or encounter covers, in metres.</summary>
    public const float NewOutlineSide = 4f;

    /// <summary>A tag not yet used by any object of the area: the base with the first free number.</summary>
    public static string FreeTag(IEnumerable<AreaObject> objects, string tagBase)
    {
        var used = objects.Select(o => o.Tag).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (int n = 1; ; n++)
        {
            string tag = $"{tagBase}{n:000}";
            if (!used.Contains(tag)) return tag;
        }
    }
}
