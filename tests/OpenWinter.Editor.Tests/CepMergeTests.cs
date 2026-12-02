using System.Buffers.Binary;
using System.Text;
using OpenWinter.Editor.Conversion;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public sealed class CepMergeTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("ow-cep-tests").FullName;
    const ushort Ifo = 2014, TwoDa = 2017, Are = 2012;

    public void Dispose() => Directory.Delete(_dir, true);

    static byte[] Tlk(int count, params (int Index, string Text)[] lines)
    {
        var entries = new byte[count * 40];
        var strings = new MemoryStream();
        foreach (var (index, text) in lines)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            var e = entries.AsSpan(index * 40, 40);
            BinaryPrimitives.WriteUInt32LittleEndian(e, 1);
            BinaryPrimitives.WriteUInt32LittleEndian(e[28..], (uint)strings.Position);
            BinaryPrimitives.WriteUInt32LittleEndian(e[32..], (uint)bytes.Length);
            strings.Write(bytes);
        }
        var file = new byte[20 + entries.Length + strings.Length];
        "TLK V3.0"u8.CopyTo(file);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(8), 7);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(12), (uint)count);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(16), (uint)(20 + entries.Length));
        entries.CopyTo(file, 20);
        strings.ToArray().CopyTo(file, 20 + entries.Length);
        return file;
    }

    static string Line(byte[] tlk, int index)
    {
        if (index >= BinaryPrimitives.ReadUInt32LittleEndian(tlk.AsSpan(12))) return "";
        int e = 20 + index * 40;
        int at = (int)(BinaryPrimitives.ReadUInt32LittleEndian(tlk.AsSpan(16)) + BinaryPrimitives.ReadUInt32LittleEndian(tlk.AsSpan(e + 28)));
        return Encoding.UTF8.GetString(tlk, at, (int)BinaryPrimitives.ReadUInt32LittleEndian(tlk.AsSpan(e + 32)));
    }

    static byte[] Table(string columns, params string[] rows) =>
        Encoding.Latin1.GetBytes("2DA V2.0\r\n\r\n    " + columns + "\r\n" + string.Concat(rows.Select((r, i) => i + " " + r + "\r\n")));

    static string[] Rows(byte[] table) =>
        Encoding.Latin1.GetString(table).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1).ToArray();

    [Fact]
    public void The_talk_tables_merge_line_by_line_with_cep_keeping_its_lines_and_prc8_the_shared_ones()
    {
        byte[] ours = Tlk(40001, (0, "prc zero"), (5, "five"), (30005, "prc pick"), (40000, "filler"));
        byte[] cep = Tlk(41001, (0, "cep zero"), (30005, "cep pick"), (40000, "cep creature"), (41000, "cep script"));
        byte[] merged = CepMerge.MergeTlk(ours, cep);
        Assert.Equal(41001u, BinaryPrimitives.ReadUInt32LittleEndian(merged.AsSpan(12)));
        Assert.Equal(7u, BinaryPrimitives.ReadUInt32LittleEndian(merged.AsSpan(8)));
        Assert.Equal("prc zero", Line(merged, 0));
        Assert.Equal("five", Line(merged, 5));
        Assert.Equal("prc pick", Line(merged, 30005));
        Assert.Equal("cep creature", Line(merged, 40000));
        Assert.Equal("cep script", Line(merged, 41000));
        Assert.Equal("", Line(merged, 6));
    }

    [Fact]
    public void Merged_talk_table_names_say_which_cep_table_they_came_from()
    {
        Assert.Equal("owp_cep23_v1", CepMerge.TlkName("CEP23_v1", false));
        Assert.Equal("cep23_v1", CepMerge.CepOf("owx_cep23_v1"));
        Assert.Null(CepMerge.CepOf("prc8_consortium"));
        Assert.False(CepMerge.IsCepTlk("own_text"));
        Assert.False(CepMerge.IsCepTlk("cep_a_name_too_long"));
    }

    [Fact]
    public void A_table_merges_cell_by_cell_inside_the_original_rows_and_row_by_row_past_them()
    {
        byte[] start = Table("Label Cost Feat", "sword 10 ****", "bow 20 ****");
        byte[] module = Table("Label Cost Feat Model", "sword 11 **** m1", "bow 25 **** m2", "whip 5 **** m3", "flail 6 **** m4", "sai 7 **** m5");
        byte[] rules = Table("Label Cost Feat", "sword 10 100", "bow 30 ****", "**** **** ****", "\"heavy pick\" 8 200");
        var rows = Rows(CepMerge.MergeTable(start, module, rules, out int conflicts, out int lost));
        Assert.Equal(1, conflicts);
        Assert.Equal(1, lost);
        Assert.Equal(
        [
            "    Label Cost Feat Model",
            "0 sword 11 100 m1",        // each side's change
            "1 bow 30 **** m2",          // both changed the cost: the rules' stays
            "2 whip 5 **** m3",          // the rules only hold the number
            "3 \"heavy pick\" 8 200 ****", // both filled it: the rules' row
            "4 sai 7 **** m5",
        ], rows);
    }

    [Fact]
    public void A_table_the_original_game_lacks_merges_row_by_row()
    {
        byte[] module = Table("Label A", "one 1", "two 2");
        byte[] rules = Table("Label A", "one 1", "**** ****", "three 3");
        var rows = Rows(CepMerge.MergeTable(null, module, rules, out int conflicts, out int lost));
        Assert.Equal(0, conflicts);
        Assert.Equal(0, lost);
        Assert.Equal(["    Label A", "0 one 1", "1 two 2", "2 three 3"], rows);
    }

    [Fact]
    public void A_row_that_only_holds_its_number_gives_way_whichever_column_its_label_is_in()
    {
        byte[] start = Table("Name Label Default", "1 normal 0");
        byte[] module = Table("Name Label Default", "1 normal 0", "16815210 horse 17", "16815211 pony 14");
        byte[] rules = Table("Name Label Default", "1 normal 0", "**** NULL1 0", "**** padding ****");
        var rows = Rows(CepMerge.MergeTable(start, module, rules, out _, out int lost));
        Assert.Equal(0, lost);
        Assert.Equal(["    Name Label Default", "0 1 normal 0", "1 16815210 horse 17", "2 16815211 pony 14"], rows);
    }

    [Fact]
    public void A_reserved_feat_with_only_a_flag_set_gives_way_but_an_unnamed_row_with_data_does_not()
    {
        byte[] start = Table("LABEL FEAT ReqAction", "alert 1 1");
        byte[] module = Table("LABEL FEAT ReqAction", "alert 1 1", "pick 17 1", "sai 18 1");
        byte[] rules = Table("LABEL FEAT ReqAction", "alert 1 1", "**** **** 1", "**** 900 1");
        var rows = Rows(CepMerge.MergeTable(start, module, rules, out _, out int lost));
        Assert.Equal(["    LABEL FEAT ReqAction", "0 alert 1 1", "1 pick 17 1", "2 **** 900 1"], rows);
        Assert.Equal(1, lost);
    }

    [Fact]
    public void A_feat_list_keeps_the_rules_rows_and_takes_the_modules_additions_after_them()
    {
        byte[] start = Table("FeatLabel FeatIndex List", "a 1 0", "b 2 0", "gone 3 0");
        byte[] module = Table("FeatLabel FeatIndex List", "a 1 1", "b 2 2", "gone 3 0", "pick 1118 1", "**** **** ****", "shared 50 3");
        byte[] rules = Table("FeatLabel FeatIndex List", "a 1 0", "x 60 0", "b 2 1", "shared 50 1");
        var rows = Rows(CepMerge.MergeList(start, module, rules, out int conflicts));
        Assert.Equal(
        [
            "    FeatLabel FeatIndex List",
            "0 a 1 1",       // only the module changed it
            "1 x 60 0",
            "2 b 2 1",       // both changed it
            "3 shared 50 1", // both added it
            "4 pick 1118 1",
        ], rows);
        Assert.Equal(2, conflicts);
    }

    [Fact]
    public void Requirements_merge_as_a_set()
    {
        byte[] start = Table("LABEL ReqType ReqParam1", "bab BAB 5");
        byte[] module = Table("LABEL ReqType ReqParam1", "bab BAB 5", "pick FEATOR 1118");
        byte[] rules = Table("LABEL ReqType ReqParam1", "bab BAB 5", "blade FEATOR 24705");
        var rows = Rows(CepMerge.MergeList(start, module, rules, out _));
        Assert.Equal(["    LABEL ReqType ReqParam1", "0 bab BAB 5", "1 blade FEATOR 24705", "2 pick FEATOR 1118"], rows);
    }

    [Fact]
    public void A_race_both_made_keeps_the_rules_feats_and_says_what_is_left_out()
    {
        InstallEverything();
        Hak(PackSwap.BaseHak, ("baseitems", BaseItems), ("race_feat_drow", Table("FeatLabel FeatIndex", "dark 228")));
        Hak("cep3_2das", ("baseitems", Table("Label Cost", "sword 12", "bow 20")), ("race_feat_drow", Table("FeatLabel FeatIndex", "dark 228", "will 22")));
        var hak = CepMerge.BuildHak(["cep3_2das"], false, n => Find(n, ".hak"), n => n == "baseitems" ? BaseItems : null, out bool lacking);
        Assert.False(lacking);
        Assert.Equal(["baseitems"], hak!.Tables);
        Assert.Equal(1, hak.LostRows);
    }

    // ---- through the whole conversion ----

    string Module(string tlk, params string[] haks)
    {
        var ifo = new GffDocument { FileType = "IFO " };
        var list = new List<GffStruct>();
        foreach (var h in haks)
        {
            var s = new GffStruct { Id = 8 };
            s.Set("Mod_Hak", GffType.String, Encoding.Latin1.GetBytes(h));
            list.Add(s);
        }
        ifo.Root.Set("Mod_HakList", GffType.List, list);
        ifo.Root.Set("Mod_CustomTlk", GffType.String, Encoding.Latin1.GetBytes(tlk));
        string path = Path.Combine(_dir, "m.mod");
        File.WriteAllBytes(path, ErfArchiveTests.Build(("module", Ifo, ifo.Serialize())));
        return path;
    }

    void Hak(string name, params (string Table, byte[] Data)[] tables) =>
        File.WriteAllBytes(Path.Combine(_dir, name + ".hak"), ErfArchiveTests.Build(tables.Select(t => (t.Table, TwoDa, t.Data)).ToArray()));

    string? Find(string name, string ext) => Path.Combine(_dir, name + ext) is var p && File.Exists(p) ? p : null;

    static readonly byte[] BaseItems = Table("Label Cost", "sword 10", "bow 20");

    InstalledFiles Installed(bool game = true) => new(n => Find(n, ".hak"), n => Find(n, ".tlk"), n => Find(n, ".erf"),
        game ? n => n == "baseitems" ? BaseItems : null : null);

    void InstallEverything()
    {
        foreach (var h in Prc8Install.Haks)
            Hak(h, h == PackSwap.BaseHak ? [("baseitems", Table("Label Cost", "sword 10", "bow 30", "pick 8"))] : [("x_" + h, [1])]);
        Hak(PackSwap.PackHak, ("baseitems", Table("Label Cost", "sword 10", "bow 30", "pick 8", "scythe 9")));
        File.WriteAllBytes(Path.Combine(_dir, "prc8_consortium.erf"), ErfArchiveTests.Build(("limbo", Are, [7])));
        File.WriteAllBytes(Path.Combine(_dir, PackSwap.BaseTlk + ".tlk"), Tlk(40001, (5, "prc"), (40000, "filler")));
        File.WriteAllBytes(Path.Combine(_dir, PackSwap.PackTlk + ".tlk"), Tlk(40001, (5, "prc"), (6, "pack"), (40000, "filler")));
        File.WriteAllBytes(Path.Combine(_dir, "cep23_v1.tlk"), Tlk(40001, (40000, "cep creature")));
        Hak("cep2_top_v23", ("baseitems", Table("Label Cost", "sword 12", "bow 20", "**** ****", "**** ****", "whip 5")), ("cepanim", [1]));
    }

    static List<string> Haks(ModuleFile module) =>
        module.Gff(module.Archive.Find("module", Ifo)!).Root.GetList("Mod_HakList").Select(e => Encoding.Latin1.GetString(e.GetRaw("Mod_Hak")!)).ToList();

    static string TlkOf(ModuleFile module) => Encoding.Latin1.GetString(module.Gff(module.Archive.Find("module", Ifo)!).Root.GetRaw("Mod_CustomTlk")!);

    [Fact]
    public void A_cep_module_takes_prc8_with_its_talk_table_and_tables_merged_and_the_pack_can_be_turned_on_after()
    {
        InstallEverything();
        using var module = ModuleFile.Open(Module("cep23_v1", "cep2_top_v23"));
        var outcome = ModuleConversion.Run(module, prc8: true, pack: null, force: false, Installed());
        Assert.True(outcome.Ready);
        Assert.DoesNotContain(outcome.Notes, n => n.Finding.Blocks);
        Assert.Contains(outcome.Notes, n => n.Finding.Kind == FindingKind.MergedTlk && ConversionText.Line(n).StartsWith("提示："));
        Assert.DoesNotContain(outcome.Notes, n => n.Finding.Kind == FindingKind.MergedUnder);
        var told = Assert.Single(outcome.Notes, n => n.Finding.Kind == FindingKind.MergedTables).Finding;
        Assert.Equal(["baseitems"], told.Tables);

        Assert.Equal("owp_cep23_v1", TlkOf(module));
        var haks = Haks(module);
        Assert.Equal(told.Subject, haks[0]);
        Assert.True(CepMerge.IsMergedHak(haks[0]));
        Assert.Equal(Prc8Install.Haks, haks.Skip(1).Take(Prc8Install.Haks.Length));
        Assert.Equal("cep2_top_v23", haks[^1]);

        ModuleConversion.WriteFiles(outcome, _ => _dir);
        byte[] tlk = File.ReadAllBytes(Path.Combine(_dir, "owp_cep23_v1.tlk"));
        Assert.Equal("prc", Line(tlk, 5));
        Assert.Equal("cep creature", Line(tlk, 40000));
        using (var merged = ErfArchive.Open(Path.Combine(_dir, haks[0] + ".hak")))
        {
            var item = Assert.Single(merged.Items);
            Assert.Equal(["    Label Cost", "0 sword 12", "1 bow 30", "2 pick 8", "3 **** ****", "4 whip 5"], Rows(merged.Read(item)));
        }

        // The pack on: the talk table and the tables are merged again, with the pack's.
        var on = ModuleConversion.Run(module, prc8: false, pack: true, force: false, Installed());
        Assert.True(on.Ready);
        Assert.Equal([ConversionStep.PackOn], on.Steps);
        Assert.Equal("owx_cep23_v1", TlkOf(module));
        haks = Haks(module);
        Assert.Single(haks, CepMerge.IsMergedHak);
        Assert.NotEqual(told.Subject, haks[0]);
        Assert.Contains(PackSwap.PackHak, haks);
        ModuleConversion.WriteFiles(on, _ => _dir);
        Assert.Equal("pack", Line(File.ReadAllBytes(Path.Combine(_dir, "owx_cep23_v1.tlk")), 6));
        using (var merged = ErfArchive.Open(Path.Combine(_dir, haks[0] + ".hak")))
            Assert.Equal(["    Label Cost", "0 sword 12", "1 bow 30", "2 pick 8", "3 scythe 9", "4 whip 5"], Rows(merged.Read(merged.Items[0])));

        Assert.True(ModuleConversion.Run(module, false, true, false, Installed()).Already);
    }

    [Fact]
    public void Without_the_game_folder_the_tables_are_not_merged_and_the_hidden_tables_still_stop_the_install()
    {
        InstallEverything();
        using var module = ModuleFile.Open(Module("cep23_v1", "cep2_top_v23"));
        var outcome = ModuleConversion.Run(module, prc8: true, pack: null, force: false, Installed(game: false));
        Assert.Equal(ConversionStep.InstallPrc8, outcome.StoppedAt);
        Assert.False(outcome.StopIsFinal);
        Assert.Contains(outcome.Notes, n => n.Finding.Kind == FindingKind.Hidden);
        Assert.False(module.Changed);

        var forced = ModuleConversion.Run(module, prc8: true, pack: null, force: true, Installed(game: false));
        Assert.True(forced.Ready);
        Assert.Equal("owp_cep23_v1", TlkOf(module));
        Assert.DoesNotContain(Haks(module), CepMerge.IsMergedHak);
        Assert.Single(forced.Files);
    }

    [Fact]
    public void A_talk_table_built_on_prc8s_keeps_what_it_changed_over_the_pack()
    {
        byte[] prc8 = Tlk(10, (5, "prc"), (6, "old"), (8, "eight"));
        byte[] pack = Tlk(12, (5, "prc"), (6, "pack"), (8, "eight"), (11, "pack eleven"));
        byte[] own = Tlk(10, (5, "prc"), (6, "mine"), (7, "cep"));
        byte[] merged = CepMerge.MergeUnder(pack, own, prc8, out int lost);
        Assert.Equal(12u, BinaryPrimitives.ReadUInt32LittleEndian(merged.AsSpan(12)));
        Assert.Equal("prc", Line(merged, 5));
        Assert.Equal("pack", Line(merged, 6));
        Assert.Equal("cep", Line(merged, 7));
        // A line the module's table left empty is not a change.
        Assert.Equal("eight", Line(merged, 8));
        Assert.Equal("pack eleven", Line(merged, 11));
        Assert.Equal(1, lost);

        Assert.Equal("owr_cep271_mrg", CepMerge.WithPackName("prc8_cep271_mrg"));
        Assert.Null(CepMerge.WithPackName("prc8_a_very_long_name"));
    }

    [Fact]
    public void A_module_made_with_prc8s_cep_merge_can_turn_the_pack_on_and_off()
    {
        InstallEverything();
        File.WriteAllBytes(Path.Combine(_dir, "prc8_cep271_mrg.tlk"), Tlk(40001, (5, "prc"), (40000, "cep creature")));
        Hak("prc8_cep271_mrg", ("baseitems", Table("Label Cost", "sword 12", "bow 30", "pick 8", "**** ****", "whip 5")));
        using var module = ModuleFile.Open(Module("prc8_cep271_mrg", ["prc8_cep271_mrg", .. Prc8Install.Haks]));
        var before = ModuleConversion.Run(module, prc8: false, pack: true, force: false, Installed());
        Assert.True(before.Ready);
        Assert.DoesNotContain(before.Notes, n => n.Finding.Blocks);
        Assert.Contains(before.Notes, n => n.Finding.Kind == FindingKind.MergedUnder);
        Assert.Equal("owr_cep271_mrg", TlkOf(module));
        var haks = Haks(module);
        Assert.True(CepMerge.IsTopHak(haks[0]));
        Assert.Equal("prc8_cep271_mrg", haks[1]);
        Assert.Contains(PackSwap.PackHak, haks);

        ModuleConversion.WriteFiles(before, _ => _dir);
        byte[] tlk = File.ReadAllBytes(Path.Combine(_dir, "owr_cep271_mrg.tlk"));
        Assert.Equal("pack", Line(tlk, 6));
        Assert.Equal("cep creature", Line(tlk, 40000));
        using (var merged = ErfArchive.Open(Path.Combine(_dir, haks[0] + ".hak")))
            Assert.Equal(["    Label Cost", "0 sword 12", "1 bow 30", "2 pick 8", "3 scythe 9", "4 whip 5"], Rows(merged.Read(merged.Items[0])));

        var off = ModuleConversion.Run(module, prc8: false, pack: false, force: false, Installed());
        Assert.True(off.Ready);
        Assert.Empty(off.Files);
        Assert.Equal("prc8_cep271_mrg", TlkOf(module));
        Assert.Equal(["prc8_cep271_mrg", .. Prc8Install.Haks], Haks(module));
    }

    [Fact]
    public void Project_qs_talk_table_merges_with_only_the_fighting_styles_left_to_prc8()
    {
        Assert.True(CepMerge.IsCepTlk("projectQ"));
        Assert.Equal("owp_projectq", CepMerge.TlkName("projectQ", false));
        Assert.Equal("projectq", CepMerge.CepOf("owx_projectq"));
        byte[] ours = Tlk(30010, (20401, "prc style"), (20698, "stray"), (30005, "prc pick"));
        byte[] pq = Tlk(30010, (20401, "pq style"), (20698, "maug"), (30005, "pq line"));
        byte[] merged = CepMerge.MergeTlk(ours, pq, "projectQ");
        Assert.Equal("prc style", Line(merged, 20401));
        Assert.Equal("maug", Line(merged, 20698));
        Assert.Equal("pq line", Line(merged, 30005));
    }

    [Fact]
    public void A_cep_talk_table_that_is_not_installed_still_stops_the_install()
    {
        InstallEverything();
        File.Delete(Path.Combine(_dir, "cep23_v1.tlk"));
        using var module = ModuleFile.Open(Module("cep23_v1"));
        var outcome = ModuleConversion.Run(module, prc8: true, pack: null, force: true, Installed());
        Assert.True(outcome.StopIsFinal);
        Assert.Contains(outcome.Notes, n => n.Finding.Kind == FindingKind.OwnTlk);
    }
}
