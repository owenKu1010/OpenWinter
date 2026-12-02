using System.Text;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

/// <summary>Stage 20: table columns, palette categories, journal numbers that follow, journals joined, talk tables, colours.</summary>
public sealed class Stage20Tests
{
    static string Ascii(byte[] b) => Encoding.ASCII.GetString(b);

    [Fact]
    public void A_column_is_renamed_or_taken_away_and_undone()
    {
        var text = "2DA V2.0\r\n\r\n   LABEL   Cost  Weight\r\n0  Sword   15    4\r\n"u8.ToArray();
        using var module = ModuleFile.Open(ModuleToolsTests.Module(("weapons", TableEdit.TwoDa, text)));
        TableText Now() => TableText.Parse(module.Archive.Read(module.Archive.Find("weapons", TableEdit.TwoDa)!));
        var stack = new CommandStack();
        Assert.Null(TableEdit.RenameColumn(module, "weapons", Now(), 1, "weight", "r")); // taken
        Assert.Null(TableEdit.RenameColumn(module, "weapons", Now(), 1, "Two words", "r"));
        stack.Do(TableEdit.RenameColumn(module, "weapons", Now(), 1, "Price", "r")!);
        Assert.Equal(["LABEL", "Price", "Weight"], Now().Columns);
        stack.Do(TableEdit.RemoveColumn(module, "weapons", Now(), 0, "x")!);
        Assert.Equal(["Price", "Weight"], Now().Columns);
        Assert.Equal(["15", "4"], Now().Rows[0]);
        stack.Undo(); stack.Undo();
        Assert.Equal(text, module.Archive.Read(module.Archive.Find("weapons", TableEdit.TwoDa)!));
    }

    [Fact]
    public void A_category_is_renamed_and_only_an_empty_one_deleted()
    {
        var pal = new GffDocument { FileType = "ITP " };
        GffStruct Node(string name, uint? id = null)
        {
            var n = new GffStruct();
            n.Set("NAME", GffType.String, Encoding.ASCII.GetBytes(name));
            if (id is { } v) n.Set("ID", GffType.Byte, v);
            return n;
        }
        var branch = Node("Animals", 5);
        branch.Set("LIST", GffType.List, new List<GffStruct> { Node("Wolves", 0) });
        var told = new GffStruct();
        told.Set("STRREF", GffType.Dword, 6000u);
        told.Set("ID", GffType.Byte, 2u);
        pal.Root.Set("MAIN", GffType.List, new List<GffStruct> { branch, told });
        var renamed = PaletteEdit.RenameCategory(pal.Serialize(), 2, "Mine"u8.ToArray())!;
        Assert.Equal(["Animals", "Animals / Wolves", "Mine"], PaletteEdit.Categories(GffDocument.Load(renamed), _ => "talk", Ascii).Select(c => c.Path));
        Assert.Null(PaletteEdit.RenameCategory(pal.Serialize(), 9, "x"u8.ToArray()));
        Assert.Null(PaletteEdit.RemoveCategory(pal.Serialize(), 5)); // still holds Wolves
        var fewer = PaletteEdit.RemoveCategory(pal.Serialize(), 0)!;
        Assert.Equal(["Animals", "talk"], PaletteEdit.Categories(GffDocument.Load(fewer), _ => "talk", Ascii).Select(c => c.Path));
    }

    static byte[] Dialog(params (string Quest, uint Entry)[] lines)
    {
        var dlg = new GffDocument { FileType = "DLG " };
        dlg.Root.Set(DialogEdit.Entries, GffType.List, lines.Select(l =>
        {
            var s = new GffStruct();
            s.Set(JournalEdit.LineQuest, GffType.String, Encoding.ASCII.GetBytes(l.Quest));
            s.Set(JournalEdit.LineEntry, GffType.Dword, l.Entry);
            return s;
        }).ToList());
        dlg.Root.Set(DialogEdit.Replies, GffType.List, new List<GffStruct>());
        return dlg.Serialize();
    }

    [Fact]
    public void A_new_entry_number_is_followed_by_conversation_lines_and_scripts()
    {
        string script = "void main()\n{\n    AddJournalQuestEntry(\"wolves\", 10, GetPCSpeaker());\n    AddJournalQuestEntry(\"wolves\", 100, oPC);\n    AddJournalQuestEntry(\"bears\", 10, oPC);\n}\n";
        using var module = ModuleFile.Open(ModuleToolsTests.Module(
            ("hunter", DialogEdit.Dlg, Dialog(("Wolves", 10), ("wolves", 20), ("bears", 10))),
            ("hunt", ScriptEdit.Nss, Encoding.ASCII.GetBytes(script)),
            ("typing", ScriptEdit.Nss, Encoding.ASCII.GetBytes(script))));
        var follow = JournalEdit.Renumber(module, "wolves"u8.ToArray(), 10, 15, name => name == "typing", "n");
        Assert.Equal((1, 1), (follow.Lines, follow.Dialogs));
        Assert.Equal(["hunt"], follow.Scripts);
        Assert.Equal(["typing"], follow.Skipped);
        var stack = new CommandStack();
        stack.Do(new CompositeCommand("n", follow.Commands));
        var lines = module.Gff(module.Archive.Find("hunter", DialogEdit.Dlg)!).Root.GetList(DialogEdit.Entries);
        Assert.Equal([15u, 20u, 10u], lines.Select(l => l.GetUInt(JournalEdit.LineEntry)));
        string now = Ascii(module.Archive.Read(module.Archive.Find("hunt", ScriptEdit.Nss)!));
        Assert.Contains("\"wolves\", 15,", now);
        Assert.Contains("\"wolves\", 100,", now);
        Assert.Contains("\"bears\", 10,", now);
        stack.Undo();
        Assert.Equal(script, Ascii(module.Archive.Read(module.Archive.Find("hunt", ScriptEdit.Nss)!)));
        Assert.Equal(10u, lines[0].GetUInt(JournalEdit.LineEntry));
    }

    static byte[] Journal(params string[] tags)
    {
        var doc = JournalEdit.New();
        foreach (var t in tags) JournalEdit.AddQuest(doc, new GffLocString(), t, "q").Command.Do();
        return doc.Serialize();
    }

    [Fact]
    public void Another_module_brings_its_conversations_and_quests_but_not_its_info()
    {
        string other = ModuleToolsTests.Module((JournalEdit.File, JournalEdit.Jrl, Journal("wolves", "bears")), ("hunter", DialogEdit.Dlg, Dialog(("bears", 1))));
        using var module = ModuleFile.Open(ModuleToolsTests.Module((JournalEdit.File, JournalEdit.Jrl, Journal("Wolves", "mine"))));
        var ifoBefore = module.Archive.Read(module.Archive.Find("module", PlayCopy.Ifo)!);
        var plan = ModuleTools.Import(module, other, false, t => t.ToString(), "i");
        Assert.Contains("module.2014", plan.Kept);
        var stack = new CommandStack();
        stack.Do(plan.Command!);
        var quests = module.Gff(module.Archive.Find(JournalEdit.File, JournalEdit.Jrl)!).Root.GetList(JournalEdit.Quests);
        Assert.Equal(["Wolves", "mine", "bears"], quests.Select(q => Ascii(q.GetRaw("Tag")!)));
        Assert.NotNull(module.Archive.Find("hunter", DialogEdit.Dlg));
        Assert.Equal(ifoBefore, module.Archive.Read(module.Archive.Find("module", PlayCopy.Ifo)!));
        stack.Undo();
        Assert.Equal(2, module.Gff(module.Archive.Find(JournalEdit.File, JournalEdit.Jrl)!).Root.GetList(JournalEdit.Quests).Count);
        Assert.Null(module.Archive.Find("hunter", DialogEdit.Dlg));
    }

    [Fact]
    public void A_talk_table_keeps_its_texts_and_sounds()
    {
        var tlk = new TlkFile { Language = 0 };
        tlk.Set(2, "龙");
        tlk.Entries[0].Sound = "vs_hello";
        tlk.Entries[0].SoundLength = 1.5f;
        var back = TlkFile.Read(tlk.Write(Encoding.UTF8.GetBytes), Encoding.UTF8.GetString);
        Assert.Equal(3, back.Entries.Count);
        Assert.Equal("龙", back.Get(2));
        Assert.Equal("", back.Get(1));
        Assert.Equal("", back.Get(9));
        Assert.Equal(("vs_hello", 1.5f), (back.Entries[0].Sound, back.Entries[0].SoundLength));
        Assert.Throws<InvalidDataException>(() => TlkFile.Read(new byte[30], Encoding.UTF8.GetString));
    }

    [Fact]
    public void A_colour_is_shown_and_typed_as_red_green_blue()
    {
        Assert.Equal("#102030", SheetEdit.ColourText(0x00302010));
        Assert.Equal(0x00302010u, SheetEdit.ColourValue("#102030"));
        Assert.Equal(0x00302010u, SheetEdit.ColourValue("102030"));
        Assert.Null(SheetEdit.ColourValue("#12345"));
    }
}
