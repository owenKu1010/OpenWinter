using System.Text;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public class BrowseTests
{
    static GffLocString Loc(string text, uint strRef = 0xFFFFFFFF, Encoding? encoding = null) =>
        new() { StrRef = strRef, Texts = text.Length == 0 ? new() : new() { new GffLocText { Id = 0, Raw = (encoding ?? Encoding.UTF8).GetBytes(text) } } };

    static byte[] Area(string name, uint width, uint height, uint strRef = 0xFFFFFFFF)
    {
        var doc = new GffDocument { FileType = "ARE " };
        doc.Root.Set("Name", GffType.LocString, Loc(name, strRef));
        doc.Root.Set("Width", GffType.Int, width);
        doc.Root.Set("Height", GffType.Int, height);
        doc.Root.Set("Tileset", GffType.ResRef, "ttr01"u8.ToArray());
        return doc.Serialize();
    }

    static string Module(params (string Name, ushort Type, byte[] Data)[] extra)
    {
        var ifo = new GffDocument { FileType = "IFO " };
        ifo.Root.Set("Mod_Name", GffType.LocString, Loc("测试模组"));
        ifo.Root.Set("Mod_Entry_Area", GffType.ResRef, "Town"u8.ToArray());
        var areas = new List<GffStruct>();
        foreach (var name in new[] { "town", "cave" })
        {
            var a = new GffStruct { Id = 6 };
            a.Set("Area_Name", GffType.ResRef, Encoding.ASCII.GetBytes(name));
            areas.Add(a);
        }
        ifo.Root.Set("Mod_Area_list", GffType.List, areas);
        var hak = new GffStruct { Id = 8 };
        hak.Set("Mod_Hak", GffType.String, "prc_core"u8.ToArray());
        ifo.Root.Set("Mod_HakList", GffType.List, new List<GffStruct> { hak });

        var erf = ErfArchive.FromBytes(Empty());
        erf.Add("module", ModuleIndex.Ifo, ifo.Serialize());
        erf.Add("cave", ModuleIndex.Are, Area("", 4, 6, strRef: 77));
        erf.Add("town", ModuleIndex.Are, Area("城镇", 8, 8));
        erf.Add("town", ModuleIndex.Git, new GffDocument { FileType = "GIT " }.Serialize());
        erf.Add("orphan", ModuleIndex.Are, Area("Orphan", 2, 2));
        foreach (var (name, type, data) in extra) erf.Add(name, type, data);
        var path = Path.Combine(Path.GetTempPath(), "ow-editor-tests", Guid.NewGuid().ToString("N") + ".mod");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var f = File.Create(path)) erf.WriteTo(f);
        return path;
    }

    static byte[] Empty()
    {
        var header = new byte[160];
        "MOD V1.0"u8.CopyTo(header);
        BitConverter.GetBytes(160u).CopyTo(header, 20); // description block
        BitConverter.GetBytes(160u).CopyTo(header, 24); // keys
        BitConverter.GetBytes(160u).CopyTo(header, 28); // resources
        return header;
    }

    [Fact]
    public void Index_lists_areas_in_module_order_then_unlisted_ones()
    {
        var path = Module(("broken", 2027, "UTC V3.2 not really a gff, only long enough to look like one......"u8.ToArray()));
        try
        {
            using var module = ModuleFile.Open(path);
            var index = ModuleIndex.Build(module, id => id == 77 ? "Cave of talk" : null);

            Assert.Equal("测试模组", index.Name);
            Assert.Equal("town", index.EntryArea);
            Assert.Equal(new[] { "prc_core" }, index.Haks);
            Assert.Equal(new[] { "town", "cave", "orphan" }, index.Areas.Select(a => a.ResRef));
            Assert.Equal(new[] { "城镇", "Cave of talk", "Orphan" }, index.Areas.Select(a => a.Name));
            Assert.Equal((8, 8, "ttr01"), (index.Areas[0].Width, index.Areas[0].Height, index.Areas[0].Tileset));
            Assert.NotNull(index.Areas[0].Git);
            Assert.Null(index.Areas[1].Git);
            Assert.Equal(new[] { "cave", "orphan", "town" }, index.ByType[ModuleIndex.Are].Select(i => i.Name));
            // Reading the index changes nothing.
            Assert.False(module.Changed);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Text_valid_as_both_chinese_code_pages_follows_the_module()
    {
        var path = Module();
        try
        {
            using var module = ModuleFile.Open(path);
            var gbk = Encoding.GetEncoding(936).GetBytes("中文");
            Assert.Equal(TextKind.GbkOrBig5, TextCodec.Detect(gbk));
            module.TextEncoding = TextKind.Gbk;
            Assert.Equal("中文", module.Text(gbk));
            module.TextEncoding = TextKind.Big5;
            Assert.NotEqual("中文", module.Text(gbk));
            // A string that says what it is does not follow the module.
            Assert.Equal("中文", module.Text("中文"u8.ToArray()));
            Assert.Equal("fallback", module.Text(Loc("", 5), _ => "fallback"));
            Assert.Equal("", module.Text((GffLocString?)null));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Values_read_as_their_type()
    {
        string Show(uint type, object value) => GffDescribe.Value(new GffField { Type = type, Value = value }, raw => Encoding.UTF8.GetString(raw));

        Assert.Equal("-1", Show(GffType.Int, 0xFFFFFFFFu));
        Assert.Equal("4294967295", Show(GffType.Dword, 0xFFFFFFFFu));
        Assert.Equal("-2", Show(GffType.Short, 0xFFFEu));
        Assert.Equal("-3", Show(GffType.Char, 0xFDu));
        Assert.Equal("1.5", Show(GffType.Float, BitConverter.SingleToUInt32Bits(1.5f)));
        Assert.Equal("-7", Show(GffType.Int64, unchecked((ulong)-7L)));
        Assert.Equal("0.25", Show(GffType.Double, BitConverter.DoubleToUInt64Bits(0.25)));
        Assert.Equal("门", Show(GffType.String, "门"u8.ToArray()));
        Assert.Equal("nw_door", Show(GffType.ResRef, "nw_door"u8.ToArray()));
        Assert.Equal("3 bytes", Show(GffType.Void, new byte[3]));
        Assert.Equal("名字  (#12)", Show(GffType.LocString, Loc("名字", 12)));
        Assert.Equal("#12", Show(GffType.LocString, Loc("", 12)));
        Assert.Equal("[2]", Show(GffType.List, new List<GffStruct> { new(), new() }));
        Assert.Equal("locstring", GffDescribe.TypeName(GffType.LocString));
        Assert.Equal("type 99", GffDescribe.TypeName(99));
    }
}
