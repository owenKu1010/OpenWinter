using System.Buffers.Binary;
using System.Text;

namespace OpenWinter.Editor.Storage;

/// <summary>
/// A talk table (.tlk, version 3.0) to read and write, as its public description gives it: a
/// header, one 40-byte entry for each string, then the texts. A module's own talk table is
/// read after the game's: its entry n is the string reference 0x01000000 + n.
/// </summary>
public sealed class TlkFile
{
    public const uint CustomBase = 0x01000000;
    const int HeaderSize = 20, EntrySize = 40;
    const uint TextPresent = 1, SoundPresent = 2, LengthPresent = 4;

    public sealed class Entry
    {
        public string Text = "";
        public string Sound = "";
        public float SoundLength;
    }

    public uint Language;
    public List<Entry> Entries { get; } = [];

    public static TlkFile Read(byte[] data, Func<byte[], string> decode)
    {
        if (data.Length < HeaderSize || Encoding.ASCII.GetString(data, 0, 8) != "TLK V3.0") throw new InvalidDataException("not a talk table of version 3.0");
        var tlk = new TlkFile { Language = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(8)) };
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(12));
        uint texts = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(16));
        if ((long)HeaderSize + (long)count * EntrySize > data.Length) throw new InvalidDataException("the talk table is cut short");
        for (int i = 0; i < count; i++)
        {
            var e = data.AsSpan(HeaderSize + i * EntrySize, EntrySize);
            uint flags = BinaryPrimitives.ReadUInt32LittleEndian(e);
            var entry = new Entry();
            if ((flags & SoundPresent) != 0) entry.Sound = Encoding.ASCII.GetString(e.Slice(4, 16)).TrimEnd('\0');
            uint at = BinaryPrimitives.ReadUInt32LittleEndian(e[28..]), size = BinaryPrimitives.ReadUInt32LittleEndian(e[32..]);
            if ((flags & TextPresent) != 0 && size > 0 && texts + at + size <= data.Length) entry.Text = decode(data.AsSpan((int)(texts + at), (int)size).ToArray());
            if ((flags & LengthPresent) != 0) entry.SoundLength = BinaryPrimitives.ReadSingleLittleEndian(e[36..]);
            tlk.Entries.Add(entry);
        }
        return tlk;
    }

    public byte[] Write(Func<string, byte[]> encode)
    {
        var bodies = Entries.Select(e => encode(e.Text)).ToList();
        int textStart = HeaderSize + Entries.Count * EntrySize;
        var data = new byte[textStart + bodies.Sum(b => b.Length)];
        Encoding.ASCII.GetBytes("TLK V3.0").CopyTo(data, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8), Language);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12), (uint)Entries.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16), (uint)textStart);
        int at = 0;
        for (int i = 0; i < Entries.Count; i++)
        {
            var e = data.AsSpan(HeaderSize + i * EntrySize, EntrySize);
            var entry = Entries[i];
            uint flags = (bodies[i].Length > 0 ? TextPresent : 0) | (entry.Sound.Length > 0 ? SoundPresent : 0) | (entry.SoundLength > 0 ? LengthPresent : 0);
            BinaryPrimitives.WriteUInt32LittleEndian(e, flags);
            Encoding.ASCII.GetBytes(entry.Sound.Length > 16 ? entry.Sound[..16] : entry.Sound).CopyTo(e[4..]);
            BinaryPrimitives.WriteUInt32LittleEndian(e[28..], (uint)at);
            BinaryPrimitives.WriteUInt32LittleEndian(e[32..], (uint)bodies[i].Length);
            BinaryPrimitives.WriteSingleLittleEndian(e[36..], entry.SoundLength);
            bodies[i].CopyTo(data, textStart + at);
            at += bodies[i].Length;
        }
        return data;
    }

    /// <summary>Sets the text of entry <paramref name="index"/>, adding empty entries up to it.</summary>
    public void Set(int index, string text)
    {
        while (Entries.Count <= index) Entries.Add(new Entry());
        Entries[index].Text = text;
    }

    public string Get(int index) => index >= 0 && index < Entries.Count ? Entries[index].Text : "";
}
