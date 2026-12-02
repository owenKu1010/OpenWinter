using System.Text;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public sealed class ModuleToolsTests
{
    internal static byte[] EmptyErf(string type = "MOD ")
    {
        var header = new byte[160];
        Encoding.ASCII.GetBytes(type + "V1.0").CopyTo(header, 0);
        BitConverter.GetBytes(160u).CopyTo(header, 20);
        BitConverter.GetBytes(160u).CopyTo(header, 24);
        BitConverter.GetBytes(160u).CopyTo(header, 28);
        return header;
    }

    internal static string TempPath(string ext) => Path.Combine(Path.GetTempPath(), "ow-editor-tests", Guid.NewGuid().ToString("N") + ext);

    internal static string Module(params (string Name, ushort Type, byte[] Data)[] extra)
    {
        var ifo = new GffDocument { FileType = "IFO " };
        ifo.Root.Set("Mod_Entry_Area", GffType.ResRef, "town"u8.ToArray());
        ifo.Root.Set("Mod_Entry_X", GffType.Float, BitConverter.SingleToUInt32Bits(1f));
        var erf = ErfArchive.FromBytes(EmptyErf());
        erf.Add("module", PlayCopy.Ifo, ifo.Serialize());
        foreach (var (name, type, data) in extra) erf.Add(name, type, data);
        var path = TempPath(".mod");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var f = File.Create(path)) erf.WriteTo(f);
        return path;
    }

    [Fact]
    public void A_play_copy_starts_where_it_is_told_and_leaves_the_module_as_it_was()
    {
        string mod = Module(("cave", 2012, [1, 2, 3]));
        byte[] before = File.ReadAllBytes(mod);
        string copy = TempPath(".mod");
        PlayCopy.Write(mod, copy, "Cave", 12.5f, 7f, 0.25f);
        Assert.Equal(before, File.ReadAllBytes(mod));
        using var m = ModuleFile.Open(copy);
        var root = m.Gff(m.Archive.Find("module", PlayCopy.Ifo)!).Root;
        Assert.Equal("cave", Encoding.ASCII.GetString(root.GetRaw("Mod_Entry_Area")!));
        Assert.Equal(12.5f, BitConverter.UInt32BitsToSingle(root.GetUInt("Mod_Entry_X")));
        Assert.Equal(0.25f, BitConverter.UInt32BitsToSingle(root.GetUInt("Mod_Entry_Z")));
        Assert.Equal([1, 2, 3], m.Archive.Read(m.Archive.Find("cave", 2012)!));
    }

    static string Ext(ushort t) => t switch { 2027 => "utc", 2040 => "ute", 2025 => "uti", 2014 => "ifo", 2012 => "are", _ => "bin" };

    static byte[] Gff(string type, Action<GffStruct> fill)
    {
        var doc = new GffDocument { FileType = type };
        fill(doc.Root);
        return doc.Serialize();
    }

    [Fact]
    public void Users_of_a_blueprint_are_found_inside_lists_and_the_blueprint_itself_is_not_one()
    {
        var wolf = Gff("UTC ", r => r.Set("TemplateResRef", GffType.ResRef, "wolf"u8.ToArray()));
        var pack = Gff("UTE ", r =>
        {
            var entry = new GffStruct { Id = 0 };
            entry.Set("ResRef", GffType.ResRef, "WOLF"u8.ToArray());
            r.Set("CreatureList", GffType.List, new List<GffStruct> { entry });
        });
        var other = Gff("UTC ", r => r.Set("TemplateResRef", GffType.ResRef, "bear"u8.ToArray()));
        using var m = ModuleFile.Open(Module(("wolf", 2027, wolf), ("pack", 2040, pack), ("bear", 2027, other)));
        Assert.Equal(["pack.ute"], ModuleTools.Users(m, "wolf", 2027, Ext));
        var stack = new CommandStack();
        stack.Do(new RemoveResourceCommand(m, "wolf", 2027, "x"));
        Assert.Null(m.Archive.Find("wolf", 2027));
        stack.Undo();
        Assert.NotNull(m.Archive.Find("wolf", 2027));
    }

    [Fact]
    public void Haks_are_added_once_moved_up_and_removed_and_all_of_it_undone()
    {
        var ifo = new GffStruct { Id = 0xFFFFFFFF };
        var stack = new CommandStack();
        Assert.Throws<ArgumentException>(() => ModuleTools.AddHak(ifo, "bad name", "x"));
        stack.Do(ModuleTools.AddHak(ifo, "cep2_top", "x")!);
        stack.Do(ModuleTools.AddHak(ifo, "prc_core", "x")!);
        Assert.Null(ModuleTools.AddHak(ifo, "PRC_CORE", "x"));
        Assert.Null(ModuleTools.RaiseHak(ifo, 0, "x"));
        stack.Do(ModuleTools.RaiseHak(ifo, 1, "x")!);
        Assert.Equal(["prc_core", "cep2_top"], ModuleTools.HaksOf(ifo).Select(ModuleTools.HakName));
        stack.Do(ModuleTools.RemoveHak(ifo, 0, "x")!);
        Assert.Equal(["cep2_top"], ModuleTools.HaksOf(ifo).Select(ModuleTools.HakName));
        while (stack.Undo()) { }
        Assert.Null(ifo.Find(ModuleTools.HakList));
    }

    [Fact]
    public void An_exported_erf_comes_back_in_with_unsaved_changes_and_clashes_are_kept_or_replaced()
    {
        var wolf = Gff("UTC ", r => r.Set("Str", GffType.Byte, 10u));
        using var from = ModuleFile.Open(Module(("wolf", 2027, wolf), ("cave", 2012, [9])));
        from.Gff(from.Archive.Find("wolf", 2027)!).Root.Set("Str", GffType.Byte, 18u); // not saved
        string erf = TempPath(".erf");
        ModuleTools.Export(from, from.Archive.Items.Where(i => i.Type == 2027), erf);
        using (var check = ErfArchive.Open(erf))
        {
            Assert.Equal("ERF ", check.FileType);
            Assert.Equal(18u, GffDocument.Load(check.Read(Assert.Single(check.Items))).Root.GetUInt("Str"));
        }

        var older = Gff("UTC ", r => r.Set("Str", GffType.Byte, 3u));
        using var to = ModuleFile.Open(Module(("wolf", 2027, older)));
        var kept = ModuleTools.Import(to, erf, false, Ext, "x");
        Assert.Null(kept.Command);
        Assert.Equal(["wolf.utc"], kept.Kept);
        var plan = ModuleTools.Import(to, erf, true, Ext, "x");
        Assert.Equal(["wolf.utc"], plan.Replaced);
        var stack = new CommandStack();
        stack.Do(plan.Command!);
        Assert.Equal(18u, to.Gff(to.Archive.Find("wolf", 2027)!).Root.GetUInt("Str"));
        stack.Undo();
        Assert.Equal(3u, to.Gff(to.Archive.Find("wolf", 2027)!).Root.GetUInt("Str"));
    }
    [Fact]
    public void A_table_reads_quoted_and_blank_cells_and_changes_are_written_whole_and_undone()
    {
        var text = "2DA V2.0\r\n\r\n   LABEL   NAME  Cost\r\n0  Sword   \"Long one\" 15\r\n1  Axe     ****  ****\r\n"u8.ToArray();
        var t = TableText.Parse(text);
        Assert.Equal(["LABEL", "NAME", "Cost"], t.Columns);
        Assert.Equal(["Sword", "Long one", "15"], t.Rows[0]);
        Assert.Equal(["Axe", "", ""], t.Rows[1]);
        var again = TableText.Parse(t.Write());
        Assert.Equal(t.Rows.SelectMany(r => r), again.Rows.SelectMany(r => r));
        using var module = ModuleFile.Open(Module(("weapons", TableEdit.TwoDa, text)));
        var stack = new CommandStack();
        TableText Now() => TableText.Parse(module.Archive.Read(module.Archive.Find("weapons", TableEdit.TwoDa)!));
        stack.Do(TableEdit.SetCell(module, "weapons", Now(), 1, 2, "7", "cell")!);
        Assert.Equal("7", Now().Rows[1][2]);
        Assert.Null(TableEdit.SetCell(module, "weapons", Now(), 1, 2, "7", "cell"));
        Assert.Throws<ArgumentException>(() => TableEdit.SetCell(module, "weapons", Now(), 0, 0, "a\"b", "cell"));
        stack.Do(TableEdit.AddRow(module, "weapons", Now(), 0, "row"));
        Assert.Equal(3, Now().Rows.Count);
        Assert.Equal("Long one", Now().Rows[2][1]);
        stack.Do(TableEdit.AddColumn(module, "weapons", Now(), "Weight", "col")!);
        Assert.Null(TableEdit.AddColumn(module, "weapons", Now(), "weight", "col"));
        Assert.Equal("", Now().Rows[2][3]);
        stack.Do(TableEdit.RemoveLastRow(module, "weapons", Now(), "rm")!);
        Assert.Equal(2, Now().Rows.Count);
        stack.Undo(); stack.Undo(); stack.Undo(); stack.Undo();
        Assert.Equal(text, module.Archive.Read(module.Archive.Find("weapons", TableEdit.TwoDa)!));
    }
    [Fact]
    public void A_category_is_added_beside_another_with_a_free_number_and_a_blueprint_goes_in_it()
    {
        Assert.Equal("placeablepalcus", OpenWinter.Editor.Browse.BlueprintPalette.Kinds.First(k => k.Extension == "utp").Palette + PaletteEdit.Custom);
        var pal = new GffDocument { FileType = "ITP " };
        GffStruct Node(string name, uint? id = null)
        {
            var n = new GffStruct();
            n.Set("NAME", GffType.String, System.Text.Encoding.ASCII.GetBytes(name));
            if (id is { } v) n.Set("ID", GffType.Byte, v);
            return n;
        }
        var branch = Node("Animals");
        branch.Set("LIST", GffType.List, new List<GffStruct> { Node("Wolves", 0), Node("Bears", 1) });
        pal.Root.Set("MAIN", GffType.List, new List<GffStruct> { branch, Node("Custom 1", 2) });
        var cats = PaletteEdit.Categories(pal, null, b => System.Text.Encoding.ASCII.GetString(b));
        Assert.Equal(["Animals / Wolves", "Animals / Bears", "Custom 1"], cats.Select(c => c.Path));
        var added = PaletteEdit.AddCategory(pal.Serialize(), 0, "Dire"u8.ToArray())!.Value;
        Assert.Equal(3, added.Id);
        var after = PaletteEdit.Categories(GffDocument.Load(added.Data), null, b => System.Text.Encoding.ASCII.GetString(b));
        Assert.Equal(["Animals / Wolves", "Animals / Dire", "Animals / Bears", "Custom 1"], after.Select(c => c.Path));
        Assert.Null(PaletteEdit.AddCategory(pal.Serialize(), 9, "x"u8.ToArray()));
        var wolf = new GffStruct();
        wolf.Set("PaletteID", GffType.Byte, 0u);
        var stack = new CommandStack();
        Assert.Null(PaletteEdit.SetCategory(wolf, 0, "c"));
        stack.Do(PaletteEdit.SetCategory(wolf, 3, "c")!);
        Assert.Equal(3u, wolf.GetUInt("PaletteID"));
        stack.Undo();
        Assert.Equal(0u, wolf.GetUInt("PaletteID"));
    }
    [Fact]
    public void A_new_module_has_its_info_and_the_five_factions_and_is_not_written_over()
    {
        var path = TempPath(".mod");
        ModuleNew.Write(path, "My Test");
        Assert.Throws<IOException>(() => ModuleNew.Write(path, "Again"));
        Assert.True(ModuleNew.IsFileName("My Test"));
        Assert.False(ModuleNew.IsFileName(" bad"));
        using var m = ModuleFile.Open(path);
        var ifo = m.Gff(m.Archive.Find("module", PlayCopy.Ifo)!).Root;
        Assert.True(PlaceEdit.IsModule(ifo));
        Assert.Empty(ifo.GetRaw("Mod_Entry_Area")!);
        var fac = m.Gff(m.Archive.Find(FactionEdit.File, FactionEdit.Fac)!).Root;
        Assert.Equal(5, FactionEdit.FactionsOf(fac).Count);
        Assert.Equal(0, FactionEdit.Feeling(fac, 0, 1));
        Assert.Equal(50, FactionEdit.Feeling(fac, 0, 2));
        Assert.Equal(100, FactionEdit.Feeling(fac, 3, 2));
    }
    [Fact]
    public void Build_lists_the_scripts_conversations_and_areas_named_but_not_there()
    {
        var wolf = Gff("UTC ", r =>
        {
            r.Set("ScriptHeartbeat", GffType.ResRef, "nw_c2_default1"u8.ToArray()); // the game's
            r.Set("ScriptDeath", GffType.ResRef, "wolf_dies"u8.ToArray()); // the module's source
            r.Set("ScriptSpawn", GffType.ResRef, "gone_spawn"u8.ToArray());
            r.Set("Conversation", GffType.ResRef, "wolf_talk"u8.ToArray());
            r.Set("TemplateResRef", GffType.ResRef, "wolf"u8.ToArray()); // no script field
        });
        using var m = ModuleFile.Open(Module(("wolf", 2027, wolf), ("wolf_dies", ScriptEdit.Nss, "void main(){}"u8.ToArray())));
        var missing = ModuleBuild.MissingResources(m, (name, type) => name == "nw_c2_default1" && type == ScriptEdit.Ncs, Ext);
        Assert.Equal(["module.ifo Mod_Entry_Area town", "wolf.utc ScriptSpawn gone_spawn", "wolf.utc Conversation wolf_talk"], missing.Select(x => $"{x.From} {x.Field} {x.Name}"));
        Assert.Equal(ModuleBuild.Dlg, missing[2].Type);
        Assert.Equal(ScriptEdit.Ncs, ModuleBuild.Wants("Mod_OnModLoad"));
        Assert.Equal(ModuleBuild.Are, ModuleBuild.Wants("Mod_Entry_Area"));
        Assert.Equal(0, ModuleBuild.Wants("TemplateResRef"));
    }
}
