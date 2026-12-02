using System.Text;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public sealed class ScriptEditTests : IDisposable
{
    const ushort Nss = ScriptEdit.Nss, Ncs = ScriptEdit.Ncs;
    readonly string _dir = Path.Combine(Path.GetTempPath(), "ow-script-" + Guid.NewGuid().ToString("N"));

    public ScriptEditTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    string Module(params (string Name, ushort Type, byte[] Data)[] items)
    {
        string path = Path.Combine(_dir, "m.mod");
        File.WriteAllBytes(path, ErfArchiveTests.Build(items));
        return path;
    }

    static byte[] A(string s) => Encoding.ASCII.GetBytes(s);

    [Fact]
    public void A_compiler_error_is_read_into_file_line_and_message()
    {
        var f = ScriptFinding.Parse("inc_tools(12): ERROR: PARSING VARIABLE LIST", "door_open");
        Assert.Equal(("inc_tools", 12, "PARSING VARIABLE LIST"), (f.File, f.Line, f.Message));
        f = ScriptFinding.Parse("door_open: ERROR: NO FUNCTION MAIN() IN SCRIPT", "door_open");
        Assert.Equal(("door_open", 0), (f.File, f.Line));
        Assert.True(f.IsNoEntry);
        f = ScriptFinding.Parse("something else", "door_open");
        Assert.Equal(("door_open", 0, "something else"), (f.File, f.Line, f.Message));
    }

    [Fact]
    public void Includes_are_read_from_the_lines_that_are_not_commented_out()
    {
        string source = "#include \"Inc_Tools\"\n  #include \"x2_inc_switches\"\n// #include \"old\"\nvoid main() { string s = \"#include \\\"no\\\"\"; }\n#include \"inc_tools\"\n";
        Assert.Equal(["inc_tools", "x2_inc_switches"], ScriptEdit.Includes(source));
    }

    [Fact]
    public void Dependants_follow_includes_through_other_includes()
    {
        var sources = new Dictionary<string, string>
        {
            ["inc_base"] = "int Twice(int n) { return n * 2; }",
            ["inc_mid"] = "#include \"inc_base\"\n",
            ["door_open"] = "#include \"INC_MID\"\nvoid main() {}",
            ["chest_open"] = "#include \"inc_base\"\nvoid main() {}",
            ["alone"] = "void main() {}",
            ["loop_a"] = "#include \"loop_b\"\n",
            ["loop_b"] = "#include \"loop_a\"\n",
        };
        Assert.Equal(["chest_open", "door_open", "inc_mid"], ScriptEdit.Dependants("inc_base", sources));
        Assert.Equal(["door_open"], ScriptEdit.Dependants("inc_mid", sources));
        Assert.Empty(ScriptEdit.Dependants("alone", sources));
        Assert.Equal(["loop_b"], ScriptEdit.Dependants("loop_a", sources)); // a circle ends
    }

    [Fact]
    public void Source_keeps_its_line_ends_and_its_encoding()
    {
        using var module = ModuleFile.Open(Module(("a", Nss, A("void main() {}"))));
        byte[] gbk = TextCodec.Encode("// 开门\r\nvoid main()\r\n{\r\n}\r\n", TextKind.Gbk);
        var read = ScriptEdit.Read(module, gbk);
        Assert.Equal("// 开门\nvoid main()\n{\n}\n", read.Text);
        Assert.True(read.CrLf);
        Assert.Equal(gbk, ScriptEdit.Write(module, read.Text, read.CrLf, read.Kind));

        byte[] plain = A("void main()\n{\n}\n");
        read = ScriptEdit.Read(module, plain);
        Assert.False(read.CrLf);
        Assert.Equal(TextKind.Ascii, read.Kind);
        Assert.Equal(plain, ScriptEdit.Write(module, read.Text, read.CrLf, read.Kind));

        // Text beyond ASCII added to a plain file goes in the module's encoding.
        module.TextEncoding = TextKind.Gbk;
        Assert.Equal(TextCodec.Encode("// 门\n", TextKind.Gbk), ScriptEdit.Write(module, "// 门\n", false, TextKind.Ascii));
        // A file in Windows-1252 that gets Chinese text: the module's encoding holds both or it is refused.
        module.TextEncoding = TextKind.Western;
        Assert.Null(ScriptEdit.Write(module, "// é 门\n", false, TextKind.Western));
    }

    [Fact]
    public void Names_are_refused_when_taken_or_not_resource_names()
    {
        using var module = ModuleFile.Open(Module(("door_open", Nss, A("x")), ("only_ncs", Ncs, [1])));
        Assert.Null(ScriptEdit.NameRefusal(module.Archive, "door_shut"));
        Assert.NotNull(ScriptEdit.NameRefusal(module.Archive, ""));
        Assert.NotNull(ScriptEdit.NameRefusal(module.Archive, "Door"));
        Assert.NotNull(ScriptEdit.NameRefusal(module.Archive, "a_name_of_17_char"));
        Assert.NotNull(ScriptEdit.NameRefusal(module.Archive, "door_open"));
        Assert.NotNull(ScriptEdit.NameRefusal(module.Archive, "only_ncs"));
    }

    [Fact]
    public void Storing_writes_only_what_differs_and_undoes_as_one()
    {
        using var module = ModuleFile.Open(Module(("inc", Nss, A("old")), ("user", Nss, A("#include \"inc\"")), ("user", Ncs, [1, 2])));
        var stack = new CommandStack();
        Assert.Null(ScriptEdit.Store(module, "inc", A("old"), [("user", [1, 2])], "Store script"));

        // The include's source changes, the script using it compiles anew, and a second user gets its first compiled file.
        stack.Do(ScriptEdit.Store(module, "inc", A("new"), [("user", [3]), ("other", [4])], "Store script")!);
        Assert.Equal(A("new"), module.Archive.Read(module.Archive.Find("inc", Nss)!));
        Assert.Equal([3], module.Archive.Read(module.Archive.Find("user", Ncs)!));
        Assert.Equal([4], module.Archive.Read(module.Archive.Find("other", Ncs)!));
        Assert.True(module.Changed);

        stack.Undo();
        Assert.Equal(A("old"), module.Archive.Read(module.Archive.Find("inc", Nss)!));
        Assert.Equal([1, 2], module.Archive.Read(module.Archive.Find("user", Ncs)!));
        Assert.Null(module.Archive.Find("other", Ncs));
        stack.Redo();
        Assert.Equal([4], module.Archive.Read(module.Archive.Find("other", Ncs)!));
    }

    [Fact]
    public void A_new_script_is_saved_and_its_storing_can_be_undone_after_the_save()
    {
        string path = Module(("a", Nss, A("void main() {}")));
        using (var module = ModuleFile.Open(path))
        {
            var stack = new CommandStack();
            byte[] source = ScriptEdit.Write(module, ScriptEdit.Template(ScriptKind.Event), true, TextKind.Ascii)!;
            stack.Do(ScriptEdit.Store(module, "door_open", source, [("door_open", [9, 9])], "New script")!);
            stack.Do(ScriptEdit.Store(module, "a", A("void main() { }"), [], "Store script")!);
            module.Save();
            Assert.False(module.Changed);
            using (var saved = ModuleFile.Open(path))
            {
                Assert.Equal(3, saved.Archive.Items.Count);
                Assert.Contains("void main()\r\n", Encoding.ASCII.GetString(saved.Archive.Read(saved.Archive.Find("door_open", Nss)!)));
                Assert.Equal(A("void main() { }"), saved.Archive.Read(saved.Archive.Find("a", Nss)!));
            }
            stack.Undo();
            stack.Undo();
            Assert.Null(module.Archive.Find("door_open", Nss));
            Assert.Null(module.Archive.Find("door_open", Ncs));
            Assert.Equal(A("void main() {}"), module.Archive.Read(module.Archive.Find("a", Nss)!));
            module.Save();
        }
        using var back = ModuleFile.Open(path);
        Assert.Equal("a", Assert.Single(back.Archive.Items).Name);
        Assert.Equal(A("void main() {}"), back.Archive.Read(back.Archive.Items[0]));
    }

    [Fact]
    public void A_deleted_script_loses_both_files_and_comes_back_on_undo()
    {
        string path = Module(("door", Nss, A("void main() {}")), ("door", Ncs, [7, 7]), ("inc", Nss, A("int x;")));
        using (var module = ModuleFile.Open(path))
        {
            var stack = new CommandStack();
            Assert.Null(ScriptEdit.Delete(module, "nothing", "Delete script"));
            stack.Do(ScriptEdit.Delete(module, "door", "Delete script")!);
            Assert.Null(module.Archive.Find("door", Nss));
            Assert.Null(module.Archive.Find("door", Ncs));
            stack.Undo();
            Assert.Equal([7, 7], module.Archive.Read(module.Archive.Find("door", Ncs)!));
            Assert.Equal(A("void main() {}"), module.Archive.Read(module.Archive.Find("door", Nss)!));
            stack.Redo();
            stack.Do(ScriptEdit.Delete(module, "inc", "Delete script")!); // source only
            stack.Undo();
            module.Save();
        }
        using var saved = ModuleFile.Open(path);
        Assert.Equal("inc", Assert.Single(saved.Archive.Items).Name);
    }

    [Fact]
    public void Templates_are_an_event_a_condition_and_a_file_of_functions()
    {
        Assert.Contains("void main()", ScriptEdit.Template(ScriptKind.Event));
        Assert.Contains("int StartingConditional()", ScriptEdit.Template(ScriptKind.Condition));
        Assert.DoesNotContain("main", ScriptEdit.Template(ScriptKind.Include));
    }

    [Fact]
    public void Finding_gives_the_lines_that_have_the_text()
    {
        string source = "void main()\n{\n    SetLocalInt(OBJECT_SELF, \"n\", 1);\r\n    setlocalint();\n}\n";
        Assert.Equal([(3, "SetLocalInt(OBJECT_SELF, \"n\", 1);")], ScriptEdit.Find(source, "SetLocalInt", true));
        Assert.Equal([3, 4], ScriptEdit.Find(source, "SetLocalInt", false).Select(f => f.Line));
        Assert.Empty(ScriptEdit.Find(source, "", true));
    }

    [Fact]
    public void A_renamed_script_takes_its_files_its_fields_and_its_includes_along()
    {
        var area = new GffDocument { FileType = "ARE " };
        area.Root.Set("OnEnter", GffType.ResRef, A("Door_Open"));
        area.Root.Set("OnExit", GffType.ResRef, A("door_open2"));
        area.Root.Set("Tileset", GffType.ResRef, A("door_open")); // not a script field
        var inner = new GffStruct();
        inner.Set("ScriptHeartbeat", GffType.ResRef, A("door_open"));
        area.Root.Set("Things", GffType.List, new List<GffStruct> { inner });
        var other = new GffDocument { FileType = "ARE " };
        other.Root.Set("OnEnter", GffType.ResRef, A("else"));
        string path = Module(("door_open", Nss, A("void main() {}")), ("door_open", Ncs, [7]),
            ("user", Nss, A("#include \"door_open\"\r\n// #include \"door_open\"\nvoid main() { ExecuteScript(\"door_open\"); }")),
            ("area1", 2012, area.ToBytes()), ("area2", 2012, other.ToBytes()));
        using (var module = ModuleFile.Open(path))
        {
            var stack = new CommandStack();
            Assert.Null(ScriptEdit.Rename(module, "nothing", "x", "Rename script"));
            var (command, count) = ScriptEdit.Rename(module, "door_open", "gate_open", "Rename script")!.Value;
            Assert.Equal(new ScriptEdit.RenameCount(2, 1, 1), count);
            stack.Do(command);
            Assert.Null(module.Archive.Find("door_open", Nss));
            Assert.Null(module.Archive.Find("door_open", Ncs));
            Assert.Equal([7], module.Archive.Read(module.Archive.Find("gate_open", Ncs)!));
            Assert.Equal(A("#include \"gate_open\"\r\n// #include \"door_open\"\nvoid main() { ExecuteScript(\"door_open\"); }"), module.Archive.Read(module.Archive.Find("user", Nss)!));
            var root = module.Gff(module.Archive.Find("area1", 2012)!).Root;
            Assert.Equal(A("gate_open"), root.GetRaw("OnEnter"));
            Assert.Equal(A("door_open2"), root.GetRaw("OnExit"));
            Assert.Equal(A("door_open"), root.GetRaw("Tileset"));
            Assert.Equal(A("gate_open"), root.GetList("Things")[0].GetRaw("ScriptHeartbeat"));
            Assert.Null(module.Opened(module.Archive.Find("area2", 2012)!)); // never read as a tree

            stack.Undo();
            Assert.Equal(A("void main() {}"), module.Archive.Read(module.Archive.Find("door_open", Nss)!));
            Assert.Null(module.Archive.Find("gate_open", Nss));
            Assert.Equal(A("Door_Open"), root.GetRaw("OnEnter"));
            stack.Redo();
            module.Save();
        }
        using var saved = ModuleFile.Open(path);
        Assert.Equal(A("gate_open"), saved.Gff(saved.Archive.Find("area1", 2012)!).Root.GetRaw("OnEnter"));
        Assert.NotNull(saved.Archive.Find("gate_open", Nss));
        Assert.Null(saved.Archive.Find("door_open", Nss));
    }

    [Fact]
    public void A_quest_with_another_tag_takes_the_conversation_lines_that_name_it_along()
    {
        GffDocument Talk(params string[] quests)
        {
            var doc = DialogEdit.New();
            var stack = new CommandStack();
            foreach (string q in quests)
            {
                var (command, spot) = DialogEdit.Add(doc, DialogOwner.Start, 0, new GffLocString(), "Add line")!.Value;
                stack.Do(command);
                doc.Root.GetList(DialogEdit.Entries)[^1].Set(JournalEdit.LineQuest, GffType.String, A(q));
            }
            return doc;
        }
        string path = Module(("one", DialogEdit.Dlg, Talk("Q_Rats", "q_rats2", "").ToBytes()), ("two", DialogEdit.Dlg, Talk("other").ToBytes()),
            ("s", Nss, A("void main() { AddJournalQuestEntry(\"q_rats\", 1, OBJECT_SELF); }")));
        using var module = ModuleFile.Open(path);
        var (commands, lines, dialogs, _, _) = JournalEdit.Retag(module, A("q_rats"), A("q_mice"), "Change journal");
        Assert.Equal((1, 1), (lines, dialogs));
        Assert.Null(module.Opened(module.Archive.Find("two", DialogEdit.Dlg)!)); // never read as a tree
        var stack2 = new CommandStack();
        stack2.Do(new CompositeCommand("Change journal", commands));
        var entries = module.Gff(module.Archive.Find("one", DialogEdit.Dlg)!).Root.GetList(DialogEdit.Entries);
        Assert.Equal(["q_mice", "q_rats2", ""], entries.Select(e => Encoding.ASCII.GetString(e.GetRaw(JournalEdit.LineQuest)!)));
        stack2.Undo();
        Assert.Equal(A("Q_Rats"), entries[0].GetRaw(JournalEdit.LineQuest));
        Assert.Empty(JournalEdit.Retag(module, [], A("x"), "Change journal").Commands);
    }

    [Fact]
    public void The_places_that_call_a_quest_are_its_conversation_lines_and_the_script_lines_that_quote_it()
    {
        var talk = DialogEdit.New();
        var stack = new CommandStack();
        stack.Do(DialogEdit.Add(talk, DialogOwner.Start, 0, new GffLocString { Texts = [new GffLocText { Id = 0, Raw = A("Kill the rats.") }] }, "Add line")!.Value.Command);
        var entry = talk.Root.GetList(DialogEdit.Entries)[0];
        entry.Set(JournalEdit.LineQuest, GffType.String, A("Q_Rats"));
        entry.Set(JournalEdit.LineEntry, GffType.Dword, 10u);
        stack.Do(DialogEdit.Add(talk, DialogOwner.Entry, 0, new GffLocString(), "Add line")!.Value.Command);
        talk.Root.GetList(DialogEdit.Replies)[0].Set(JournalEdit.LineQuest, GffType.String, A("q_rats2"));
        string path = Module(("b_talk", DialogEdit.Dlg, talk.ToBytes()), ("a_talk", DialogEdit.Dlg, DialogEdit.New().ToBytes()),
            ("s2", Nss, A("void main()\n{\n    // q_rats without quotes\n    AddJournalQuestEntry(\"Q_RATS\", 20, GetFirstPC());\n    SetLocalInt(OBJECT_SELF, \"q_rats_done\", 1);\n}")),
            ("s1", Nss, A("void main() {}")), ("s3", Nss, A("void main() { }")));
        using var module = ModuleFile.Open(path);
        var uses = JournalEdit.Uses(module, A("q_rats"), name => name == "s3" ? "int x; // typed\nstring s = \"q_rats\";" : null);
        Assert.Equal(["b_talk False 0 10 Kill the rats.", "s2 True 4 0 AddJournalQuestEntry(\"Q_RATS\", 20, GetFirstPC());", "s3 True 2 0 string s = \"q_rats\";"],
            uses.Select(u => $"{u.File} {u.Script} {u.Place} {u.Entry} {u.Text}"));
        Assert.Same(module.Gff(module.Archive.Find("b_talk", DialogEdit.Dlg)!).Root.GetList(DialogEdit.Entries)[0], uses[0].Node);
        Assert.Null(module.Opened(module.Archive.Find("a_talk", DialogEdit.Dlg)!)); // never read as a tree
        Assert.Empty(JournalEdit.Uses(module, []));
        Assert.Empty(JournalEdit.Uses(module, A("q_none")));
    }

    [Fact]
    public void A_new_store_and_a_new_encounter_are_saved_and_read_as_what_they_are()
    {
        string path = Module(("a", Nss, A("void main() {}")));
        using (var module = ModuleFile.Open(path))
        {
            Assert.NotNull(BlueprintNew.NameRefusal(module.Archive, "", StoreEdit.Utm));
            Assert.NotNull(BlueprintNew.NameRefusal(module.Archive, "Shop One", StoreEdit.Utm));
            Assert.Null(BlueprintNew.NameRefusal(module.Archive, "shop_one", StoreEdit.Utm));
            var stack = new CommandStack();
            stack.Do(new AddResourceCommand(module, "shop_one", StoreEdit.Utm, BlueprintNew.Store(module, "shop_one", "Shop").Serialize(), "New store"));
            stack.Do(new AddResourceCommand(module, "wolves", EncounterEdit.Ute, BlueprintNew.Encounter(module, "wolves", "Wolves").Serialize(), "New encounter"));
            Assert.NotNull(BlueprintNew.NameRefusal(module.Archive, "shop_one", StoreEdit.Utm));
            Assert.Null(BlueprintNew.NameRefusal(module.Archive, "shop_one", EncounterEdit.Ute));
            module.Save();
        }
        using var back = ModuleFile.Open(path);
        var store = GffDocument.Load(back.Archive.Read(back.Archive.Find("shop_one", StoreEdit.Utm)!)).Root;
        Assert.True(StoreEdit.IsStore(store));
        Assert.Equal(5, store.GetList(StoreEdit.Pages).Count);
        Assert.Empty(StoreEdit.GoodsOf(store, 4));
        Assert.True(StoreEdit.ByBlueprint(store, false));
        var encounter = GffDocument.Load(back.Archive.Read(back.Archive.Find("wolves", EncounterEdit.Ute)!)).Root;
        Assert.True(EncounterEdit.IsEncounter(encounter));
        Assert.Equal(new EncounterEdit.Settings(2, 2, 4, -1, 60, true, true, true, false), EncounterEdit.Read(encounter));
        Assert.Null(EncounterEdit.Refused(EncounterEdit.Read(encounter)));
        Assert.Empty(EncounterEdit.CreaturesOf(encounter));
    }
}
