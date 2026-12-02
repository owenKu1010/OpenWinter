using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// Changes to the places an encounter's creatures appear at: the <c>SpawnPointList</c> of its
/// struct in the area's <c>.git</c>. Unlike the outline, each point is stored in area
/// coordinates, with the way the creatures face (BioWare's published GIT format document).
/// </summary>
public static class SpawnPointEdit
{
    public const string ListField = "SpawnPointList";

    public static bool Has(AreaObjectKind kind) => kind == AreaObjectKind.Encounter;

    static uint Bits(float f) => BitConverter.SingleToUInt32Bits(f);
    static float Float(GffStruct node, string label) => node.Find(label) is { Type: GffType.Float, Value: uint bits } ? BitConverter.UInt32BitsToSingle(bits) : 0;

    /// <summary>The encounter's spawn points in area coordinates; none for any other object.</summary>
    public static IReadOnlyList<(float X, float Y, float Z, float Facing)> Points(AreaObject o) =>
        Has(o.Kind) ? o.Node.GetList(ListField).Select(p => (Float(p, "X"), Float(p, "Y"), Float(p, "Z"), Float(p, "Orientation"))).ToList() : [];

    /// <summary>Moves one spawn point; null when there is no such point.</summary>
    public static IEditCommand? Move(AreaObject o, int index, float x, float y, float z, string label = "Move spawn point")
    {
        var points = o.Node.GetList(ListField);
        if (!Has(o.Kind) || index < 0 || index >= points.Count) return null;
        return new CompositeCommand(label,
        [
            new SetFieldCommand(points[index], "X", GffType.Float, Bits(x), label),
            new SetFieldCommand(points[index], "Y", GffType.Float, Bits(y), label),
            new SetFieldCommand(points[index], "Z", GffType.Float, Bits(z), label),
        ]);
    }

    /// <summary>Adds a spawn point at the end of the list, facing as the last one does.</summary>
    public static IEditCommand? Add(AreaObject o, float x, float y, float z, string label = "Add spawn point")
    {
        if (!Has(o.Kind)) return null;
        var had = o.Node.GetList(ListField);
        var point = new GffStruct { Id = had.Count > 0 ? had[0].Id : 0 };
        point.Set("X", GffType.Float, Bits(x));
        point.Set("Y", GffType.Float, Bits(y));
        point.Set("Z", GffType.Float, Bits(z));
        point.Set("Orientation", GffType.Float, Bits(had.Count > 0 ? Float(had[^1], "Orientation") : 0));
        return new InsertStructCommand(o.Node, ListField, had.Count, point, label);
    }

    /// <summary>Takes a spawn point out; null when there is no such point. An encounter may have none: its creatures then appear inside the outline.</summary>
    public static IEditCommand? Remove(AreaObject o, int index, string label = "Remove spawn point")
    {
        var points = o.Node.GetList(ListField);
        if (!Has(o.Kind) || index < 0 || index >= points.Count) return null;
        return new RemoveStructCommand(o.Node, ListField, points[index], label);
    }

    /// <summary>The field changes that carry every spawn point along when the encounter itself moves by this much.</summary>
    public static IEnumerable<IEditCommand> Shift(AreaObject o, float dx, float dy, float dz, string label)
    {
        if (!Has(o.Kind)) yield break;
        foreach (var p in o.Node.GetList(ListField))
        {
            yield return new SetFieldCommand(p, "X", GffType.Float, Bits(Float(p, "X") + dx), label);
            yield return new SetFieldCommand(p, "Y", GffType.Float, Bits(Float(p, "Y") + dy), label);
            yield return new SetFieldCommand(p, "Z", GffType.Float, Bits(Float(p, "Z") + dz), label);
        }
    }
}
