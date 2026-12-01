using System.Globalization;
using System.Text;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// Why typed text cannot become a field's value. <see cref="Format"/> is English with
/// <c>{0}</c> places for <see cref="Args"/>; the client translates the format.
/// </summary>
public sealed class FieldEditException(string format, params object[] args) : Exception(string.Format(CultureInfo.InvariantCulture, format, args))
{
    public string Format { get; } = format;
    public object[] Args { get; } = args;
}

/// <summary>
/// Turns what the user typed into a field value of the field's own type. Text is written
/// whole in one encoding; a text the user did not change keeps its stored bytes.
/// </summary>
public static class FieldEdit
{
    /// <summary>True for fields edited as one line or one text: numbers, strings, resource names, localized strings.</summary>
    public static bool Editable(GffField field) => field.Value switch
    {
        uint or ulong or GffLocString => true,
        byte[] => field.Type != GffType.Void,
        _ => false,
    };

    /// <summary>True for fields whose text may run over several lines.</summary>
    public static bool IsText(GffField field) => field.Type is GffType.String or GffType.LocString;

    /// <summary>The language a localized string's edit box shows: its first text's, or 0 (English) when it has none.</summary>
    public static uint FirstLanguage(GffLocString loc) => loc.Texts.Count > 0 ? loc.Texts[0].Id : 0;

    /// <summary>The text of one language of a localized string, or null when it has none.</summary>
    public static byte[]? TextOf(GffLocString loc, uint language) => loc.Texts.FirstOrDefault(t => t.Id == language)?.Raw;

    /// <summary>
    /// The new value for a number, string or resource-name field, or null when the typed text
    /// is what the field already holds. Throws <see cref="FieldEditException"/> when the text
    /// does not fit the type, <see cref="EncoderFallbackException"/> when
    /// <paramref name="encoding"/> cannot hold it.
    /// </summary>
    public static object? Parse(GffField field, string typed, TextKind encoding, Func<byte[], string> decode)
    {
        switch (field.Type)
        {
            case GffType.Byte: return Changed(field, (uint)Whole(typed, 0, byte.MaxValue, "byte"));
            case GffType.Char: return Changed(field, (uint)(byte)Whole(typed, sbyte.MinValue, sbyte.MaxValue, "char"));
            case GffType.Word: return Changed(field, (uint)Whole(typed, 0, ushort.MaxValue, "word"));
            case GffType.Short: return Changed(field, (uint)(ushort)Whole(typed, short.MinValue, short.MaxValue, "short"));
            case GffType.Dword: return Changed(field, (uint)Whole(typed, 0, uint.MaxValue, "dword"));
            case GffType.Int: return Changed(field, unchecked((uint)(int)Whole(typed, int.MinValue, int.MaxValue, "int")));
            case GffType.Float:
                if (!float.TryParse(typed.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) || !float.IsFinite(f)) throw new FieldEditException("Not a number.");
                return Changed(field, BitConverter.SingleToUInt32Bits(f));
            case GffType.Dword64:
                if (!ulong.TryParse(typed.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out ulong u)) throw new FieldEditException("Not a whole number from {0} to {1}.", 0, ulong.MaxValue);
                return Changed(field, u);
            case GffType.Int64:
                if (!long.TryParse(typed.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long l)) throw new FieldEditException("Not a whole number from {0} to {1}.", long.MinValue, long.MaxValue);
                return Changed(field, unchecked((ulong)l));
            case GffType.Double:
                if (!double.TryParse(typed.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) || !double.IsFinite(d)) throw new FieldEditException("Not a number.");
                return Changed(field, BitConverter.DoubleToUInt64Bits(d));
            case GffType.ResRef:
            {
                string name = typed.Trim();
                if (name.Any(c => c > 0x7E || c <= 0x20)) throw new FieldEditException("Resource names use plain Latin letters, digits and underscores.");
                if (name.Length > 16) throw new FieldEditException("Resource names are at most 16 characters; this is {0}.", name.Length);
                var raw = Encoding.ASCII.GetBytes(name);
                return field.Value is byte[] was && was.AsSpan().SequenceEqual(raw) ? null : raw;
            }
            case GffType.String:
                return field.Value is byte[] stored && decode(stored) == typed ? null : TextCodec.Encode(typed, encoding);
            default:
                throw new FieldEditException("This kind of field is not edited as text.");
        }
    }

    /// <summary>
    /// A localized string with one language's text replaced (added when absent, removed when
    /// <paramref name="typed"/> is empty), or null when nothing would change. The other
    /// languages keep their stored bytes and their order.
    /// </summary>
    public static GffLocString? WithText(GffLocString loc, uint language, string typed, TextKind encoding, Func<byte[], string> decode)
    {
        var was = TextOf(loc, language);
        if (was == null ? typed.Length == 0 : decode(was) == typed) return null;
        var copy = new GffLocString { StrRef = loc.StrRef };
        bool placed = false;
        foreach (var t in loc.Texts)
        {
            if (t.Id != language) { copy.Texts.Add(t); continue; }
            placed = true;
            if (typed.Length > 0) copy.Texts.Add(new GffLocText { Id = language, Raw = TextCodec.Encode(typed, encoding) });
        }
        if (!placed) copy.Texts.Add(new GffLocText { Id = language, Raw = TextCodec.Encode(typed, encoding) });
        return copy;
    }

    /// <summary>
    /// A localized string pointing at another talk-table entry (empty or -1: none), or null
    /// when nothing would change.
    /// </summary>
    public static GffLocString? WithStrRef(GffLocString loc, string typed)
    {
        typed = typed.Trim();
        uint strRef;
        if (typed.Length == 0 || typed == "-1") strRef = 0xFFFFFFFF;
        else if (!uint.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out strRef)) throw new FieldEditException("Not a talk-table entry number.");
        if (strRef == loc.StrRef) return null;
        var copy = new GffLocString { StrRef = strRef };
        copy.Texts.AddRange(loc.Texts);
        return copy;
    }

    static long Whole(string typed, long min, long max, string type)
    {
        if (!long.TryParse(typed.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long v) || v < min || v > max)
            throw new FieldEditException("Not a whole number from {0} to {1}.", min, max);
        return v;
    }

    static object? Changed(GffField field, uint value) => field.Value is uint was && was == value ? null : value;

    static object? Changed(GffField field, ulong value) => field.Value is ulong was && was == value ? null : value;
}
