using System.Text;
using OpenWinter.Editor.Conversion;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public sealed class Prc8InstallTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("ow-prc8-tests").FullName;
    const ushort Ifo = 2014, TwoDa = 2017, Nss = 2009, Ncs = 2010, Are = 2012, Git = 2023;

    static Prc8InstallTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public void Dispose() => Directory.Delete(_dir, true);

    string Module(string tlk, string[] haks, params (string Field, string Script)[] events)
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
        var area = new GffStruct { Id = 6 };
        area.Set("Area_Name", GffType.ResRef, "town"u8.ToArray());
        ifo.Root.Set("Mod_Area_list", GffType.List, new List<GffStruct> { area });
        foreach (var (field, script) in events) ifo.Root.Set(field, GffType.ResRef, Encoding.Latin1.GetBytes(script));
        string path = Path.Combine(_dir, "m.mod");
        File.WriteAllBytes(path, ErfArchiveTests.Build(("town", Are, [1, 2, 3]), ("module", Ifo, ifo.Serialize()), ("my_load", Ncs, [9])));
        return path;
    }

    string Hak(string name, params string[] tables)
    {
        string path = Path.Combine(_dir, name + ".hak");
        File.WriteAllBytes(path, ErfArchiveTests.Build(tables.Select(t => (t, TwoDa, new byte[] { 1 })).ToArray()));
        return path;
    }

    string AreaErf()
    {
        string path = Path.Combine(_dir, "prc8_consortium.erf");
        File.WriteAllBytes(path, ErfArchiveTests.Build(("Limbo001", Are, [7]), ("Limbo001", Git, [8]), ("prc_maze_01", Are, [5])));
        return path;
    }

    void InstallPrc8()
    {
        foreach (var h in Prc8Install.Haks) Hak(h, h == "prc8_2das" ? ["classes", "feat", "appearance"] : ["x_" + h]);
        AreaErf();
    }

    string? Find(string name) => Path.Combine(_dir, name + ".hak") is var p && File.Exists(p) ? p : null;
    string? FindErf(string name) => Path.Combine(_dir, name + ".erf") is var p && File.Exists(p) ? p : null;
    static string? AnyTlk(string name) => name + ".tlk";
    static string Str(GffStruct s, string label) => Encoding.Latin1.GetString(s.GetRaw(label) ?? []);

    [Fact]
    public void The_joined_script_is_what_the_installer_compiles()
    {
        var want = Convert.FromHexString("4e43532056312e3042000000521e000000000820000406000000000405000f7072635f6f6e68656172746265617405000008020406000000000405000e6862745f6d775f70726f7465637405000008022000");
        Assert.Equal(want, Prc8Install.JoinedCode("prc_onheartbeat", "hbt_mw_protect"));
        string source = Encoding.Latin1.GetString(Prc8Install.JoinedSource("onheartbeat", "prc_onheartbeat", "hbt_mw_protect"));
        Assert.StartsWith("// prc_onheartbeat,hbt_mw_protect\r\n////", source);
        Assert.Contains("// multiple handlers for the onheartbeat event.\r\n", source);
        Assert.EndsWith("void main()\r\n{\r\n    ExecuteScript(\"prc_onheartbeat\", OBJECT_SELF);\r\n    ExecuteScript(\"hbt_mw_protect\", OBJECT_SELF);\r\n}\r\n", source);
    }

    [Fact]
    public void The_joined_names_are_the_installers()
    {
        var names = Prc8Install.Events.ToDictionary(e => e.Field, e => e.Joined);
        Assert.Equal("hif_onacquireite", names["Mod_OnAcquirItem"]);
        Assert.Equal("hif_onheartbeat", names["Mod_OnHeartbeat"]);
        Assert.Equal("hif_onplayerresp", names["Mod_OnSpawnBtnDn"]);
        Assert.Equal("hif_onplayerrest", names["Mod_OnPlrRest"]);
        Assert.Equal("hif_onplayeruneq", names["Mod_OnPlrUnEqItm"]);
        Assert.Equal("hif_onplayerequi", names["Mod_OnPlrEqItm"]);
        Assert.Equal("hif_onunaquireit", names["Mod_OnUnAqreItem"]);
        Assert.Equal(names.Count, names.Values.Distinct().Count());
        Assert.All(names.Values, n => Assert.InRange(n.Length, 5, 16));
    }

    [Fact]
    public void An_original_rules_module_gets_prc8()
    {
        InstallPrc8();
        string path = Module("", ["pc-hat"], ("Mod_OnModLoad", "my_load"), ("Mod_OnHeartbeat", ""), ("Mod_OnPlrRest", "X2_Mod_Def_Rest"));
        var original = File.ReadAllBytes(path);
        using (var module = ModuleFile.Open(path))
        {
            var check = Prc8Install.Inspect(module, Find, AnyTlk, FindErf);
            Assert.Equal(ModuleKind.Plain, check.Kind);
            Assert.False(check.Done);
            Assert.Equal(FindingKind.MissingHak, Assert.Single(check.Findings).Kind);
            Assert.False(check.Blocked(force: false));
            Prc8Install.Apply(module, FindErf(Prc8Install.AreaErf));
            var saved = module.Save();
            Assert.Equal(original, File.ReadAllBytes(saved.Backup!));
        }
        using var after = ModuleFile.Open(path);
        var root = after.Gff(after.Archive.Find("module", Ifo)!).Root;
        Assert.Equal([.. Prc8Install.Haks, "pc-hat"], root.GetList("Mod_HakList").Select(h => Str(h, "Mod_Hak")));
        Assert.Equal("prc8_consortium", Str(root, "Mod_CustomTlk"));
        Assert.Equal("hif_onmoduleload", Str(root, "Mod_OnModLoad"));
        Assert.Equal("prc_onheartbeat", Str(root, "Mod_OnHeartbeat"));
        Assert.Equal("hif_onplayerrest", Str(root, "Mod_OnPlrRest"));
        Assert.Equal("prc_onenter", Str(root, "Mod_OnClientEntr"));
        Assert.Equal("prc_onplayernui", Str(root, "Mod_OnNuiEvent"));
        Assert.Equal(Prc8Install.JoinedCode("prc_onmodload", "my_load"), after.Archive.Read(after.Archive.Find("hif_onmoduleload", Ncs)!));
        Assert.Equal(Prc8Install.JoinedCode("prc_rest", "x2_mod_def_rest"), after.Archive.Read(after.Archive.Find("hif_onplayerrest", Ncs)!));
        Assert.NotNull(after.Archive.Find("hif_onmoduleload", Nss));
        Assert.Null(after.Archive.Find("hif_onheartbeat", Ncs));
        Assert.Equal(["town", "limbo001", "prc_maze_01"], root.GetList("Mod_Area_list").Select(a => Str(a, "Area_Name")));
        Assert.Equal([7], after.Archive.Read(after.Archive.Find("limbo001", Are)!));
        Assert.Equal([8], after.Archive.Read(after.Archive.Find("limbo001", Git)!));
        Assert.Equal([1, 2, 3], after.Archive.Read(after.Archive.Find("town", Are)!));
        Assert.Equal([9], after.Archive.Read(after.Archive.Find("my_load", Ncs)!));

        var again = Prc8Install.Inspect(after, Find, AnyTlk, FindErf);
        Assert.Equal(ModuleKind.Prc8, again.Kind);
        Assert.True(again.Done);
    }

    [Fact]
    public void Prc8_and_the_pack_go_in_together()
    {
        InstallPrc8();
        Hak(PackSwap.PackHak, "classes");
        using var module = ModuleFile.Open(Module("", []));
        Prc8Install.Apply(module, FindErf(Prc8Install.AreaErf));
        var check = PackSwap.Inspect(module, true, Find, AnyTlk);
        Assert.Equal(ModuleKind.Prc8, check.Kind);
        Assert.False(check.Blocked(force: false));
        PackSwap.Apply(module, true);
        var done = PackSwap.Inspect(module, true, Find, AnyTlk);
        Assert.True(done.Done);
        Assert.Equal("prc8_2d5c", done.Haks[0]);
        Assert.Equal("prc8_cons507cls", done.Tlk);
    }

    [Fact]
    public void A_module_with_its_own_talk_table_is_refused_even_when_forced()
    {
        InstallPrc8();
        using var module = ModuleFile.Open(Module("cep260", []));
        var check = Prc8Install.Inspect(module, Find, AnyTlk, FindErf);
        Assert.Equal("cep260", Assert.Single(check.Findings, f => f.Kind == FindingKind.OwnTlk).Subject);
        Assert.True(check.Blocked(force: true));
    }

    [Fact]
    public void A_module_hak_with_tables_prc8_also_has_blocks_unless_forced()
    {
        InstallPrc8();
        Hak("cep2_top", "appearance", "Feat", "placeables");
        using var module = ModuleFile.Open(Module("", ["cep2_top"]));
        var check = Prc8Install.Inspect(module, Find, AnyTlk, FindErf);
        var hidden = Assert.Single(check.Findings);
        Assert.Equal(FindingKind.Hidden, hidden.Kind);
        Assert.Equal("cep2_top", hidden.Subject);
        Assert.Equal(["appearance", "feat"], hidden.Tables);
        Assert.True(check.Blocked(force: false));
        Assert.False(check.Blocked(force: true));
    }

    [Fact]
    public void Missing_prc8_files_are_named()
    {
        using var module = ModuleFile.Open(Module("", []));
        var check = Prc8Install.Inspect(module, Find, _ => null, FindErf);
        var missing = check.Findings.Where(f => f.Kind == FindingKind.MissingFile).Select(f => f.Subject).ToList();
        Assert.Equal(12, missing.Count);
        Assert.Contains("prc8_scripts.hak", missing);
        Assert.Contains("prc8_consortium.tlk", missing);
        Assert.Contains("prc8_consortium.erf", missing);
        Assert.True(check.Blocked(force: false));
    }

    [Fact]
    public void A_prc8_module_is_left_alone_and_installing_twice_changes_nothing()
    {
        InstallPrc8();
        using var module = ModuleFile.Open(Module("", [], ("Mod_OnModLoad", "my_load")));
        Prc8Install.Apply(module, FindErf(Prc8Install.AreaErf));
        Assert.True(Prc8Install.Inspect(module, Find, AnyTlk, FindErf).Done);
        int items = module.Archive.Items.Count;
        var root = module.Gff(module.Archive.Find("module", Ifo)!).Root;
        Prc8Install.Apply(module, FindErf(Prc8Install.AreaErf));
        Assert.Equal(items, module.Archive.Items.Count);
        Assert.Equal(Prc8Install.Haks.Length, root.GetList("Mod_HakList").Count);
        Assert.Equal("hif_onmoduleload", Str(root, "Mod_OnModLoad"));
        Assert.Equal(3, root.GetList("Mod_Area_list").Count);
    }

    InstalledFiles Installed => new(Find, AnyTlk, FindErf);

    [Fact]
    public void Both_options_in_one_go_install_prc8_and_turn_the_pack_on()
    {
        InstallPrc8();
        Hak(PackSwap.PackHak, "classes");
        using var module = ModuleFile.Open(Module("", []));
        var outcome = ModuleConversion.Run(module, prc8: true, pack: true, force: false, Installed);
        Assert.True(outcome.Ready);
        Assert.Equal([ConversionStep.InstallPrc8, ConversionStep.PackOn], outcome.Steps);
        Assert.Equal(ModuleKind.Plain, outcome.Before.Kind);
        Assert.Equal(ModuleKind.Pack, Prc8Install.Inspect(module, Find, AnyTlk, FindErf).Kind);
        Assert.Equal("装 PRC8、开启拓展包", ConversionText.Steps(outcome.Steps));
    }

    [Fact]
    public void A_module_that_cannot_take_prc8_is_stopped_and_left_alone()
    {
        InstallPrc8();
        using var module = ModuleFile.Open(Module("own_text", []));
        var outcome = ModuleConversion.Run(module, prc8: true, pack: true, force: true, Installed);
        Assert.Equal(ConversionStep.InstallPrc8, outcome.StoppedAt);
        Assert.True(outcome.StopIsFinal);
        Assert.False(outcome.Ready);
        Assert.False(module.Changed);
        Assert.Contains(outcome.Notes, n => n.Finding.Kind == FindingKind.OwnTlk && ConversionText.Line(n).StartsWith("问题："));
    }

    [Fact]
    public void The_pack_alone_on_a_plain_module_is_stopped_and_asking_again_after_converting_changes_nothing()
    {
        InstallPrc8();
        Hak(PackSwap.PackHak, "classes");
        using var module = ModuleFile.Open(Module("", []));
        var alone = ModuleConversion.Run(module, prc8: false, pack: true, force: false, Installed);
        Assert.Equal(ConversionStep.PackOn, alone.StoppedAt);
        Assert.False(module.Changed);

        Assert.True(ModuleConversion.Run(module, true, true, false, Installed).Ready);
        var again = ModuleConversion.Run(module, true, true, false, Installed);
        Assert.True(again.Already);
        Assert.Empty(again.Changes);
    }
}
