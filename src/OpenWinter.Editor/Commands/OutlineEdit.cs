using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// Changes to the outline of a trigger or an encounter: the <c>Geometry</c> list of its
/// struct in the area's <c>.git</c>. Each point is stored relative to the object's position;
/// everything here takes and gives area coordinates.
/// </summary>
public static class OutlineEdit
{
    /// <summary>An outline needs this many points to enclose anything.</summary>
    public const int FewestPoints = 3;

    public static bool Has(AreaObjectKind kind) => kind is AreaObjectKind.Trigger or AreaObjectKind.Encounter;

    /// <summary>The names of a point's three fields and the struct id points of this kind carry.</summary>
    static (string X, string Y, string Z, uint Id) Shape(AreaObjectKind kind) =>
        kind == AreaObjectKind.Trigger ? ("PointX", "PointY", "PointZ", 3u) : ("X", "Y", "Z", 1u);

    static uint Bits(float f) => BitConverter.SingleToUInt32Bits(f);

    /// <summary>A point struct for this object, from area coordinates, relative to the given position.</summary>
    static GffStruct Point(AreaObject o, (float X, float Y, float Z) origin, float x, float y, float z)
    {
        var (lx, ly, lz, id) = Shape(o.Kind);
        var point = new GffStruct { Id = o.Node.GetList("Geometry") is { Count: > 0 } had ? had[0].Id : id };
        point.Set(lx, GffType.Float, Bits(x - origin.X));
        point.Set(ly, GffType.Float, Bits(y - origin.Y));
        point.Set(lz, GffType.Float, Bits(z - origin.Z));
        return point;
    }

    /// <summary>
    /// A square outline of the given side with its first corner on the object's position, as
    /// point structs: what a trigger or an encounter placed from a blueprint starts with.
    /// </summary>
    public static List<GffStruct> Square(AreaObjectKind kind, float side)
    {
        var (lx, ly, lz, id) = Shape(kind);
        var points = new List<GffStruct>();
        foreach (var (x, y) in new[] { (0f, 0f), (side, 0f), (side, side), (0f, side) })
        {
            var point = new GffStruct { Id = id };
            point.Set(lx, GffType.Float, Bits(x));
            point.Set(ly, GffType.Float, Bits(y));
            point.Set(lz, GffType.Float, Bits(0));
            points.Add(point);
        }
        return points;
    }

    /// <summary>Moves one point of the outline; null when there is no such point.</summary>
    public static IEditCommand? MovePoint(AreaObject o, int index, float x, float y, float z, string label = "Move outline point")
    {
        var points = o.Node.GetList("Geometry");
        if (!Has(o.Kind) || index < 0 || index >= points.Count) return null;
        var (lx, ly, lz, _) = Shape(o.Kind);
        return new CompositeCommand(label,
        [
            new SetFieldCommand(points[index], lx, GffType.Float, Bits(x - o.X), label),
            new SetFieldCommand(points[index], ly, GffType.Float, Bits(y - o.Y), label),
            new SetFieldCommand(points[index], lz, GffType.Float, Bits(z - o.Z), label),
        ]);
    }

    /// <summary>Adds a point before the one now at <paramref name="index"/> (at the end when past it).</summary>
    public static IEditCommand? InsertPoint(AreaObject o, int index, float x, float y, float z, string label = "Add outline point") =>
        Has(o.Kind) ? new InsertStructCommand(o.Node, "Geometry", index, Point(o, (o.X, o.Y, o.Z), x, y, z), label) : null;

    /// <summary>Takes a point out; null when there is no such point or the outline would no longer enclose anything.</summary>
    public static IEditCommand? RemovePoint(AreaObject o, int index, string label = "Remove outline point")
    {
        var points = o.Node.GetList("Geometry");
        if (!Has(o.Kind) || index < 0 || index >= points.Count || points.Count <= FewestPoints) return null;
        return new RemoveStructCommand(o.Node, "Geometry", points[index], label);
    }

    /// <summary>
    /// Gives the object a whole new outline. Its position moves to the first point, as the
    /// game's own files have it. Null with fewer points than enclose anything.
    /// </summary>
    public static IEditCommand? Replace(AreaObject o, IReadOnlyList<(float X, float Y, float Z)> points, string label = "Draw outline")
    {
        if (!Has(o.Kind) || points.Count < FewestPoints) return null;
        var parts = new List<IEditCommand>();
        // Last first, so each goes back to its own place on undo.
        foreach (var old in Enumerable.Reverse(o.Node.GetList("Geometry"))) parts.Add(new RemoveStructCommand(o.Node, "Geometry", old, label));
        var origin = points[0];
        parts.Add(new SetFieldCommand(o.Node, o.XLabel, GffType.Float, Bits(origin.X), label));
        parts.Add(new SetFieldCommand(o.Node, o.YLabel, GffType.Float, Bits(origin.Y), label));
        parts.Add(new SetFieldCommand(o.Node, o.ZLabel, GffType.Float, Bits(origin.Z), label));
        for (int i = 0; i < points.Count; i++)
            parts.Add(new InsertStructCommand(o.Node, "Geometry", i, Point(o, origin, points[i].X, points[i].Y, points[i].Z), label));
        return new CompositeCommand(label, parts);
    }
}
