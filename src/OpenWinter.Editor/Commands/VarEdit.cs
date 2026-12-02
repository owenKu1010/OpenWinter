using System.Globalization;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// The local variables an object starts with (its VarTable): creatures, items, placeables,
/// doors, triggers, areas and the module. Entry types: 1 int, 2 float, 3 string, 4 object,
/// 5 location; the first three can be typed, the others are only shown and taken away.
/// The game reads the newest first, so a new variable goes to the top.
/// </summary>
public static class VarEdit
{
    public const string Table = "VarTable";
    public const int Int = 1, Float = 2, String = 3, Object = 4, Location = 5;

    public readonly record struct Variable(string Name, int Type, string Value);

    public static List<GffStruct> Of(GffStruct node) => node.GetList(Table);

    public static string TypeName(int type) => type switch { Int => "int", Float => "float", String => "string", Object => "object", Location => "location", _ => "?" };

    public static Variable Read(GffStruct entry, Func<byte[], string> decode)
    {
        string name = entry.Find("Name")?.Value is byte[] n ? decode(n) : "";
        int type = (int)entry.GetUInt("Type");
        var value = entry.Find("Value")?.Value;
        string shown = (type, value) switch
        {
            (Int, uint v) => unchecked((int)v).ToString(CultureInfo.InvariantCulture),
            (Float, uint v) => BitConverter.UInt32BitsToSingle(v).ToString("0.#####", CultureInfo.InvariantCulture),
            (String, byte[] raw) => decode(raw),
            (Object, uint v) => "0x" + v.ToString("X8", CultureInfo.InvariantCulture),
            (Location, GffStruct l) => string.Join(", ", new[] { "PositionX", "PositionY", "PositionZ" }.Select(f => BitConverter.UInt32BitsToSingle(l.GetUInt(f)).ToString("0.##", CultureInfo.InvariantCulture))),
            _ => "",
        };
        return new(name, type, shown);
    }

    public static int IndexOf(GffStruct node, string name, Func<byte[], string> decode) =>
        Of(node).FindIndex(e => e.Find("Name")?.Value is byte[] n && decode(n) == name);

    /// <summary>
    /// Sets a variable of type int, float or string; a variable of that name already there is
    /// put in place of, where it stood. Throws <see cref="FieldEditException"/> when the name is
    /// empty or the value is no number of that type.
    /// </summary>
    public static IEditCommand Set(GffStruct node, string name, int type, string value, Func<string, byte[]> encode, Func<byte[], string> decode, string label)
    {
        name = name.Trim();
        if (name.Length == 0) throw new FieldEditException("A variable needs a name.");
        var entry = new GffStruct { Id = 0 };
        entry.Set("Name", GffType.String, encode(name));
        entry.Set("Type", GffType.Dword, (uint)type);
        switch (type)
        {
            case Int:
                if (!int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int i)) throw new FieldEditException("{0} is no whole number.", value);
                entry.Set("Value", GffType.Int, unchecked((uint)i));
                break;
            case Float:
                if (!float.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) || !float.IsFinite(f)) throw new FieldEditException("{0} is no number.", value);
                entry.Set("Value", GffType.Float, BitConverter.SingleToUInt32Bits(f));
                break;
            case String:
                entry.Set("Value", GffType.String, encode(value));
                break;
            default: throw new FieldEditException("Only int, float and string variables can be typed.");
        }
        int at = IndexOf(node, name, decode);
        if (at < 0) return new InsertStructCommand(node, Table, 0, entry, label);
        return new CompositeCommand(label, [new RemoveStructCommand(node, Table, Of(node)[at], label), new InsertStructCommand(node, Table, at, entry, label)]);
    }

    public static IEditCommand? Remove(GffStruct node, int index, string label) =>
        index < 0 || index >= Of(node).Count ? null : new RemoveStructCommand(node, Table, Of(node)[index], label);
}
