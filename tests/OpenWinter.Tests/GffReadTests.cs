using System.Buffers.Binary;
using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using Xunit;

/// <summary>Gff.Read on files whose structs index their fields by entry number, and Gff.ReadStrict.</summary>
public class GffReadTests
{
    static uint U(byte[] b, int at) => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at));
    static void Put(byte[] b, int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at), v);

    static GffStruct Sample()
    {
        var root = new GffStruct(0xFFFFFFFF).SetString("Name", "中文“引号”").SetInt("Count", 3).SetResRef("Script", "x2_mod_def_load")
            .SetLocString("Desc", new LocString("第一章")).SetFloat("Scale", 1.5f);
        var list = new List<GffStruct>();
        for (int i = 0; i < 4; i++)
            list.Add(new GffStruct((uint)i).SetInt("Id", i).SetString("Tag", "area" + i)
                .SetStruct("Inner", new GffStruct(7).SetByte("A", i).SetWord("B", i * 2).SetString("C", "c")));
        list.Add(new GffStruct(9).SetInt("Only", 1));        // one field: its index is the field itself, in either layout
        list.Add(new GffStruct(10));
        return root.SetList("Areas", list);
    }

    /// <summary>The same file with every struct's field index offset written as an entry number.</summary>
    static byte[] EntryIndexed(byte[] standard)
    {
        var b = (byte[])standard.Clone();
        int structs = (int)U(b, 8);
        for (int i = 0; i < U(b, 12); i++)
            if (U(b, structs + i * 12 + 8) > 1) Put(b, structs + i * 12 + 4, U(b, structs + i * 12 + 4) / 4);
        return b;
    }

    static string Dump(GffStruct s)
    {
        var o = new StringBuilder().Append('{').Append(s.StructType);
        foreach (var f in s.Fields)
        {
            o.Append(' ').Append(f.Label).Append(':').Append(f.Type).Append('=');
            switch (f.Value)
            {
                case GffStruct inner: o.Append(Dump(inner)); break;
                case List<GffStruct> list: foreach (var e in list) o.Append(Dump(e)); break;
                case LocString l: o.Append(l.StrRef).Append('/').AppendJoin(',', l.Strings.Select(kv => kv.Key + "=" + kv.Value)); break;
                case byte[] bytes: o.Append(Convert.ToHexString(bytes)); break;
                default: o.Append(f.Value); break;
            }
        }
        return o.Append('}').ToString();
    }

    [Fact]
    public void EntryIndexedFileReadsLikeTheStandardOne()
    {
        var standard = Gff.Write(Sample(), "IFO ");
        var packed = EntryIndexed(standard);
        Assert.NotEqual(standard, packed);
        Assert.Equal(Dump(Gff.Read(standard)), Dump(Gff.Read(packed, out var type)));
        Assert.Equal("IFO ", type);
        Assert.Equal(Dump(Sample()), Dump(Gff.Read(packed)));
    }

    [Fact]
    public void StrictTellsWhichLayoutItRead()
    {
        var standard = Gff.Write(Sample(), "IFO ");
        Gff.ReadStrict(standard, out var info);
        Assert.Equal(new GffInfo("IFO ", "V3.2", false), info);
        var root = Gff.ReadStrict(EntryIndexed(standard), out info);
        Assert.True(info.EntryIndexed);
        Assert.Equal(Dump(Sample()), Dump(root));
    }

    [Fact]
    public void WritingAnEntryIndexedFileBackMakesItStandard()
    {
        var packed = EntryIndexed(Gff.Write(Sample(), "IFO "));
        Gff.ReadStrict(Gff.Write(Gff.Read(packed), "IFO "), out var info);
        Assert.False(info.EntryIndexed);
    }

    [Fact]
    public void OneStructWithFieldsReadsTheSameEitherWay()
    {
        // The root's fields start at offset 0, which is entry 0 too.
        var bytes = Gff.Write(new GffStruct(0xFFFFFFFF).SetInt("A", 1).SetInt("B", 2).SetString("C", "x"), "UTC ");
        Assert.Equal(bytes, EntryIndexed(bytes));
        Gff.ReadStrict(bytes, out var info);
        Assert.False(info.EntryIndexed);
    }

    [Fact]
    public void ShortFileIsEmptyWhenLenientAndRefusedWhenStrict()
    {
        Assert.Empty(Gff.Read(new byte[20]).Fields);
        Assert.Contains("56", Assert.Throws<InvalidDataException>(() => Gff.ReadStrict(new byte[20])).Message);
    }

    [Fact]
    public void StrictRefusesAnotherVersion()
    {
        var b = Gff.Write(Sample(), "IFO ");
        b[7] = (byte)'1';
        Assert.Equal(Dump(Sample()), Dump(Gff.Read(b)));
        Assert.Contains("V3.1", Assert.Throws<InvalidDataException>(() => Gff.ReadStrict(b)).Message);
    }

    [Theory]
    [InlineData(12, "struct")]
    [InlineData(20, "field")]
    [InlineData(28, "label")]
    [InlineData(36, "field data")]
    [InlineData(44, "field index")]
    [InlineData(52, "list index")]
    public void StrictRefusesATableThatRunsPastTheFile(int countAt, string name)
    {
        var b = Gff.Write(Sample(), "IFO ");
        Put(b, countAt, 0x00FFFFFF);
        Assert.Contains("the " + name + " table", Assert.Throws<InvalidDataException>(() => Gff.ReadStrict(b)).Message);
    }

    [Fact]
    public void StrictRefusesAFileWithoutARootStruct()
    {
        var b = Gff.Write(new GffStruct(0xFFFFFFFF), "IFO ");
        Put(b, 12, 0);
        Assert.Contains("root", Assert.Throws<InvalidDataException>(() => Gff.ReadStrict(b)).Message);
    }

    [Fact]
    public void UnknownFieldTypeIsZeroWhenLenientAndRefusedWhenStrict()
    {
        var b = Gff.Write(new GffStruct(0xFFFFFFFF).SetInt("Odd", 5).SetInt("Fine", 6), "IFO ");
        Put(b, (int)U(b, 16), 99);      // the first field's type
        var root = Gff.Read(b);
        Assert.Equal(0, root["Odd"]);
        Assert.Equal(6, root.GetInt("Fine"));
        var e = Assert.Throws<InvalidDataException>(() => Gff.ReadStrict(b));
        Assert.Contains("Odd", e.Message);
        Assert.Contains("99", e.Message);
    }

    /// <summary>The published modules this was written for, when they are installed: module.ifo is entry-indexed, the rest is not.</summary>
    [Fact]
    public void ShadowlordsModulesOpen()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Neverwinter Nights", "modules");
        if (!Directory.Exists(folder)) return;
        foreach (var path in Directory.GetFiles(folder, "Shadowlords *.mod"))
        {
            using var module = new ErfSource(path);
            int read = 0;
            foreach (var key in module.Keys)
            {
                var bytes = module.Read(key)!;
                if (bytes.Length < 56 || Encoding.ASCII.GetString(bytes, 4, 4) != "V3.2") continue;
                Gff.ReadStrict(bytes, out var info);
                Assert.Equal(key.Type == ResType.Ifo, info.EntryIndexed);
                read++;
            }
            Assert.True(read > 100, path);
            var ifo = Gff.Read(module.Read(ResKey.Of("module", ResType.Ifo))!);
            Assert.NotEmpty(ifo.GetList("Mod_Area_list"));
            Assert.NotEmpty(ifo.GetString("Mod_Entry_Area"));
        }
    }
}
