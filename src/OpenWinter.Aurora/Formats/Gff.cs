using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace OpenWinter.Aurora.Formats;

public enum GffType : uint
{
    Byte, Char, Word, Short, DWord, Int, DWord64, Int64, Float, Double,
    ExoString, ResRef, LocString, Void, Struct, List, Orientation, Vector,
}

/// <summary>Localised string: a talk-table reference and/or embedded strings keyed by language*2+gender.</summary>
public sealed class LocString
{
    public int StrRef = -1;
    public readonly SortedDictionary<int, string> Strings = new();

    public LocString() { }
    public LocString(string text) { Strings[0] = text; }

    public string FirstString => Strings.Count > 0 ? Strings.First().Value : "";

    /// <summary>Embedded text for the language if present, else the talk table, else any embedded text.</summary>
    public string Resolve(TalkTable? tlk, int language = 0)
    {
        if (Strings.TryGetValue(language * 2, out var s) && s.Length > 0) return s;
        if (StrRef >= 0 && tlk != null)
        {
            var t = tlk.Get((uint)StrRef);
            if (t.Length > 0) return t;
        }
        return FirstString;
    }

    public LocString Clone()
    {
        var c = new LocString { StrRef = StrRef };
        foreach (var kv in Strings) c.Strings[kv.Key] = kv.Value;
        return c;
    }
}

public sealed class GffField
{
    public string Label;
    public GffType Type;
    public object Value;

    public GffField(string label, GffType type, object value)
    {
        Label = label;
        Type = type;
        Value = value;
    }
}

/// <summary>A GFF struct: an ordered set of labelled, typed fields.</summary>
public sealed class GffStruct
{
    public uint StructType;
    public readonly List<GffField> Fields = new();

    public GffStruct(uint structType = 0) { StructType = structType; }

    public GffField? Field(string label)
    {
        foreach (var f in Fields)
            if (string.Equals(f.Label, label, StringComparison.Ordinal)) return f;
        foreach (var f in Fields)
            if (string.Equals(f.Label, label, StringComparison.OrdinalIgnoreCase)) return f;
        return null;
    }

    public bool Has(string label) => Field(label) != null;
    public object? this[string label] => Field(label)?.Value;

    public long GetInt(string label, long fallback = 0) => Field(label)?.Value switch
    {
        byte v => v,
        sbyte v => v,
        ushort v => v,
        short v => v,
        uint v => v,
        int v => v,
        ulong v => (long)v,
        long v => v,
        float v => (long)v,
        double v => (long)v,
        _ => fallback,
    };

    public float GetFloat(string label, float fallback = 0f) => Field(label)?.Value switch
    {
        float v => v,
        double v => (float)v,
        byte v => v,
        short v => v,
        int v => v,
        uint v => v,
        ushort v => v,
        _ => fallback,
    };

    public string GetString(string label, string fallback = "") => Field(label)?.Value switch
    {
        string s => s,
        LocString l => l.FirstString,
        _ => fallback,
    };

    public LocString GetLocString(string label) => Field(label)?.Value switch
    {
        LocString l => l,
        string s => new LocString(s),
        _ => new LocString(),
    };

    public List<GffStruct> GetList(string label) => Field(label)?.Value as List<GffStruct> ?? new List<GffStruct>();
    public GffStruct? GetStruct(string label) => Field(label)?.Value as GffStruct;
    public Vector3 GetVector(string label) => Field(label)?.Value is Vector3 v ? v : Vector3.Zero;
    public byte[] GetBytes(string label) => Field(label)?.Value as byte[] ?? Array.Empty<byte>();

    public GffStruct Set(string label, GffType type, object value)
    {
        var f = Field(label);
        if (f == null) Fields.Add(new GffField(label, type, value));
        else { f.Type = type; f.Value = value; }
        return this;
    }

    public GffStruct SetByte(string label, int v) => Set(label, GffType.Byte, (byte)v);
    /// <summary>
    /// A 2DA row id the original stores as a BYTE (class, package): written as BYTE while it fits, so files stay
    /// byte-identical to the original's, and as WORD beyond 255 (tables with more rows) instead of wrapping.
    /// </summary>
    public GffStruct SetRowId(string label, int v) => v is >= 0 and <= 255 ? SetByte(label, v) : SetWord(label, v);
    public GffStruct SetWord(string label, int v) => Set(label, GffType.Word, (ushort)v);
    public GffStruct SetShort(string label, int v) => Set(label, GffType.Short, (short)v);
    public GffStruct SetDWord(string label, uint v) => Set(label, GffType.DWord, v);
    public GffStruct SetInt(string label, int v) => Set(label, GffType.Int, v);
    public GffStruct SetFloat(string label, float v) => Set(label, GffType.Float, v);
    public GffStruct SetString(string label, string v) => Set(label, GffType.ExoString, v);
    public GffStruct SetResRef(string label, string v) => Set(label, GffType.ResRef, v);
    public GffStruct SetLocString(string label, LocString v) => Set(label, GffType.LocString, v);
    public GffStruct SetList(string label, List<GffStruct> v) => Set(label, GffType.List, v);
    public GffStruct SetStruct(string label, GffStruct v) => Set(label, GffType.Struct, v);

    public bool Remove(string label) => Fields.RemoveAll(f => f.Label == label) > 0;

    public GffStruct DeepClone()
    {
        var c = new GffStruct(StructType);
        foreach (var f in Fields)
        {
            object v = f.Value switch
            {
                GffStruct s => s.DeepClone(),
                List<GffStruct> l => l.Select(x => x.DeepClone()).ToList(),
                LocString ls => ls.Clone(),
                byte[] b => (byte[])b.Clone(),
                _ => f.Value,
            };
            c.Fields.Add(new GffField(f.Label, f.Type, v));
        }
        return c;
    }
}

/// <summary>What <see cref="Gff.ReadStrict(byte[], out GffInfo)"/> found in a file's header and layout.</summary>
/// <param name="EntryIndexed">
/// Structs give their place in the field index table as an entry number, not the byte offset the format asks for
/// (some third-party tools write module.ifo this way). <see cref="Gff.Write"/> never does.
/// </param>
public readonly record struct GffInfo(string FileType, string Version, bool EntryIndexed);

/// <summary>GFF V3.2 reader and writer.</summary>
public static class Gff
{
    public static GffStruct Read(byte[] buf) => Read(buf, out _);

    /// <summary>
    /// Reads a GFF file; malformed data throws <see cref="InvalidDataException"/>. A file shorter than its header
    /// reads as an empty struct, the version is not looked at, and a field of an unknown type reads as 0:
    /// <see cref="ReadStrict(byte[], out GffInfo)"/> refuses all three.
    /// </summary>
    public static GffStruct Read(byte[] buf, out string fileType)
    {
        fileType = buf.Length >= 4 ? Encoding.ASCII.GetString(buf, 0, 4) : "";
        if (buf.Length < 56) return new GffStruct();
        return new Reader(buf, strict: false).ReadStruct(0);
    }

    public static GffStruct ReadStrict(byte[] buf) => ReadStrict(buf, out _);

    /// <summary>
    /// Reads a GFF file and throws <see cref="InvalidDataException"/> for anything <see cref="Read(byte[], out string)"/>
    /// lets pass: a file shorter than the 56-byte header, a version other than V3.2, a header table that runs past the
    /// end of the file, no root struct, a field of an unknown type.
    /// </summary>
    public static GffStruct ReadStrict(byte[] buf, out GffInfo info)
    {
        if (buf.Length < 56) throw new InvalidDataException($"GFF: {buf.Length} bytes is shorter than the 56-byte header");
        string version = Encoding.ASCII.GetString(buf, 4, 4);
        if (version != "V3.2") throw new InvalidDataException($"GFF: version \"{version}\" is not V3.2");
        var reader = new Reader(buf, strict: true);
        info = new GffInfo(Encoding.ASCII.GetString(buf, 0, 4), version, reader.EntryIndexed);
        return reader.ReadStruct(0);
    }

    /// <summary>
    /// Reads with every offset checked against the buffer. Malformed files throw <see cref="InvalidDataException"/>;
    /// nesting is capped and every struct or field read costs one unit of a budget sized to what the file can hold,
    /// so self-referencing or shared struct indices cannot recurse forever or expand exponentially.
    /// </summary>
    sealed class Reader
    {
        const int MaxDepth = 256;
        readonly byte[] _b;
        readonly long _structs, _fields, _labels, _data, _indices, _lists;
        // Each struct and field entry takes 12 bytes, so a well-formed file never reads more than this many.
        int _budget;
        readonly bool _strict;

        /// <summary>A struct's place in the field index table is an entry number rather than a byte offset.</summary>
        public bool EntryIndexed { get; }

        public Reader(byte[] b, bool strict)
        {
            _b = b;
            _strict = strict;
            _structs = U(8);
            _fields = U(16);
            _labels = U(24);
            _data = U(32);
            _indices = U(40);
            _lists = U(48);
            _budget = b.Length / 12 + 1;
            if (strict)
            {
                Table("struct", _structs, U(12) * 12L);
                Table("field", _fields, U(20) * 12L);
                Table("label", _labels, U(28) * 16L);
                Table("field data", _data, U(36));
                Table("field index", _indices, U(44));
                Table("list index", _lists, U(52));
                if (U(12) == 0) throw new InvalidDataException("GFF: no root struct");
            }
            EntryIndexed = FieldIndexScore(entries: false, out bool whole) is var bytes && !whole && FieldIndexScore(entries: true, out _) > bytes;
        }

        void Table(string name, long offset, long size)
        {
            if (offset + size > _b.Length) throw new InvalidDataException($"GFF: the {name} table ({size} bytes at {offset}) runs past the end of the file");
        }

        /// <summary>
        /// How well one reading of the structs' field index offsets fits the file: the fields named, less one for each
        /// named again, or -1 when a struct points outside a table. Every field belongs to exactly one struct, so the
        /// right reading names each of them once (<paramref name="whole"/>) and the wrong one repeats and misses.
        /// </summary>
        int FieldIndexScore(bool entries, out bool whole)
        {
            whole = false;
            long structs = U(12), fields = U(20), indexBytes = U(44);
            if (_structs + structs * 12 > _b.Length || _fields + fields * 12 > _b.Length || _indices + indexBytes > _b.Length) return -1;
            var seen = new bool[fields];
            int named = 0, again = 0;
            void Name(uint field, ref bool bad)
            {
                if (field >= fields) bad = true;
                else if (seen[field]) again++;
                else { seen[field] = true; named++; }
            }
            bool outside = false;
            for (long i = 0; i < structs && !outside; i++)
            {
                var entry = _b.AsSpan((int)(_structs + i * 12), 12);
                long data = BinaryPrimitives.ReadUInt32LittleEndian(entry[4..]), count = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);
                if (count == 1) Name((uint)data, ref outside);
                else if (count > 1)
                {
                    long at = entries ? data * 4 : data;
                    if (at + count * 4 > indexBytes) return -1;
                    var list = _b.AsSpan((int)(_indices + at), (int)(count * 4));
                    for (int k = 0; k < list.Length && !outside; k += 4) Name(BinaryPrimitives.ReadUInt32LittleEndian(list[k..]), ref outside);
                }
            }
            if (outside) return -1;
            whole = named == fields && again == 0;
            return named - again;
        }

        ReadOnlySpan<byte> At(long o, long size)
        {
            if (o < 0 || size < 0 || o + size > _b.Length) throw new InvalidDataException($"GFF: {size} bytes at {o} out of range");
            return _b.AsSpan((int)o, (int)size);
        }

        uint U(long o) => BinaryPrimitives.ReadUInt32LittleEndian(At(o, 4));
        float F(long o) => BinaryPrimitives.ReadSingleLittleEndian(At(o, 4));
        string Str(long o, long size) => Bin.Text.GetString(At(o, size));

        void Spend()
        {
            if (--_budget < 0) throw new InvalidDataException("GFF: struct or field references repeat");
        }

        public GffStruct ReadStruct(uint index, int depth = 0)
        {
            if (depth > MaxDepth) throw new InvalidDataException("GFF: structs nested too deeply");
            Spend();
            long s = _structs + index * 12L;
            var result = new GffStruct(U(s));
            uint data = U(s + 4);
            uint count = U(s + 8);
            if (count == 1) ReadField(data, result, depth);
            else if (count > 1)
            {
                long list = _indices + (EntryIndexed ? data * 4L : data);
                At(list, count * 4L);
                for (uint i = 0; i < count; i++)
                    ReadField(U(list + i * 4L), result, depth);
            }
            return result;
        }

        void ReadField(uint index, GffStruct into, int depth)
        {
            Spend();
            long f = _fields + index * 12L;
            var type = (GffType)U(f);
            long labelAt = _labels + U(f + 4) * 16L;
            string label = labelAt <= int.MaxValue ? Bin.FixedString(_b, (int)labelAt, 16) : "";
            long raw = f + 8;
            var rawSpan = At(raw, 4);
            long off = _data + U(raw);
            object value = type switch
            {
                GffType.Byte => rawSpan[0],
                GffType.Char => (sbyte)rawSpan[0],
                GffType.Word => BinaryPrimitives.ReadUInt16LittleEndian(rawSpan),
                GffType.Short => BinaryPrimitives.ReadInt16LittleEndian(rawSpan),
                GffType.DWord => BinaryPrimitives.ReadUInt32LittleEndian(rawSpan),
                GffType.Int => BinaryPrimitives.ReadInt32LittleEndian(rawSpan),
                GffType.Float => BinaryPrimitives.ReadSingleLittleEndian(rawSpan),
                GffType.DWord64 => BinaryPrimitives.ReadUInt64LittleEndian(At(off, 8)),
                GffType.Int64 => BinaryPrimitives.ReadInt64LittleEndian(At(off, 8)),
                GffType.Double => BinaryPrimitives.ReadDoubleLittleEndian(At(off, 8)),
                GffType.ExoString => Str(off + 4, U(off)),
                GffType.ResRef => Str(off + 1, At(off, 1)[0]),
                GffType.LocString => ReadLoc(off),
                GffType.Void => At(off + 4, U(off)).ToArray(),
                GffType.Struct => ReadStruct(BinaryPrimitives.ReadUInt32LittleEndian(rawSpan), depth + 1),
                GffType.List => ReadList(_lists + BinaryPrimitives.ReadUInt32LittleEndian(rawSpan), depth + 1),
                GffType.Orientation => new Quaternion(F(off), F(off + 4), F(off + 8), F(off + 12)),
                GffType.Vector => new Vector3(F(off), F(off + 4), F(off + 8)),
                _ => _strict ? throw new InvalidDataException($"GFF: field \"{label}\" has unknown type {(uint)type}") : 0,
            };
            into.Fields.Add(new GffField(label, type, value));
        }

        LocString ReadLoc(long off)
        {
            var l = new LocString { StrRef = (int)U(off + 4) };
            uint n = U(off + 8);
            long p = off + 12;
            for (uint i = 0; i < n; i++)
            {
                int id = (int)U(p);
                uint len = U(p + 4);
                l.Strings[id] = Str(p + 8, len);
                p += 8 + len;
            }
            return l;
        }

        List<GffStruct> ReadList(long p, int depth)
        {
            uint n = U(p);
            At(p + 4, n * 4L);
            var list = new List<GffStruct>((int)n);
            for (uint i = 0; i < n; i++) list.Add(ReadStruct(U(p + 4 + i * 4L), depth));
            return list;
        }
    }

    public static byte[] Write(GffStruct root, string fileType)
    {
        var w = new Writer();
        w.AddStruct(root);
        return w.Build(fileType);
    }

    sealed class Writer
    {
        readonly List<(uint Type, uint Data, uint Count)> _structs = new();
        readonly List<(uint Type, uint Label, uint Data)> _fields = new();
        readonly List<string> _labels = new();
        readonly Dictionary<string, int> _labelIndex = new();
        readonly MemoryStream _data = new();
        readonly List<uint> _fieldIndices = new();
        readonly List<uint> _listIndices = new();

        public int AddStruct(GffStruct s)
        {
            int index = _structs.Count;
            _structs.Add(default);
            var fieldIdx = new List<uint>(s.Fields.Count);
            foreach (var f in s.Fields) fieldIdx.Add((uint)AddField(f));
            if (fieldIdx.Count == 1) _structs[index] = (s.StructType, fieldIdx[0], 1);
            else
            {
                uint offset = (uint)(_fieldIndices.Count * 4);
                _fieldIndices.AddRange(fieldIdx);
                _structs[index] = (s.StructType, fieldIdx.Count == 0 ? 0xFFFFFFFF : offset, (uint)fieldIdx.Count);
            }
            return index;
        }

        int Label(string label)
        {
            if (label.Length > 16) label = label[..16];
            if (!_labelIndex.TryGetValue(label, out int i))
            {
                i = _labels.Count;
                _labels.Add(label);
                _labelIndex[label] = i;
            }
            return i;
        }

        int AddField(GffField f)
        {
            int index = _fields.Count;
            _fields.Add(default);
            uint data = 0;
            switch (f.Type)
            {
                case GffType.Byte: data = Convert.ToByte(f.Value); break;
                case GffType.Char: data = (uint)(byte)Convert.ToSByte(f.Value); break;
                case GffType.Word: data = Convert.ToUInt16(f.Value); break;
                case GffType.Short: data = (uint)(ushort)Convert.ToInt16(f.Value); break;
                case GffType.DWord: data = Convert.ToUInt32(f.Value); break;
                case GffType.Int: data = (uint)Convert.ToInt32(f.Value); break;
                case GffType.Float: data = BitConverter.SingleToUInt32Bits(Convert.ToSingle(f.Value)); break;
                case GffType.DWord64: data = Data(b => b.Write(Convert.ToUInt64(f.Value))); break;
                case GffType.Int64: data = Data(b => b.Write(Convert.ToInt64(f.Value))); break;
                case GffType.Double: data = Data(b => b.Write(Convert.ToDouble(f.Value))); break;
                case GffType.ExoString:
                    data = Data(b => { var s = Text.Encode((string)f.Value); b.Write(s.Length); b.Write(s); });
                    break;
                case GffType.ResRef:
                    data = Data(b => { var s = Bin.Text.GetBytes((string)f.Value); int n = Math.Min(s.Length, 255); b.Write((byte)n); b.Write(s, 0, n); });
                    break;
                case GffType.LocString:
                    data = Data(b =>
                    {
                        var l = (LocString)f.Value;
                        var parts = l.Strings.Select(kv => (kv.Key, Bytes: Text.Encode(kv.Value))).ToList();
                        int size = 8 + parts.Sum(p => 8 + p.Bytes.Length);
                        b.Write(size);
                        b.Write(l.StrRef);
                        b.Write(parts.Count);
                        foreach (var p in parts) { b.Write(p.Key); b.Write(p.Bytes.Length); b.Write(p.Bytes); }
                    });
                    break;
                case GffType.Void:
                    data = Data(b => { var v = (byte[])f.Value; b.Write(v.Length); b.Write(v); });
                    break;
                case GffType.Orientation:
                    data = Data(b => { var q = (Quaternion)f.Value; b.Write(q.X); b.Write(q.Y); b.Write(q.Z); b.Write(q.W); });
                    break;
                case GffType.Vector:
                    data = Data(b => { var v = (Vector3)f.Value; b.Write(v.X); b.Write(v.Y); b.Write(v.Z); });
                    break;
                case GffType.Struct:
                    data = (uint)AddStruct((GffStruct)f.Value);
                    break;
                case GffType.List:
                {
                    var list = (List<GffStruct>)f.Value;
                    int start = _listIndices.Count;
                    data = (uint)(start * 4);
                    _listIndices.Add((uint)list.Count);
                    for (int i = 0; i < list.Count; i++) _listIndices.Add(0);
                    for (int i = 0; i < list.Count; i++) _listIndices[start + 1 + i] = (uint)AddStruct(list[i]);
                    break;
                }
            }
            _fields[index] = ((uint)f.Type, (uint)Label(f.Label), data);
            return index;
        }

        uint Data(Action<BinaryWriter> write)
        {
            uint offset = (uint)_data.Length;
            using var bw = new BinaryWriter(_data, Encoding.ASCII, leaveOpen: true);
            write(bw);
            return offset;
        }

        public byte[] Build(string fileType)
        {
            var ms = new MemoryStream();
            using var w = new BinaryWriter(ms);
            const int header = 56;
            int structOff = header;
            int fieldOff = structOff + _structs.Count * 12;
            int labelOff = fieldOff + _fields.Count * 12;
            int dataOff = labelOff + _labels.Count * 16;
            int indicesOff = dataOff + (int)_data.Length;
            int listOff = indicesOff + _fieldIndices.Count * 4;
            w.Write(Encoding.ASCII.GetBytes(fileType.PadRight(4)[..4]));
            w.Write(Encoding.ASCII.GetBytes("V3.2"));
            w.Write(structOff); w.Write(_structs.Count);
            w.Write(fieldOff); w.Write(_fields.Count);
            w.Write(labelOff); w.Write(_labels.Count);
            w.Write(dataOff); w.Write((int)_data.Length);
            w.Write(indicesOff); w.Write(_fieldIndices.Count * 4);
            w.Write(listOff); w.Write(_listIndices.Count * 4);
            foreach (var s in _structs) { w.Write(s.Type); w.Write(s.Data); w.Write(s.Count); }
            foreach (var f in _fields) { w.Write(f.Type); w.Write(f.Label); w.Write(f.Data); }
            foreach (var l in _labels)
            {
                var b = new byte[16];
                Encoding.ASCII.GetBytes(l, 0, Math.Min(16, l.Length), b, 0);
                w.Write(b);
            }
            w.Write(_data.ToArray());
            foreach (var i in _fieldIndices) w.Write(i);
            foreach (var i in _listIndices) w.Write(i);
            return ms.ToArray();
        }
    }
}
