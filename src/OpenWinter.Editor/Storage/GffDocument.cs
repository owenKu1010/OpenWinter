using System.Buffers.Binary;
using System.Text;

namespace OpenWinter.Editor.Storage;

/// <summary>A GFF the editor cannot read faithfully. Such a resource opens read-only.</summary>
public sealed class GffFormatException(string message) : Exception(message);

/// <summary>GFF field types, per BioWare's published GFF specification.</summary>
public static class GffType
{
    public const uint Byte = 0, Char = 1, Word = 2, Short = 3, Dword = 4, Int = 5, Dword64 = 6, Int64 = 7,
        Float = 8, Double = 9, String = 10, ResRef = 11, LocString = 12, Void = 13, Struct = 14, List = 15;
}

/// <summary>One language's text in a localized string, as stored.</summary>
public sealed class GffLocText
{
    /// <summary>Language id times two, plus one for the feminine form.</summary>
    public uint Id;
    public byte[] Raw = [];
}

/// <summary>A localized string: a talk-table reference and any embedded texts, in stored order.</summary>
public sealed class GffLocString
{
    public uint StrRef = 0xFFFFFFFF;
    public List<GffLocText> Texts = new();
}

/// <summary>
/// One field. <see cref="Value"/> holds, by <see cref="Type"/>: a <see cref="uint"/> (the raw
/// 32-bit word, for every type of four bytes or fewer, floats included), a <see cref="ulong"/>
/// (raw 64 bits), a <see cref="T:byte[]"/> (stored bytes of a string, resref or void),
/// a <see cref="GffLocString"/>, a <see cref="GffStruct"/> or a <see cref="List{GffStruct}"/>.
/// </summary>
public sealed class GffField
{
    /// <summary>Label bytes up to the first NUL (at most 16).</summary>
    public byte[] LabelRaw = [];
    public uint Type;
    public object Value = 0u;

    public string Label => Encoding.Latin1.GetString(LabelRaw);
}

public sealed class GffStruct
{
    public uint Id;
    public List<GffField> Fields = new();

    public GffField? Find(string label)
    {
        foreach (var f in Fields)
            if (f.Label == label) return f;
        return null;
    }

    public uint GetUInt(string label, uint fallback = 0) => Find(label)?.Value is uint v ? v : fallback;

    public byte[]? GetRaw(string label) => Find(label)?.Value as byte[];

    public GffStruct? GetStruct(string label) => Find(label)?.Value as GffStruct;

    public List<GffStruct> GetList(string label) => Find(label)?.Value as List<GffStruct> ?? new();

    /// <summary>A copy that shares nothing with this struct: changing one leaves the other as it was.</summary>
    public GffStruct Clone()
    {
        var copy = new GffStruct { Id = Id };
        foreach (var f in Fields)
            copy.Fields.Add(new GffField
            {
                LabelRaw = (byte[])f.LabelRaw.Clone(), Type = f.Type,
                Value = f.Value switch
                {
                    byte[] raw => raw.Clone(),
                    GffLocString loc => new GffLocString { StrRef = loc.StrRef, Texts = loc.Texts.Select(t => new GffLocText { Id = t.Id, Raw = (byte[])t.Raw.Clone() }).ToList() },
                    GffStruct child => child.Clone(),
                    List<GffStruct> list => list.Select(e => e.Clone()).ToList(),
                    var v => v,
                },
            });
        return copy;
    }

    /// <summary>Sets a field, replacing its type and value, or appends it.</summary>
    public GffField Set(string label, uint type, object value)
    {
        var f = Find(label);
        if (f == null)
        {
            var raw = Encoding.Latin1.GetBytes(label);
            if (raw.Length is 0 or > 16) throw new ArgumentException("GFF labels are 1 to 16 characters: " + label);
            Fields.Add(f = new GffField { LabelRaw = raw });
        }
        f.Type = type;
        f.Value = value;
        return f;
    }
}

/// <summary>
/// A GFF file the editor can change without disturbing what it did not touch. Strings stay
/// as their stored bytes; field order, unknown labels and localized-string order are kept.
/// <see cref="ToBytes"/> hands back the original file while the tree still equals it, and
/// lays the file out afresh only once something changed.
/// </summary>
public sealed class GffDocument
{
    const int HeaderSize = 56;

    public string FileType = "GFF ";
    public string Version = "V3.2";
    public GffStruct Root = new() { Id = 0xFFFFFFFF };

    /// <summary>The file as loaded; null for a new document.</summary>
    public byte[]? Original { get; private set; }

    /// <summary>
    /// True when the file numbers a struct's fields by position instead of by byte offset
    /// (seen in a few community-edited modules). Read correctly either way; rewritten to the
    /// specified form when changed.
    /// </summary>
    public bool PackedFieldIndices { get; private set; }

    /// <summary>Localized strings in the loaded file whose stated size disagrees with their texts.</summary>
    public int LocSizeMismatches { get; private set; }

    public static GffDocument Load(byte[] data)
    {
        var doc = Parse(data);
        doc.Original = data;
        return doc;
    }

    /// <summary>
    /// Takes <paramref name="saved"/> as the file this tree now stands for: after a save, the
    /// tree is unchanged again, and stays the same object so the edit history still points at it.
    /// </summary>
    public void Rebase(byte[] saved) => Original = saved;

    /// <summary>The original bytes while nothing changed, a fresh layout otherwise.</summary>
    public byte[] ToBytes()
    {
        if (Original != null && !IsModified()) return Original;
        return Serialize();
    }

    public bool IsModified()
    {
        if (Original == null) return true;
        var was = Parse(Original);
        return was.FileType != FileType || was.Version != Version || !DeepEquals(was.Root, Root);
    }

    public static bool DeepEquals(GffStruct a, GffStruct b)
    {
        if (a.Id != b.Id || a.Fields.Count != b.Fields.Count) return false;
        for (int i = 0; i < a.Fields.Count; i++)
        {
            GffField x = a.Fields[i], y = b.Fields[i];
            if (x.Type != y.Type || !x.LabelRaw.AsSpan().SequenceEqual(y.LabelRaw)) return false;
            switch (x.Value)
            {
                case uint u when y.Value is uint v && u == v: break;
                case ulong u when y.Value is ulong v && u == v: break;
                case byte[] u when y.Value is byte[] v && u.AsSpan().SequenceEqual(v): break;
                case GffStruct u when y.Value is GffStruct v && DeepEquals(u, v): break;
                case GffLocString u when y.Value is GffLocString v && u.StrRef == v.StrRef && u.Texts.Count == v.Texts.Count:
                    for (int k = 0; k < u.Texts.Count; k++)
                        if (u.Texts[k].Id != v.Texts[k].Id || !u.Texts[k].Raw.AsSpan().SequenceEqual(v.Texts[k].Raw)) return false;
                    break;
                case List<GffStruct> u when y.Value is List<GffStruct> v && u.Count == v.Count:
                    for (int k = 0; k < u.Count; k++)
                        if (!DeepEquals(u[k], v[k])) return false;
                    break;
                default: return false;
            }
        }
        return true;
    }

    /// <summary>Every stored text in the tree: plain strings and each localized text.</summary>
    public static IEnumerable<byte[]> Texts(GffStruct node)
    {
        foreach (var f in node.Fields)
        {
            switch (f.Value)
            {
                case byte[] raw when f.Type == GffType.String: yield return raw; break;
                case GffLocString loc:
                    foreach (var t in loc.Texts) yield return t.Raw;
                    break;
                case GffStruct s:
                    foreach (var t in Texts(s)) yield return t;
                    break;
                case List<GffStruct> list:
                    foreach (var s in list)
                        foreach (var t in Texts(s)) yield return t;
                    break;
            }
        }
    }

    // ---- reading ----

    static GffDocument Parse(byte[] d)
    {
        if (d.Length < HeaderSize) throw new GffFormatException($"GFF of {d.Length} bytes is shorter than its header");
        var doc = new GffDocument { FileType = Encoding.Latin1.GetString(d, 0, 4), Version = Encoding.Latin1.GetString(d, 4, 4) };
        if (doc.Version != "V3.2") throw new GffFormatException($"GFF version '{doc.Version}' is not V3.2");
        var r = new Reader(d);
        doc.PackedFieldIndices = r.Packed;
        doc.Root = r.StructCount == 0 ? new GffStruct { Id = 0xFFFFFFFF } : r.Struct(0, 0);
        doc.LocSizeMismatches = r.LocSizeMismatches;
        return doc;
    }

    sealed class Reader
    {
        readonly byte[] _d;
        readonly long _structs, _fields, _labels, _data, _fieldIdx, _listIdx;
        readonly long _fieldCount, _labelCount, _dataSize, _fieldIdxSize, _listIdxSize;
        public readonly long StructCount;
        public readonly bool Packed;
        public int LocSizeMismatches;
        readonly HashSet<uint> _open = new();

        public Reader(byte[] d)
        {
            _d = d;
            _structs = U(8); StructCount = U(12);
            _fields = U(16); _fieldCount = U(20);
            _labels = U(24); _labelCount = U(28);
            _data = U(32); _dataSize = U(36);
            _fieldIdx = U(40); _fieldIdxSize = U(44);
            _listIdx = U(48); _listIdxSize = U(52);
            Need(_structs, StructCount * 12, "struct array");
            Need(_fields, _fieldCount * 12, "field array");
            Need(_labels, _labelCount * 16, "label array");
            Need(_data, _dataSize, "field data");
            Need(_fieldIdx, _fieldIdxSize, "field indices");
            Need(_listIdx, _listIdxSize, "list indices");
            long direct = Score(false, out long total);
            Packed = direct != total && Score(true, out _) > direct;
        }

        uint U(long at) => BinaryPrimitives.ReadUInt32LittleEndian(_d.AsSpan((int)at, 4));

        void Need(long at, long size, string what)
        {
            if (at < 0 || size < 0 || at + size > _d.Length) throw new GffFormatException($"GFF {what} runs past the end of the file");
        }

        /// <summary>
        /// How cleanly the multi-field structs read when their index is taken as a byte offset
        /// (the specification) or as a position: fields reached once count for, fields reached
        /// again count against. -1 when an index falls outside the file.
        /// </summary>
        long Score(bool packed, out long total)
        {
            total = 0;
            var seen = new HashSet<uint>();
            for (long i = 0; i < StructCount; i++)
            {
                uint index = U(_structs + i * 12 + 4), count = U(_structs + i * 12 + 8);
                if (count <= 1) continue;
                long at = packed ? (long)index * 4 : index;
                if (at + (long)count * 4 > _fieldIdxSize) return -1;
                for (uint k = 0; k < count; k++)
                {
                    uint field = U(_fieldIdx + at + k * 4);
                    if (field >= _fieldCount) return -1;
                    seen.Add(field);
                }
                total += count;
            }
            return seen.Count - (total - seen.Count);
        }

        public GffStruct Struct(uint index, int depth)
        {
            if (index >= StructCount) throw new GffFormatException($"GFF struct {index} is outside the struct array");
            if (depth > 200 || !_open.Add(index)) throw new GffFormatException("GFF structs nest in a loop");
            long at = _structs + (long)index * 12;
            uint data = U(at + 4), count = U(at + 8);
            var s = new GffStruct { Id = U(at) };
            if (count == 1) s.Fields.Add(Field(data, depth));
            else if (count > 1)
            {
                long idx = Packed ? (long)data * 4 : data;
                if (idx + (long)count * 4 > _fieldIdxSize) throw new GffFormatException("GFF struct's field indices run past their block");
                s.Fields.Capacity = (int)count;
                for (uint k = 0; k < count; k++) s.Fields.Add(Field(U(_fieldIdx + idx + k * 4), depth));
            }
            _open.Remove(index);
            return s;
        }

        GffField Field(uint index, int depth)
        {
            if (index >= _fieldCount) throw new GffFormatException($"GFF field {index} is outside the field array");
            long at = _fields + (long)index * 12;
            uint type = U(at), label = U(at + 4), data = U(at + 8);
            if (label >= _labelCount) throw new GffFormatException($"GFF label {label} is outside the label array");
            var name = _d.AsSpan((int)(_labels + (long)label * 16), 16);
            int nul = name.IndexOf((byte)0);
            var f = new GffField { Type = type, LabelRaw = (nul < 0 ? name : name[..nul]).ToArray() };
            switch (type)
            {
                case <= GffType.Int or GffType.Float:
                    f.Value = data;
                    break;
                case GffType.Dword64 or GffType.Int64 or GffType.Double:
                    f.Value = BinaryPrimitives.ReadUInt64LittleEndian(Data(data, 8));
                    break;
                case GffType.String or GffType.Void:
                    f.Value = Data(data + 4L, U(_data + Check(data, 4))).ToArray();
                    break;
                case GffType.ResRef:
                    f.Value = Data(data + 1L, Data(data, 1)[0]).ToArray();
                    break;
                case GffType.LocString:
                {
                    Check(data, 12);
                    long end = data + 4L + U(_data + data);
                    var loc = new GffLocString { StrRef = U(_data + data + 4) };
                    uint n = U(_data + data + 8);
                    long p = data + 12L;
                    for (uint k = 0; k < n; k++)
                    {
                        Check(p, 8);
                        uint len = U(_data + p + 4);
                        loc.Texts.Add(new GffLocText { Id = U(_data + p), Raw = Data(p + 8, len).ToArray() });
                        p += 8 + len;
                    }
                    // Some community tools state a size four bytes too large. The texts are found by
                    // their count, as the game does; a rewrite states the true size.
                    if (p != end) LocSizeMismatches++;
                    f.Value = loc;
                    break;
                }
                case GffType.Struct:
                    f.Value = Struct(data, depth + 1);
                    break;
                case GffType.List:
                {
                    if (data + 4L > _listIdxSize) throw new GffFormatException("GFF list runs past the list indices");
                    uint n = U(_listIdx + data);
                    if (data + 4L + (long)n * 4 > _listIdxSize) throw new GffFormatException("GFF list runs past the list indices");
                    var list = new List<GffStruct>((int)n);
                    for (uint k = 0; k < n; k++) list.Add(Struct(U(_listIdx + data + 4 + k * 4), depth + 1));
                    f.Value = list;
                    break;
                }
                default:
                    throw new GffFormatException($"GFF field '{f.Label}' has unknown type {type}");
            }
            return f;
        }

        long Check(long offset, long size)
        {
            if (offset < 0 || offset + size > _dataSize) throw new GffFormatException("GFF field data runs past its block");
            return offset;
        }

        ReadOnlySpan<byte> Data(long offset, long size) => _d.AsSpan((int)(_data + Check(offset, size)), (int)size);
    }

    // ---- writing ----

    /// <summary>Lays the tree out as a new file, whether or not it changed.</summary>
    public byte[] Serialize()
    {
        var w = new Writer();
        w.AddStruct(Root);
        return w.Build(FileType, Version);
    }

    sealed class Writer
    {
        readonly List<(uint Id, uint Data, uint Count)> _structs = new();
        readonly List<(uint Type, uint Label, uint Data)> _fields = new();
        readonly List<byte[]> _labels = new();
        readonly Dictionary<string, uint> _labelIndex = new(StringComparer.Ordinal);
        readonly MemoryStream _data = new();
        readonly List<uint> _fieldIdx = new(), _listIdx = new();

        public uint AddStruct(GffStruct s)
        {
            uint index = (uint)_structs.Count;
            _structs.Add(default);
            int first = _fields.Count, n = s.Fields.Count;
            for (int i = 0; i < n; i++) _fields.Add(default);
            uint data = 0xFFFFFFFF;
            if (n == 1) data = (uint)first;
            else if (n > 1)
            {
                data = (uint)(_fieldIdx.Count * 4);
                for (int i = 0; i < n; i++) _fieldIdx.Add((uint)(first + i));
            }
            _structs[(int)index] = (s.Id, data, (uint)n);
            for (int i = 0; i < n; i++)
            {
                var f = s.Fields[i];
                _fields[first + i] = (f.Type, Label(f.LabelRaw), Value(f));
            }
            return index;
        }

        uint Label(byte[] raw)
        {
            if (raw.Length > 16) throw new GffFormatException("GFF label longer than 16 bytes");
            string key = Encoding.Latin1.GetString(raw);
            if (_labelIndex.TryGetValue(key, out uint at)) return at;
            var padded = new byte[16];
            raw.CopyTo(padded, 0);
            _labels.Add(padded);
            return _labelIndex[key] = (uint)_labels.Count - 1;
        }

        uint Value(GffField f)
        {
            Span<byte> word = stackalloc byte[8];
            uint at = (uint)_data.Length;
            switch (f.Value)
            {
                case uint v when f.Type is <= GffType.Int or GffType.Float:
                    return v;
                case ulong v when f.Type is GffType.Dword64 or GffType.Int64 or GffType.Double:
                    BinaryPrimitives.WriteUInt64LittleEndian(word, v);
                    _data.Write(word);
                    return at;
                case byte[] raw when f.Type is GffType.String or GffType.Void:
                    BinaryPrimitives.WriteUInt32LittleEndian(word, (uint)raw.Length);
                    _data.Write(word[..4]);
                    _data.Write(raw);
                    return at;
                case byte[] raw when f.Type == GffType.ResRef:
                    if (raw.Length > 255) throw new GffFormatException($"GFF resref '{f.Label}' longer than 255 bytes");
                    _data.WriteByte((byte)raw.Length);
                    _data.Write(raw);
                    return at;
                case GffLocString loc when f.Type == GffType.LocString:
                    BinaryPrimitives.WriteUInt32LittleEndian(word, (uint)(8 + loc.Texts.Sum(t => 8L + t.Raw.Length)));
                    BinaryPrimitives.WriteUInt32LittleEndian(word[4..], loc.StrRef);
                    _data.Write(word);
                    BinaryPrimitives.WriteUInt32LittleEndian(word, (uint)loc.Texts.Count);
                    _data.Write(word[..4]);
                    foreach (var t in loc.Texts)
                    {
                        BinaryPrimitives.WriteUInt32LittleEndian(word, t.Id);
                        BinaryPrimitives.WriteUInt32LittleEndian(word[4..], (uint)t.Raw.Length);
                        _data.Write(word);
                        _data.Write(t.Raw);
                    }
                    return at;
                case GffStruct s when f.Type == GffType.Struct:
                    return AddStruct(s);
                case List<GffStruct> list when f.Type == GffType.List:
                {
                    int slot = _listIdx.Count;
                    _listIdx.Add((uint)list.Count);
                    for (int i = 0; i < list.Count; i++) _listIdx.Add(0);
                    for (int i = 0; i < list.Count; i++) _listIdx[slot + 1 + i] = AddStruct(list[i]);
                    return (uint)(slot * 4);
                }
                default:
                    throw new GffFormatException($"GFF field '{f.Label}' of type {f.Type} holds a {f.Value.GetType().Name}");
            }
        }

        public byte[] Build(string fileType, string version)
        {
            long structs = HeaderSize, fields = structs + _structs.Count * 12L, labels = fields + _fields.Count * 12L;
            long data = labels + _labels.Count * 16L, fieldIdx = data + _data.Length, listIdx = fieldIdx + _fieldIdx.Count * 4L;
            long total = listIdx + _listIdx.Count * 4L;
            if (total > int.MaxValue) throw new GffFormatException("GFF larger than 2 GB");
            var buf = new byte[total];
            var s = buf.AsSpan();
            Encoding.Latin1.GetBytes(fileType.PadRight(4)[..4], s[..4]);
            Encoding.Latin1.GetBytes(version.PadRight(4)[..4], s[4..8]);
            void Put(int at, long v) => BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(at, 4), (uint)v);
            Put(8, structs); Put(12, _structs.Count);
            Put(16, fields); Put(20, _fields.Count);
            Put(24, labels); Put(28, _labels.Count);
            Put(32, data); Put(36, _data.Length);
            Put(40, fieldIdx); Put(44, _fieldIdx.Count * 4L);
            Put(48, listIdx); Put(52, _listIdx.Count * 4L);
            int at = (int)structs;
            foreach (var (id, d, count) in _structs) { Put(at, id); Put(at + 4, d); Put(at + 8, count); at += 12; }
            foreach (var (type, label, d) in _fields) { Put(at, type); Put(at + 4, label); Put(at + 8, d); at += 12; }
            foreach (var label in _labels) { label.CopyTo(buf, at); at += 16; }
            _data.ToArray().CopyTo(buf, at); at += (int)_data.Length;
            foreach (uint v in _fieldIdx) { Put(at, v); at += 4; }
            foreach (uint v in _listIdx) { Put(at, v); at += 4; }
            return buf;
        }
    }
}
