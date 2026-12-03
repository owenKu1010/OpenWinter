using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Browse;

public enum AreaObjectKind { Creature, Door, Encounter, Item, Placeable, Sound, Store, Trigger, Waypoint }

/// <summary>
/// One object placed in an area: a struct in one of the lists of the area's <c>.git</c>.
/// Position and names are read from the struct each time, so they follow edits and undo.
/// </summary>
public sealed class AreaObject(AreaObjectKind kind, int index, GffStruct node)
{
    public AreaObjectKind Kind { get; } = kind;
    /// <summary>Position in its list.</summary>
    public int Index { get; } = index;
    public GffStruct Node { get; } = node;

    // Doors and placeables name their position X, Y, Z; every other kind XPosition, YPosition, ZPosition.
    bool Short => Kind is AreaObjectKind.Door or AreaObjectKind.Placeable;
    public string XLabel => Short ? "X" : "XPosition";
    public string YLabel => Short ? "Y" : "YPosition";
    public string ZLabel => Short ? "Z" : "ZPosition";

    public float X => Float(Node, XLabel);
    public float Y => Float(Node, YLabel);
    public float Z => Float(Node, ZLabel);

    public string Tag => Node.GetRaw("Tag") is { } raw ? System.Text.Encoding.Latin1.GetString(raw) : "";

    /// <summary>The object's own name field, when it has one.</summary>
    public GffLocString? Name
    {
        get
        {
            foreach (var label in new[] { "LocalizedName", "LocName", "FirstName" })
                if (Node.Find(label)?.Value is GffLocString loc) return loc;
            return null;
        }
    }

    /// <summary>
    /// The outline of a trigger or an encounter, in area coordinates; empty for other kinds.
    /// The file stores each point relative to the object's position.
    /// </summary>
    public List<(float X, float Y, float Z)> Outline()
    {
        var points = new List<(float, float, float)>();
        string? x = Kind == AreaObjectKind.Trigger ? "PointX" : Kind == AreaObjectKind.Encounter ? "X" : null;
        if (x == null) return points;
        string y = Kind == AreaObjectKind.Trigger ? "PointY" : "Y", z = Kind == AreaObjectKind.Trigger ? "PointZ" : "Z";
        foreach (var p in Node.GetList("Geometry")) points.Add((X + Float(p, x), Y + Float(p, y), Z + Float(p, z)));
        return points;
    }

    static float Float(GffStruct node, string label)
    {
        var f = node.Find(label);
        return f is { Type: GffType.Float, Value: uint bits } ? BitConverter.UInt32BitsToSingle(bits) : 0;
    }
}

/// <summary>The objects placed in an area, read from its <c>.git</c>.</summary>
public static class AreaObjects
{
    /// <summary>The list each kind is kept in.</summary>
    public static readonly (AreaObjectKind Kind, string List)[] Lists =
    [
        (AreaObjectKind.Creature, "Creature List"),
        (AreaObjectKind.Door, "Door List"),
        (AreaObjectKind.Encounter, "Encounter List"),
        (AreaObjectKind.Item, "List"),
        (AreaObjectKind.Placeable, "Placeable List"),
        (AreaObjectKind.Sound, "SoundList"),
        (AreaObjectKind.Store, "StoreList"),
        (AreaObjectKind.Trigger, "TriggerList"),
        (AreaObjectKind.Waypoint, "WaypointList"),
    ];

    public static List<AreaObject> Read(GffDocument git)
    {
        var objects = new List<AreaObject>();
        foreach (var (kind, list) in Lists)
        {
            var entries = git.Root.GetList(list);
            for (int i = 0; i < entries.Count; i++) objects.Add(new AreaObject(kind, i, entries[i]));
        }
        return objects;
    }
}
