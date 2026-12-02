using System.Buffers.Binary;
using System.Text;

namespace OpenWinter.Editor.Storage;

/// <summary>An archive the editor cannot read faithfully. Such a module opens read-only.</summary>
public sealed class ErfFormatException(string message) : Exception(message);

/// <summary>One resource in an archive.</summary>
public sealed class ErfItem
{
    /// <summary>The name field exactly as stored (16 or 32 bytes), case and padding included.</summary>
    public byte[] NameRaw = [];
    public ushort Type;
    /// <summary>The key entry's last two bytes; unused by the format, kept as found.</summary>
    public ushort Unused;

    internal long Offset;
    internal long Size;
    internal byte[]? Replacement;

    public string Name
    {
        get
        {
            int nul = Array.IndexOf(NameRaw, (byte)0);
            return Encoding.Latin1.GetString(NameRaw, 0, nul < 0 ? NameRaw.Length : nul);
        }
    }

    public long Length => Replacement?.Length ?? Size;
    public bool Changed => Replacement != null;
}

/// <summary>
/// A MOD/ERF/HAK/NWM archive the editor can change without disturbing what it did not touch.
/// Resource bytes are read on demand and copied as they are; names keep their stored case;
/// the header's build date, description reference and reserved bytes are carried over. An
/// archive with no changes writes out as an exact copy of the file it came from.
/// </summary>
public sealed class ErfArchive : IDisposable
{
    const int HeaderSize = 160;

    readonly byte[] _header;
    readonly byte[] _locStrings;
    readonly string? _path;
    readonly byte[]? _bytes;
    readonly long _sourceLength;
    FileStream? _stream;
    bool _structureChanged;

    public List<ErfItem> Items { get; } = new();
    public string FileType => Encoding.Latin1.GetString(_header, 0, 4);
    public string Version => Encoding.Latin1.GetString(_header, 4, 4);
    int NameSize => Version == "V1.1" ? 32 : 16;

    public bool Changed => _structureChanged || Items.Any(i => i.Changed);

    ErfArchive(string? path, byte[]? bytes)
    {
        _path = path;
        _bytes = bytes;
        _sourceLength = bytes?.Length ?? new FileInfo(path!).Length;
        if (_sourceLength < HeaderSize) throw new ErfFormatException($"archive of {_sourceLength} bytes is shorter than its header");
        _header = ReadSource(0, HeaderSize);
        if (Version is not ("V1.0" or "V1.1")) throw new ErfFormatException($"archive version '{Version}' is not V1.0 or V1.1");
        uint locSize = H(12), count = H(16), offLoc = H(20), offKey = H(24), offRes = H(28);
        int keySize = NameSize + 8;
        Need(offLoc, locSize, "description block");
        Need(offKey, (long)count * keySize, "key list");
        Need(offRes, (long)count * 8, "resource list");
        _locStrings = ReadSource(offLoc, (int)locSize);
        var keys = ReadSource(offKey, checked((int)((long)count * keySize)));
        var res = ReadSource(offRes, checked((int)((long)count * 8)));
        for (int i = 0; i < count; i++)
        {
            var key = keys.AsSpan(i * keySize, keySize);
            var item = new ErfItem
            {
                NameRaw = key[..NameSize].ToArray(),
                Type = BinaryPrimitives.ReadUInt16LittleEndian(key[(NameSize + 4)..]),
                Unused = BinaryPrimitives.ReadUInt16LittleEndian(key[(NameSize + 6)..]),
                Offset = BinaryPrimitives.ReadUInt32LittleEndian(res.AsSpan(i * 8)),
                Size = BinaryPrimitives.ReadUInt32LittleEndian(res.AsSpan(i * 8 + 4)),
            };
            // Resource ids other than 0,1,2.. cannot be reproduced once the list is rebuilt.
            uint id = BinaryPrimitives.ReadUInt32LittleEndian(key[NameSize..]);
            if (id != i) throw new ErfFormatException($"archive resource {i} carries id {id}");
            Need(item.Offset, item.Size, $"resource '{item.Name}'");
            Items.Add(item);
        }
    }

    public static ErfArchive Open(string path) => new(path, null);

    public static ErfArchive FromBytes(byte[] bytes) => new(null, bytes);

    uint H(int at) => BinaryPrimitives.ReadUInt32LittleEndian(_header.AsSpan(at, 4));

    void Need(long at, long size, string what)
    {
        if (at + size > _sourceLength) throw new ErfFormatException($"archive {what} runs past the end of the file");
    }

    byte[] ReadSource(long at, int size)
    {
        var buf = new byte[size];
        if (_bytes != null) { _bytes.AsSpan((int)at, size).CopyTo(buf); return buf; }
        // Shared for reading and deleting, so a save can replace the file while it is open here.
        _stream ??= new FileStream(_path!, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 16, FileOptions.RandomAccess);
        _stream.Position = at;
        _stream.ReadExactly(buf);
        return buf;
    }

    /// <summary>The resource's current bytes: its replacement if it has one, else as stored.</summary>
    public byte[] Read(ErfItem item) => item.Replacement ?? ReadSource(item.Offset, checked((int)item.Size));

    /// <summary>First resource of that name and type; names compare without regard to case.</summary>
    public ErfItem? Find(string name, ushort type)
    {
        foreach (var i in Items)
            if (i.Type == type && string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase)) return i;
        return null;
    }

    public void Replace(ErfItem item, byte[] data) => item.Replacement = data;

    public ErfItem Add(string name, ushort type, byte[] data)
    {
        var raw = Encoding.Latin1.GetBytes(name);
        if (raw.Length == 0 || raw.Length > NameSize) throw new ArgumentException($"resource names are 1 to {NameSize} characters: {name}");
        if (Find(name, type) != null) throw new ArgumentException($"resource already present: {name}");
        var item = new ErfItem { NameRaw = new byte[NameSize], Type = type, Replacement = data };
        raw.CopyTo(item.NameRaw, 0);
        Items.Add(item);
        _structureChanged = true;
        return item;
    }

    public void Remove(ErfItem item)
    {
        if (Items.Remove(item)) _structureChanged = true;
    }

    /// <summary>
    /// Writes the archive. Unchanged, it is a byte-for-byte copy of the source; changed (or
    /// with <paramref name="rebuild"/>), it is laid out afresh: header, descriptions, keys,
    /// resource list, then each resource's bytes in list order.
    /// </summary>
    public void WriteTo(Stream output, bool rebuild = false)
    {
        if (!Changed && !rebuild)
        {
            CopySource(output, 0, _sourceLength);
            return;
        }
        int keySize = NameSize + 8;
        long offLoc = HeaderSize, offKey = offLoc + _locStrings.Length, offRes = offKey + (long)Items.Count * keySize;
        long offData = offRes + (long)Items.Count * 8, total = offData;
        foreach (var i in Items) total += i.Length;
        if (total > uint.MaxValue) throw new ErfFormatException("archive larger than 4 GB");

        var header = (byte[])_header.Clone();
        void Put(int at, long v) => BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(at, 4), (uint)v);
        Put(16, Items.Count); Put(20, offLoc); Put(24, offKey); Put(28, offRes);
        output.Write(header);
        output.Write(_locStrings);

        var keys = new byte[(long)Items.Count * keySize];
        var res = new byte[(long)Items.Count * 8];
        long at = offData;
        for (int i = 0; i < Items.Count; i++)
        {
            var item = Items[i];
            var key = keys.AsSpan(i * keySize, keySize);
            item.NameRaw.CopyTo(key);
            BinaryPrimitives.WriteUInt32LittleEndian(key[NameSize..], (uint)i);
            BinaryPrimitives.WriteUInt16LittleEndian(key[(NameSize + 4)..], item.Type);
            BinaryPrimitives.WriteUInt16LittleEndian(key[(NameSize + 6)..], item.Unused);
            BinaryPrimitives.WriteUInt32LittleEndian(res.AsSpan(i * 8), (uint)at);
            BinaryPrimitives.WriteUInt32LittleEndian(res.AsSpan(i * 8 + 4), (uint)item.Length);
            at += item.Length;
        }
        output.Write(keys);
        output.Write(res);
        foreach (var item in Items)
        {
            if (item.Replacement != null) output.Write(item.Replacement);
            else CopySource(output, item.Offset, item.Size);
        }
    }

    void CopySource(Stream output, long at, long size)
    {
        if (_bytes != null) { output.Write(_bytes.AsSpan((int)at, (int)size)); return; }
        var buf = new byte[(int)Math.Min(size, 1 << 20)];
        _stream ??= new FileStream(_path!, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 16, FileOptions.RandomAccess);
        _stream.Position = at;
        while (size > 0)
        {
            int n = (int)Math.Min(size, buf.Length);
            _stream.ReadExactly(buf, 0, n);
            output.Write(buf, 0, n);
            size -= n;
        }
    }

    /// <summary>Closes the handle on the source file; the next read opens it again.</summary>
    public void ReleaseFile()
    {
        _stream?.Dispose();
        _stream = null;
    }

    public void Dispose()
    {
        _stream?.Dispose();
        _stream = null;
    }
}
