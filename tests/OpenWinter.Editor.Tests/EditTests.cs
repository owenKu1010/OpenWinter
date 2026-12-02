using System.Text;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public class EditTests
{
    static readonly Func<byte[], string> Utf8 = raw => Encoding.UTF8.GetString(raw);

    static GffField Field(uint type, object value) => new() { LabelRaw = "F"u8.ToArray(), Type = type, Value = value };

    static uint Bits(float f) => BitConverter.SingleToUInt32Bits(f);

    [Fact]
    public void Numbers_parse_into_their_type_and_refuse_what_does_not_fit()
    {
        Assert.Equal(200u, FieldEdit.Parse(Field(GffType.Byte, 1u), "200", TextKind.Utf8, Utf8));
        Assert.Equal(0xFDu, FieldEdit.Parse(Field(GffType.Char, 0u), "-3", TextKind.Utf8, Utf8));
        Assert.Equal(0xFFFEu, FieldEdit.Parse(Field(GffType.Short, 0u), "-2", TextKind.Utf8, Utf8));
        Assert.Equal(0xFFFFFFFFu, FieldEdit.Parse(Field(GffType.Int, 0u), "-1", TextKind.Utf8, Utf8));
        Assert.Equal(4000000000u, FieldEdit.Parse(Field(GffType.Dword, 0u), " 4000000000 ", TextKind.Utf8, Utf8));
        Assert.Equal(Bits(1.5f), FieldEdit.Parse(Field(GffType.Float, 0u), "1.5", TextKind.Utf8, Utf8));
        Assert.Equal(unchecked((ulong)-7L), FieldEdit.Parse(Field(GffType.Int64, 0ul), "-7", TextKind.Utf8, Utf8));
        Assert.Equal(BitConverter.DoubleToUInt64Bits(0.25), FieldEdit.Parse(Field(GffType.Double, 0ul), "0.25", TextKind.Utf8, Utf8));

        Assert.Throws<FieldEditException>(() => FieldEdit.Parse(Field(GffType.Byte, 1u), "256", TextKind.Utf8, Utf8));
        Assert.Throws<FieldEditException>(() => FieldEdit.Parse(Field(GffType.Word, 1u), "-1", TextKind.Utf8, Utf8));
        Assert.Throws<FieldEditException>(() => FieldEdit.Parse(Field(GffType.Int, 1u), "twelve", TextKind.Utf8, Utf8));
        Assert.Throws<FieldEditException>(() => FieldEdit.Parse(Field(GffType.Float, 1u), "NaN", TextKind.Utf8, Utf8));
        Assert.Throws<FieldEditException>(() => FieldEdit.Parse(Field(GffType.Void, new byte[2]), "x", TextKind.Utf8, Utf8));
    }

    [Fact]
    public void Typing_what_is_already_there_changes_nothing()
    {
        Assert.Null(FieldEdit.Parse(Field(GffType.Int, 5u), "5", TextKind.Utf8, Utf8));
        Assert.Null(FieldEdit.Parse(Field(GffType.Float, Bits(1.5f)), "1.50", TextKind.Utf8, Utf8));
        Assert.Null(FieldEdit.Parse(Field(GffType.ResRef, "nw_door"u8.ToArray()), "nw_door", TextKind.Utf8, Utf8));
        // The stored bytes are GBK; the module writes UTF-8. Unchanged text must not be re-encoded.
        var gbk = Encoding.GetEncoding(936).GetBytes("城门");
        Assert.Null(FieldEdit.Parse(Field(GffType.String, gbk), "城门", TextKind.Utf8, raw => Encoding.GetEncoding(936).GetString(raw)));
    }

    [Fact]
    public void Text_is_written_whole_in_the_chosen_encoding()
    {
        var value = FieldEdit.Parse(Field(GffType.String, "old"u8.ToArray()), "城门", TextKind.Gbk, Utf8);
        Assert.Equal(Encoding.GetEncoding(936).GetBytes("城门"), Assert.IsType<byte[]>(value));
        Assert.Throws<EncoderFallbackException>(() => FieldEdit.Parse(Field(GffType.String, "old"u8.ToArray()), "城门", TextKind.Western, Utf8));
    }

    [Fact]
    public void Resource_names_are_short_and_plain()
    {
        Assert.Equal("gate_01"u8.ToArray(), Assert.IsType<byte[]>(FieldEdit.Parse(Field(GffType.ResRef, Array.Empty<byte>()), " gate_01 ", TextKind.Utf8, Utf8)));
        Assert.Throws<FieldEditException>(() => FieldEdit.Parse(Field(GffType.ResRef, Array.Empty<byte>()), "seventeen_letters", TextKind.Utf8, Utf8));
        Assert.Throws<FieldEditException>(() => FieldEdit.Parse(Field(GffType.ResRef, Array.Empty<byte>()), "城门", TextKind.Utf8, Utf8));
        Assert.Throws<FieldEditException>(() => FieldEdit.Parse(Field(GffType.ResRef, Array.Empty<byte>()), "two words", TextKind.Utf8, Utf8));
    }

    [Fact]
    public void A_localized_text_changes_one_language_and_keeps_the_rest()
    {
        var korean = new GffLocText { Id = 8, Raw = [0xB0, 0xA1] };
        var loc = new GffLocString { StrRef = 12, Texts = { new GffLocText { Id = 0, Raw = "Gate"u8.ToArray() }, korean } };

        Assert.Null(FieldEdit.WithText(loc, 0, "Gate", TextKind.Utf8, Utf8));
        Assert.Null(FieldEdit.WithText(loc, 4, "", TextKind.Utf8, Utf8));

        var changed = FieldEdit.WithText(loc, 0, "城门", TextKind.Utf8, Utf8)!;
        Assert.Equal(12u, changed.StrRef);
        Assert.Equal("城门"u8.ToArray(), changed.Texts[0].Raw);
        Assert.Same(korean, changed.Texts[1]);
        Assert.Equal("Gate"u8.ToArray(), loc.Texts[0].Raw); // the old value is untouched, for undo

        var added = FieldEdit.WithText(loc, 4, "Tor", TextKind.Utf8, Utf8)!;
        Assert.Equal(new uint[] { 0, 8, 4 }, added.Texts.Select(t => t.Id));

        var removed = FieldEdit.WithText(loc, 0, "", TextKind.Utf8, Utf8)!;
        Assert.Same(korean, Assert.Single(removed.Texts));

        Assert.Null(FieldEdit.WithStrRef(loc, "12"));
        Assert.Equal(0xFFFFFFFFu, FieldEdit.WithStrRef(loc, "")!.StrRef);
        Assert.Equal(0xFFFFFFFFu, FieldEdit.WithStrRef(loc, "-1")!.StrRef);
        Assert.Equal(40u, FieldEdit.WithStrRef(loc, "40")!.StrRef);
        Assert.Throws<FieldEditException>(() => FieldEdit.WithStrRef(loc, "forty"));
    }

    static GffStruct Placed(string x, string y, string z, float px, float py, float pz, string tag)
    {
        var s = new GffStruct();
        s.Set(x, GffType.Float, Bits(px));
        s.Set(y, GffType.Float, Bits(py));
        s.Set(z, GffType.Float, Bits(pz));
        s.Set("Tag", GffType.String, Encoding.ASCII.GetBytes(tag));
        return s;
    }

    [Fact]
    public void Area_objects_are_read_from_their_lists_and_follow_edits()
    {
        var git = new GffDocument { FileType = "GIT " };
        var trigger = Placed("XPosition", "YPosition", "ZPosition", 10, 20, 1, "TR");
        var corner = new GffStruct { Id = 3 };
        corner.Set("PointX", GffType.Float, Bits(2));
        corner.Set("PointY", GffType.Float, Bits(-3));
        corner.Set("PointZ", GffType.Float, Bits(0.5f));
        trigger.Set("Geometry", GffType.List, new List<GffStruct> { corner });
        var door = Placed("X", "Y", "Z", 5, 6, 7, "DOOR");
        git.Root.Set("Door List", GffType.List, new List<GffStruct> { door });
        git.Root.Set("TriggerList", GffType.List, new List<GffStruct> { trigger });
        git.Root.Set("WaypointList", GffType.List, new List<GffStruct> { Placed("XPosition", "YPosition", "ZPosition", 1, 2, 3, "WP_A"), Placed("XPosition", "YPosition", "ZPosition", 4, 5, 6, "WP_B") });

        var objects = AreaObjects.Read(git);
        Assert.Equal(new[] { AreaObjectKind.Door, AreaObjectKind.Trigger, AreaObjectKind.Waypoint, AreaObjectKind.Waypoint }, objects.Select(o => o.Kind));
        Assert.Equal((5f, 6f, 7f, "DOOR"), (objects[0].X, objects[0].Y, objects[0].Z, objects[0].Tag));
        Assert.Equal((12f, 17f, 1.5f), Assert.Single(objects[1].Outline()));
        Assert.Empty(objects[0].Outline());
        Assert.Equal(1, objects[3].Index);

        var history = new CommandStack();
        history.Do(new SetFieldCommand(door, objects[0].XLabel, GffType.Float, Bits(9), "X"));
        Assert.Equal(9f, objects[0].X);
        history.Undo();
        Assert.Equal(5f, objects[0].X);
    }

    [Fact]
    public void Edit_history_still_works_after_a_save()
    {
        string path = Path.Combine(Path.GetTempPath(), "ow-editor-tests", Guid.NewGuid().ToString("N") + ".mod");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            var header = new byte[160];
            "MOD V1.0"u8.CopyTo(header);
            foreach (int at in new[] { 20, 24, 28 }) BitConverter.GetBytes(160u).CopyTo(header, at);
            var erf = ErfArchive.FromBytes(header);
            var are = new GffDocument { FileType = "ARE " };
            are.Root.Set("Tag", GffType.String, "Old"u8.ToArray());
            erf.Add("town", 2012, are.Serialize());
            erf.Add("other", 2012, are.Serialize());
            using (var f = File.Create(path)) erf.WriteTo(f);

            using var module = ModuleFile.Open(path);
            var doc = module.Gff(module.Archive.Find("town", 2012)!);
            var history = new CommandStack();
            history.Do(new SetFieldCommand(doc.Root, "Tag", GffType.String, "New"u8.ToArray(), "Tag"));
            Assert.True(module.Changed);

            module.Save(keepBackups: 1);
            Assert.False(module.Changed);
            Assert.Same(doc, module.Gff(module.Archive.Find("town", 2012)!));
            Assert.Equal("New"u8.ToArray(), GffDocument.Load(module.Archive.Read(module.Archive.Find("town", 2012)!)).Root.GetRaw("Tag"));

            // Undo after the save reaches the same tree, and the module is unsaved again.
            history.Undo();
            Assert.True(module.Changed);
            Assert.Equal(new[] { "town" }, module.ChangedItems().Select(i => i.Name));
            module.Save(keepBackups: 1);
            Assert.Equal("Old"u8.ToArray(), GffDocument.Load(module.Archive.Read(module.Archive.Find("town", 2012)!)).Root.GetRaw("Tag"));
        }
        finally
        {
            File.Delete(path);
            foreach (var left in Directory.GetFileSystemEntries(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + "*"))
            {
                if (Directory.Exists(left)) Directory.Delete(left, true);
                else File.Delete(left);
            }
        }
    }
}
