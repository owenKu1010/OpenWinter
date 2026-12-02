using System.Globalization;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Browse;

/// <summary>Field types and values as text, for the property view.</summary>
public static class GffDescribe
{
    static readonly string[] TypeNames =
    [
        "byte", "char", "word", "short", "dword", "int", "dword64", "int64",
        "float", "double", "string", "resref", "locstring", "void", "struct", "list",
    ];

    public static string TypeName(uint type) => type < TypeNames.Length ? TypeNames[type] : "type " + type;

    /// <summary>
    /// The value on one line. Text is decoded by <paramref name="text"/>; structs and lists
    /// give their size, their content being shown as child rows.
    /// </summary>
    public static string Value(GffField field, Func<byte[], string> text) => field.Value switch
    {
        uint v => field.Type switch
        {
            GffType.Char => ((sbyte)v).ToString(CultureInfo.InvariantCulture),
            GffType.Short => ((short)v).ToString(CultureInfo.InvariantCulture),
            GffType.Int => ((int)v).ToString(CultureInfo.InvariantCulture),
            GffType.Float => BitConverter.UInt32BitsToSingle(v).ToString("R", CultureInfo.InvariantCulture),
            _ => v.ToString(CultureInfo.InvariantCulture),
        },
        ulong v => field.Type switch
        {
            GffType.Int64 => ((long)v).ToString(CultureInfo.InvariantCulture),
            GffType.Double => BitConverter.UInt64BitsToDouble(v).ToString("R", CultureInfo.InvariantCulture),
            _ => v.ToString(CultureInfo.InvariantCulture),
        },
        byte[] raw when field.Type == GffType.Void => $"{raw.Length} bytes",
        byte[] raw when field.Type == GffType.ResRef => System.Text.Encoding.Latin1.GetString(raw),
        byte[] raw => text(raw),
        GffLocString loc => Loc(loc, text),
        GffStruct s => $"{{{s.Fields.Count}}}",
        List<GffStruct> list => $"[{list.Count}]",
        _ => "",
    };

    static string Loc(GffLocString loc, Func<byte[], string> text)
    {
        string own = loc.Texts.Count > 0 ? text(loc.Texts[0].Raw) : "";
        if (loc.StrRef == 0xFFFFFFFF) return own;
        return own.Length > 0 ? $"{own}  (#{loc.StrRef})" : $"#{loc.StrRef}";
    }
}
