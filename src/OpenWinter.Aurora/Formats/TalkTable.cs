using System.Buffers.Binary;
using System.Collections.Concurrent;

namespace OpenWinter.Aurora.Formats;

/// <summary>
/// One entry of a talk table. <see cref="Flags"/> left at <see cref="Auto"/> is worked out when written: text
/// present, sound present, sound length present. Entries read from a file keep the flags the file had, which in
/// published tables (PRC, CEP merges) are often clear on entries with text.
/// </summary>
public sealed record TlkEntry(string Text, string Sound = "", float SoundLength = 0f,
                              uint Flags = TlkEntry.Auto, uint VolumeVariance = 0, uint PitchVariance = 0)
{
    public const uint Auto = uint.MaxValue;
    public const uint TextPresent = 1, SoundPresent = 2, SoundLengthPresent = 4;
}

/// <summary>
/// TLK V3.0 talk tables. StrRefs with bit 24 set index the module's custom
/// table; the rest index the base game table.
/// </summary>
public sealed class TalkTable
{
    public const uint CustomFlag = 0x01000000;

    readonly byte[]? _base;
    readonly byte[]? _custom;
    ConcurrentDictionary<uint, string>? _overrides;

    public TalkTable(byte[]? baseTable, byte[]? customTable)
    {
        _base = Valid(baseTable) ? baseTable : null;
        _custom = Valid(customTable) ? customTable : null;
    }

    static bool Valid(byte[]? b) => b != null && b.Length >= 20 && b[0] == (byte)'T' && b[1] == (byte)'L' && b[2] == (byte)'K';

    public string Get(uint strref)
    {
        if (strref == 0xFFFFFFFF) return "";
        if (_overrides != null && _overrides.TryGetValue(strref, out var text)) return text;
        if ((strref & CustomFlag) != 0) return Lookup(_custom, strref & 0x00FFFFFF);
        return Lookup(_base, strref);
    }

    /// <summary>SetTlkOverride: <paramref name="strref"/> reads <paramref name="text"/> instead; "" removes the override.</summary>
    public void SetOverride(uint strref, string text)
    {
        if (text.Length > 0) (_overrides ??= new())[strref] = text;
        else _overrides?.TryRemove(strref, out _);
    }

    /// <summary>The strings overridden with <see cref="SetOverride"/>.</summary>
    public IEnumerable<KeyValuePair<uint, string>> Overrides => _overrides ?? [];

    /// <summary>Sound resref attached to an entry, if any.</summary>
    public string Sound(uint strref)
    {
        var table = (strref & CustomFlag) != 0 ? _custom : _base;
        uint index = strref & 0x00FFFFFF;
        if (table == null || !HasEntry(table, index)) return "";
        int e = 20 + (int)index * 40;
        return Bin.FixedString(table, e + 4, 16);
    }

    /// <summary>
    /// Every entry of a table, in order (the index is the StrRef, without <see cref="CustomFlag"/>), and its language id.
    /// Text is read the way <see cref="Get"/> reads it. Throws <see cref="InvalidDataException"/> for anything but a TLK.
    /// </summary>
    public static List<TlkEntry> ReadEntries(byte[] table, out int language)
    {
        if (!Valid(table)) throw new InvalidDataException("Not a TLK talk table.");
        language = (int)BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan(8));
        var entries = new List<TlkEntry>();
        for (uint i = 0; HasEntry(table, i); i++)
        {
            int e = 20 + (int)i * 40;
            entries.Add(new TlkEntry(Lookup(table, i), Bin.FixedString(table, e + 4, 16),
                BinaryPrimitives.ReadSingleLittleEndian(table.AsSpan(e + 36)),
                BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan(e)),
                BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan(e + 20)),
                BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan(e + 24))));
        }
        return entries;
    }

    /// <summary>
    /// A talk table holding <paramref name="entries"/>, entry i being StrRef i. Text is written with
    /// <see cref="Text.Encode"/> in <paramref name="mode"/>; a sound name longer than 16 bytes is cut. Strings are laid
    /// out in entry order, so a table read with <see cref="ReadEntries"/> and written back has the same entries but
    /// not necessarily the same bytes.
    /// </summary>
    public static byte[] Write(IReadOnlyList<TlkEntry> entries, int language = 0, TextMode mode = TextMode.Auto)
    {
        var texts = new byte[entries.Count][];
        long size = 0;
        for (int i = 0; i < entries.Count; i++) size += (texts[i] = Text.Encode(entries[i].Text, mode)).Length;
        int strings = 20 + entries.Count * 40;
        var t = new byte[strings + size];
        "TLK V3.0"u8.CopyTo(t);
        BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(8), (uint)language);
        BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(12), (uint)entries.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(16), (uint)strings);
        int at = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            int e = 20 + i * 40;
            uint flags = entry.Flags != TlkEntry.Auto ? entry.Flags
                : (entry.Text.Length > 0 ? TlkEntry.TextPresent : 0) | (entry.Sound.Length > 0 ? TlkEntry.SoundPresent : 0)
                  | (entry.SoundLength != 0 ? TlkEntry.SoundLengthPresent : 0);
            BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(e), flags);
            var sound = Bin.Text.GetBytes(entry.Sound);
            sound.AsSpan(0, Math.Min(16, sound.Length)).CopyTo(t.AsSpan(e + 4));
            BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(e + 20), entry.VolumeVariance);
            BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(e + 24), entry.PitchVariance);
            BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(e + 28), texts[i].Length == 0 && sound.Length == 0 ? 0 : (uint)at);   // an entry with nothing in it points at 0, as the stock tables have it
            BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(e + 32), (uint)texts[i].Length);
            BinaryPrimitives.WriteSingleLittleEndian(t.AsSpan(e + 36), entry.SoundLength);
            texts[i].CopyTo(t, strings + at);
            at += texts[i].Length;
        }
        return t;
    }

    static uint Count(byte[] t) => BinaryPrimitives.ReadUInt32LittleEndian(t.AsSpan(12));

    /// <summary>The entry is within the declared count and its 40 bytes lie inside the table.</summary>
    static bool HasEntry(byte[] t, uint index) => index < Count(t) && 20 + index * 40L + 40 <= t.Length;

    // The flags are not looked at: published talk tables (PRC, CEP merges) leave "text present" clear on entries with text.
    static string Lookup(byte[]? t, uint index)
    {
        if (t == null || !HasEntry(t, index)) return "";
        int e = 20 + (int)index * 40;
        long strings = BinaryPrimitives.ReadUInt32LittleEndian(t.AsSpan(16));
        long offset = BinaryPrimitives.ReadUInt32LittleEndian(t.AsSpan(e + 28));
        long size = BinaryPrimitives.ReadUInt32LittleEndian(t.AsSpan(e + 32));
        if (strings + offset + size > t.Length) return "";
        return Bin.Text.GetString(t, (int)(strings + offset), (int)size);
    }
}
