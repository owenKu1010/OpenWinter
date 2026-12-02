using System.Buffers.Binary;
using System.Text;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public class TextCodecTests
{
    static readonly Encoding Gbk, Big5;

    static TextCodecTests()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Gbk = Encoding.GetEncoding(936);
        Big5 = Encoding.GetEncoding(950);
    }

    [Theory]
    [InlineData("“你好”")]
    [InlineData("等待——然后…")]
    [InlineData("阿尔·萨拉")]
    [InlineData("café")]
    public void Utf8_text_keeps_its_bytes(string text)
    {
        var raw = Encoding.UTF8.GetBytes(text);
        Assert.Equal(TextKind.Utf8, TextCodec.Detect(raw));
        Assert.Equal(text, TextCodec.Decode(raw, TextKind.Utf8));
        Assert.Equal(raw, TextCodec.Encode(text, TextKind.Utf8));
    }

    [Fact]
    public void Gbk_text_keeps_its_bytes()
    {
        const string text = "“欢迎来到无冬城”——守卫说…";
        var raw = Gbk.GetBytes(text);
        Assert.Contains(TextCodec.Detect(raw), new[] { TextKind.Gbk, TextKind.GbkOrBig5 });
        Assert.Equal(text, TextCodec.Decode(raw, TextKind.Gbk));
        Assert.Equal(raw, TextCodec.Encode(text, TextKind.Gbk));
    }

    [Fact]
    public void Big5_text_keeps_its_bytes()
    {
        const string text = "歡迎來到絕冬城，冒險者。";
        var raw = Big5.GetBytes(text);
        Assert.Equal(text, TextCodec.Decode(raw, TextKind.Big5));
        Assert.Equal(raw, TextCodec.Encode(text, TextKind.Big5));
    }

    [Fact]
    public void Western_text_is_told_from_chinese()
    {
        byte[] raw = [(byte)'c', (byte)'a', (byte)'f', 0xE9];
        Assert.Equal(TextKind.Western, TextCodec.Detect(raw));
        Assert.Equal("café", TextCodec.Decode(raw, TextKind.Western));
        Assert.Equal(raw, TextCodec.Encode("café", TextKind.Western));
    }

    [Fact]
    public void Colour_token_bytes_belong_to_no_encoding()
    {
        byte[] token = [(byte)'<', (byte)'c', 0xFF, 0x80, 0x01, (byte)'>'];
        byte[] ascii = [.. token, .. "Hi</c>"u8];
        Assert.Equal(TextKind.Ascii, TextCodec.Detect(ascii));

        byte[] raw = [.. token, .. Encoding.UTF8.GetBytes("你好"), .. "</c>"u8];
        Assert.Equal(TextKind.Utf8, TextCodec.Detect(raw));
        string text = TextCodec.Decode(raw, TextKind.Utf8);
        Assert.Equal("<cÿ\u0080\u0001>你好</c>", text);
        Assert.Equal(raw, TextCodec.Encode(text, TextKind.Utf8));

        byte[] gbk = [.. token, .. Gbk.GetBytes("你好"), .. "</c>"u8];
        Assert.Equal(gbk, TextCodec.Encode(TextCodec.Decode(gbk, TextKind.Gbk), TextKind.Gbk));
    }

    [Fact]
    public void Mixed_bytes_are_recognised_and_still_readable()
    {
        // A Windows-1252 quote, a UTF-8 character, a Windows-1252 quote: what the engine's writer used to produce.
        byte[] raw = [0x93, 0xE4, 0xBD, 0xA0, 0x94, (byte)' '];
        Assert.Equal(TextKind.Mixed, TextCodec.Detect(raw));
        Assert.Equal("“你” ", TextCodec.Decode(raw, TextKind.Mixed));
    }

    [Fact]
    public void A_character_the_encoding_lacks_is_refused_not_replaced()
    {
        Assert.False(TextCodec.CanEncode("你好", TextKind.Western));
        Assert.Throws<EncoderFallbackException>(() => TextCodec.Encode("你好", TextKind.Western));
        Assert.True(TextCodec.CanEncode("你好", TextKind.Gbk));
    }
}

public class GffDocumentTests
{
    static GffDocument Sample()
    {
        var doc = new GffDocument { FileType = "UTC " };
        doc.Root.Set("Zeta", GffType.Int, 7u);
        doc.Root.Set("Tag", GffType.String, Encoding.GetEncoding(936).GetBytes("“守卫”"));
        doc.Root.Set("TemplateResRef", GffType.ResRef, "NW_Guard"u8.ToArray());
        doc.Root.Set("Big", GffType.Dword64, 0x1122334455667788ul);
        doc.Root.Set("X_Unknown", GffType.Void, new byte[] { 1, 2, 3 });
        var name = new GffLocString { StrRef = 123 };
        name.Texts.Add(new GffLocText { Id = 6, Raw = Encoding.UTF8.GetBytes("“你好”") });
        name.Texts.Add(new GffLocText { Id = 0, Raw = "Guard"u8.ToArray() });
        doc.Root.Set("FirstName", GffType.LocString, name);
        var list = new List<GffStruct>();
        for (uint i = 0; i < 3; i++)
        {
            var s = new GffStruct { Id = i };
            s.Set("A", GffType.Word, i);
            s.Set("B", GffType.Float, 0x3F800000u);
            list.Add(s);
        }
        doc.Root.Set("ItemList", GffType.List, list);
        var inner = new GffStruct { Id = 9 };
        inner.Set("Only", GffType.Byte, 1u);
        doc.Root.Set("Inner", GffType.Struct, inner);
        return doc;
    }

    static GffStruct Fresh(byte[] bytes) => GffDocument.Load(bytes).Root;

    [Fact]
    public void Rewrite_reads_back_as_the_same_tree()
    {
        var doc = Sample();
        var bytes = doc.Serialize();
        var back = GffDocument.Load(bytes);
        Assert.Equal("UTC ", back.FileType);
        Assert.True(GffDocument.DeepEquals(doc.Root, back.Root));
        Assert.Equal(bytes, back.Serialize());
        Assert.Equal(new[] { "Zeta", "Tag", "TemplateResRef", "Big", "X_Unknown", "FirstName", "ItemList", "Inner" }, back.Root.Fields.Select(f => f.Label));
        var name = (GffLocString)back.Root.Find("FirstName")!.Value;
        Assert.Equal(new uint[] { 6, 0 }, name.Texts.Select(t => t.Id));
    }

    [Fact]
    public void An_unchanged_document_gives_back_the_file_it_was_loaded_from()
    {
        // Unreferenced trailing bytes: a layout the writer would never produce.
        byte[] odd = [.. Sample().Serialize(), 0xDE, 0xAD, 0xBE, 0xEF];
        var doc = GffDocument.Load(odd);
        Assert.False(doc.IsModified());
        Assert.Same(odd, doc.ToBytes());
    }

    [Fact]
    public void Changing_one_field_leaves_every_other_field_as_stored()
    {
        var original = Sample().Serialize();
        var doc = GffDocument.Load(original);
        doc.Root.Set("Zeta", GffType.Int, 8u);
        Assert.True(doc.IsModified());
        var saved = doc.ToBytes();
        Assert.NotEqual(original, saved);

        var expect = Fresh(original);
        expect.Find("Zeta")!.Value = 8u;
        Assert.True(GffDocument.DeepEquals(expect, Fresh(saved)));
        Assert.Equal(Encoding.GetEncoding(936).GetBytes("“守卫”"), Fresh(saved).GetRaw("Tag"));
        Assert.Equal("NW_Guard"u8.ToArray(), Fresh(saved).GetRaw("TemplateResRef"));
    }

    [Fact]
    public void Undoing_a_change_makes_the_document_unmodified_again()
    {
        var original = Sample().Serialize();
        var doc = GffDocument.Load(original);
        doc.Root.Set("Zeta", GffType.Int, 8u);
        doc.Root.Set("Zeta", GffType.Int, 7u);
        Assert.Same(original, doc.ToBytes());
    }

    [Fact]
    public void Field_indices_stored_as_positions_are_read()
    {
        var bytes = Sample().Serialize();
        int structs = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8)), count = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12));
        for (int i = 0; i < count; i++)
        {
            var entry = bytes.AsSpan(structs + i * 12, 12);
            if (BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]) > 1)
                BinaryPrimitives.WriteUInt32LittleEndian(entry[4..], BinaryPrimitives.ReadUInt32LittleEndian(entry[4..]) / 4);
        }
        var doc = GffDocument.Load(bytes);
        Assert.True(doc.PackedFieldIndices);
        Assert.True(GffDocument.DeepEquals(Sample().Root, doc.Root));
        Assert.Same(bytes, doc.ToBytes());
        Assert.False(GffDocument.Load(doc.Serialize()).PackedFieldIndices);
    }

    [Fact]
    public void A_localized_string_with_a_misstated_size_is_read_by_its_count()
    {
        var doc = new GffDocument { FileType = "IFO " };
        var name = new GffLocString();
        name.Texts.Add(new GffLocText { Id = 0, Raw = Encoding.UTF8.GetBytes("暗影领主") });
        doc.Root.Set("Mod_Name", GffType.LocString, name);
        doc.Root.Set("Mod_Tag", GffType.String, "tag"u8.ToArray());
        var bytes = doc.Serialize();
        int data = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(32));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(data), BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(data)) + 4);

        var odd = GffDocument.Load(bytes);
        Assert.Equal(1, odd.LocSizeMismatches);
        Assert.True(GffDocument.DeepEquals(doc.Root, odd.Root));
        Assert.Same(bytes, odd.ToBytes());
        Assert.Equal(0, GffDocument.Load(odd.Serialize()).LocSizeMismatches);
    }

    [Fact]
    public void A_file_that_cannot_be_read_faithfully_is_refused()
    {
        var good = Sample().Serialize();
        Assert.Throws<GffFormatException>(() => GffDocument.Load(good[..40]));
        Assert.Throws<GffFormatException>(() => GffDocument.Load(good[..(good.Length - 30)]));

        var version = (byte[])good.Clone();
        version[7] = (byte)'3';
        Assert.Throws<GffFormatException>(() => GffDocument.Load(version));

        var type = (byte[])good.Clone();
        int fields = (int)BinaryPrimitives.ReadUInt32LittleEndian(type.AsSpan(16));
        BinaryPrimitives.WriteUInt32LittleEndian(type.AsSpan(fields), 99);
        Assert.Throws<GffFormatException>(() => GffDocument.Load(type));
    }

    [Fact]
    public void Structs_that_contain_themselves_are_refused()
    {
        var doc = new GffDocument();
        doc.Root.Set("Self", GffType.Struct, new GffStruct());
        var bytes = doc.Serialize();
        int fields = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(16));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(fields + 8), 0);
        Assert.Throws<GffFormatException>(() => GffDocument.Load(bytes));
    }
}

public class ErfArchiveTests
{
    /// <summary>Builds an archive by hand, with the data stored in reverse order and a gap before it.</summary>
    internal static byte[] Build(params (string Name, ushort Type, byte[] Data)[] items)
    {
        const int header = 160, keySize = 24;
        byte[] loc = [0, 0, 0, 0, 3, 0, 0, 0, (byte)'a', (byte)'b', (byte)'c'];
        int offKey = header + loc.Length, offRes = offKey + items.Length * keySize, offData = offRes + items.Length * 8 + 5;
        var buf = new byte[offData + items.Sum(i => i.Data.Length)];
        "MOD V1.0"u8.CopyTo(buf);
        void Put(int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(at), v);
        Put(8, 1); Put(12, loc.Length); Put(16, items.Length); Put(20, header); Put(24, offKey); Put(28, offRes);
        Put(32, 105); Put(36, 200); Put(40, -1);
        buf[100] = 0x5A;
        loc.CopyTo(buf, header);
        int at = buf.Length;
        for (int i = 0; i < items.Length; i++)
        {
            Encoding.Latin1.GetBytes(items[i].Name).CopyTo(buf, offKey + i * keySize);
            Put(offKey + i * keySize + 16, i);
            BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(offKey + i * keySize + 20), items[i].Type);
            at -= items[i].Data.Length;
            items[i].Data.CopyTo(buf, at);
            Put(offRes + i * 8, at);
            Put(offRes + i * 8 + 4, items[i].Data.Length);
        }
        return buf;
    }

    static byte[] Write(ErfArchive erf, bool rebuild = false)
    {
        var ms = new MemoryStream();
        erf.WriteTo(ms, rebuild);
        return ms.ToArray();
    }

    [Fact]
    public void An_unchanged_archive_is_copied_exactly()
    {
        var bytes = Build(("MyArea", 2012, [1, 2, 3]), ("module", 2014, [4, 5]));
        using var erf = ErfArchive.FromBytes(bytes);
        Assert.False(erf.Changed);
        Assert.Equal(bytes, Write(erf));
        Assert.NotEqual(bytes, Write(erf, rebuild: true));
    }

    [Fact]
    public void Replacing_one_resource_keeps_names_header_and_the_rest()
    {
        var bytes = Build(("MyArea", 2012, [1, 2, 3]), ("module", 2014, [4, 5]), ("Start_Script", 2009, [6]));
        using var erf = ErfArchive.FromBytes(bytes);
        Assert.Equal("MyArea", erf.Items[0].Name);
        Assert.Same(erf.Items[0], erf.Find("myarea", 2012));
        erf.Replace(erf.Find("MODULE", 2014)!, [9, 9, 9, 9]);
        Assert.True(erf.Changed);

        var saved = Write(erf);
        using var back = ErfArchive.FromBytes(saved);
        Assert.Equal(new[] { "MyArea", "module", "Start_Script" }, back.Items.Select(i => i.Name));
        Assert.Equal(new byte[] { 1, 2, 3 }, back.Read(back.Items[0]));
        Assert.Equal(new byte[] { 9, 9, 9, 9 }, back.Read(back.Items[1]));
        Assert.Equal(new byte[] { 6 }, back.Read(back.Items[2]));
        Assert.Equal(bytes.AsSpan(32, 128).ToArray(), saved.AsSpan(32, 128).ToArray());
        Assert.Equal(bytes.AsSpan(160, 11).ToArray(), saved.AsSpan(160, 11).ToArray());
    }

    [Fact]
    public void Resources_can_be_added_and_removed()
    {
        using var erf = ErfArchive.FromBytes(Build(("a", 2012, [1]), ("b", 2012, [2])));
        erf.Remove(erf.Items[0]);
        erf.Add("New_One", 2023, [7, 7]);
        Assert.Throws<ArgumentException>(() => erf.Add("new_one", 2023, []));
        Assert.Throws<ArgumentException>(() => erf.Add("a_name_longer_than_sixteen", 2023, []));
        using var back = ErfArchive.FromBytes(Write(erf));
        Assert.Equal(new[] { "b", "New_One" }, back.Items.Select(i => i.Name));
        Assert.Equal(new byte[] { 7, 7 }, back.Read(back.Items[1]));
    }

    [Fact]
    public void An_archive_that_cannot_be_read_faithfully_is_refused()
    {
        var good = Build(("a", 2012, [1, 2, 3]));
        Assert.Throws<ErfFormatException>(() => ErfArchive.FromBytes(good[..100]));
        var version = (byte[])good.Clone();
        version[5] = (byte)'2';
        Assert.Throws<ErfFormatException>(() => ErfArchive.FromBytes(version));
        var size = (byte[])good.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(size.AsSpan(160 + 11 + 24 + 4), 5000);
        Assert.Throws<ErfFormatException>(() => ErfArchive.FromBytes(size));
    }
}

public sealed class SafeSaveTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("ow-editor-tests").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    string Make(string name, byte[] content)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, content);
        return path;
    }

    [Fact]
    public void Save_replaces_the_file_and_keeps_a_backup()
    {
        string path = Make("a.mod", [1, 2, 3]);
        var result = SafeSave.Save(path, FileStamp.Of(path), s => s.Write([4, 5]));
        Assert.Equal(new byte[] { 4, 5 }, File.ReadAllBytes(path));
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(result.Backup!));
        Assert.True(result.Stamp.StillMatches(path));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Fact]
    public void Save_refuses_when_another_program_changed_the_file()
    {
        string path = Make("a.mod", [1, 2, 3]);
        var stamp = FileStamp.Of(path);
        File.WriteAllBytes(path, [7, 7, 7, 7]);
        Assert.Throws<SaveException>(() => SafeSave.Save(path, stamp, s => s.Write([4, 5])));
        Assert.Equal(new byte[] { 7, 7, 7, 7 }, File.ReadAllBytes(path));
    }

    [Fact]
    public void Save_refuses_when_the_file_is_in_use()
    {
        string path = Make("a.mod", [1, 2, 3]);
        var stamp = FileStamp.Of(path);
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Throws<SaveException>(() => SafeSave.Save(path, stamp, s => s.Write([4, 5])));
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(path));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Fact]
    public void A_failed_check_leaves_the_file_alone_and_keeps_the_attempt()
    {
        string path = Make("a.mod", [1, 2, 3]);
        var e = Assert.Throws<SaveException>(() => SafeSave.Save(path, FileStamp.Of(path), s => s.Write([4, 5]), _ => throw new InvalidDataException("bad")));
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(path));
        Assert.Equal(new byte[] { 4, 5 }, File.ReadAllBytes(e.Leftover!));
        Assert.False(Directory.Exists(path + ".bak"));
    }

    [Fact]
    public void A_failed_write_leaves_nothing_behind()
    {
        string path = Make("a.mod", [1, 2, 3]);
        Assert.Throws<SaveException>(() => SafeSave.Save(path, null, _ => throw new IOException("disk")));
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(path));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Fact]
    public void Only_the_newest_backups_are_kept()
    {
        string path = Make("a.mod", [0]);
        for (byte i = 1; i <= 5; i++) SafeSave.Save(path, null, s => s.WriteByte(i), keepBackups: 3);
        var kept = Directory.GetFiles(path + ".bak").OrderBy(f => f, StringComparer.Ordinal).Select(f => File.ReadAllBytes(f)[0]);
        Assert.Equal(new byte[] { 2, 3, 4 }, kept);
    }

    [Fact]
    public void A_module_saves_only_what_was_edited()
    {
        var utc = new GffDocument { FileType = "UTC " };
        utc.Root.Set("Tag", GffType.String, "guard"u8.ToArray());
        utc.Root.Set("Comment", GffType.String, Encoding.GetEncoding(936).GetBytes("“守卫”"));
        byte[] script = [0x93, (byte)'x', 0x94];
        string path = Make("m.mod", ErfArchiveTests.Build(("Guard", 2027, utc.Serialize()), ("Script", 2009, script)));
        var before = File.ReadAllBytes(path);

        SaveResult result;
        using (var module = ModuleFile.Open(path))
        {
            Assert.False(module.Changed);
            var doc = module.Gff(module.Archive.Find("guard", 2027)!);
            doc.Root.Set("Tag", GffType.String, TextCodec.Encode("守卫长", TextKind.Gbk));
            Assert.True(module.Changed);
            Assert.Single(module.ChangedItems());
            result = module.Save();
            Assert.False(module.Changed);
            Assert.Equal("Guard", module.Archive.Items[0].Name);
        }

        Assert.Equal(before, File.ReadAllBytes(result.Backup!));
        using var back = ModuleFile.Open(path);
        Assert.Equal(script, back.Archive.Read(back.Archive.Find("script", 2009)!));
        var saved = back.Gff(back.Archive.Items[0]).Root;
        Assert.Equal("守卫长", TextCodec.Decode(saved.GetRaw("Tag")!, TextKind.Gbk));
        Assert.Equal(Encoding.GetEncoding(936).GetBytes("“守卫”"), saved.GetRaw("Comment"));
    }
}
