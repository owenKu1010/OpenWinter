using System.Text;
using OpenWinter.Editor.Conversion;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public sealed class PackSwapTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("ow-convert-tests").FullName;
    const ushort Ifo = 2014, TwoDa = 2017, Utc = 2027;

    static PackSwapTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public void Dispose() => Directory.Delete(_dir, true);

    static byte[] IfoBytes(string tlk, params string[] haks)
    {
        var ifo = new GffDocument { FileType = "IFO " };
        ifo.Root.Set("Mod_Tag", GffType.String, "MODULE"u8.ToArray());
        var list = new List<GffStruct>();
        foreach (var h in haks)
        {
            var s = new GffStruct { Id = 8 };
            s.Set("Mod_Hak", GffType.String, Encoding.Latin1.GetBytes(h));
            list.Add(s);
        }
        ifo.Root.Set("Mod_HakList", GffType.List, list);
        ifo.Root.Set("Mod_CustomTlk", GffType.String, Encoding.Latin1.GetBytes(tlk));
        ifo.Root.Set("Mod_OnModLoad", GffType.ResRef, "hif_onmoduleload"u8.ToArray());
        return ifo.Serialize();
    }

    string Module(string tlk, params string[] haks)
    {
        var utc = new GffDocument { FileType = "UTC " };
        utc.Root.Set("Comment", GffType.String, Encoding.GetEncoding(936).GetBytes("“守卫”"));
        string path = Path.Combine(_dir, "m.mod");
        File.WriteAllBytes(path, ErfArchiveTests.Build(("Guard", Utc, utc.Serialize()), ("module", Ifo, IfoBytes(tlk, haks)), ("Script", 2009, [0x93, 0x94])));
        return path;
    }

    string Hak(string name, params (string Table, string Content)[] tables)
    {
        string path = Path.Combine(_dir, name + ".hak");
        File.WriteAllBytes(path, ErfArchiveTests.Build(tables.Select(t => (t.Table, TwoDa, Encoding.ASCII.GetBytes(t.Content))).ToArray()));
        return path;
    }

    string? Find(string name) => Path.Combine(_dir, name + ".hak") is var p && File.Exists(p) ? p : null;
    static string? AnyTlk(string name) => name + ".tlk";

    void InstallPack()
    {
        Hak(PackSwap.BaseHak, ("classes", "old"), ("feat", "same"), ("spells", "same"));
        Hak(PackSwap.PackHak, ("classes", "new"), ("feat", "same"), ("spells", "same"), ("racialtypes", "added"));
    }

    static (List<string> Haks, string Tlk) Read(string path)
    {
        using var module = ModuleFile.Open(path);
        var check = PackSwap.Inspect(module, true, _ => "x", _ => "x");
        return (check.Haks.ToList(), check.Tlk);
    }

    [Fact]
    public void A_prc8_module_gets_the_pack_and_nothing_else_changes()
    {
        InstallPack();
        string path = Module("prc8_consortium", "prc8_2das", "prc8_scripts", "kingmaker_ee");
        var original = File.ReadAllBytes(path);
        using (var module = ModuleFile.Open(path))
        {
            var check = PackSwap.Inspect(module, true, Find, AnyTlk);
            Assert.Equal(ModuleKind.Prc8, check.Kind);
            Assert.False(check.Done);
            Assert.False(check.Blocked(force: false));
            Assert.Equal([FindingKind.MissingHak, FindingKind.MissingHak], check.Findings.Select(f => f.Kind));
            Assert.Equal(2, PackSwap.Apply(module, true).Count);
            Assert.Equal("module", Assert.Single(module.ChangedItems()).Name);
            var saved = module.Save();
            Assert.Equal(original, File.ReadAllBytes(saved.Backup!));
        }
        var (haks, tlk) = Read(path);
        Assert.Equal(["prc8_2d5c", "prc8_scripts", "kingmaker_ee"], haks);
        Assert.Equal("prc8_cons507cls", tlk);
        using var after = ModuleFile.Open(path);
        Assert.Equal("Guard", after.Archive.Items[0].Name);
        Assert.Equal("hif_onmoduleload", Encoding.Latin1.GetString(after.Gff(after.Archive.Find("module", Ifo)!).Root.GetRaw("Mod_OnModLoad")!));
        Assert.True(PackSwap.Inspect(after, true, Find, AnyTlk).Done);
    }

    [Fact]
    public void Turning_the_pack_off_gives_back_the_same_ifo()
    {
        InstallPack();
        string path = Module("prc8_consortium", "top", "prc8_2das");
        byte[] before;
        using (var module = ModuleFile.Open(path))
        {
            before = module.Archive.Read(module.Archive.Find("module", Ifo)!);
            PackSwap.Apply(module, true);
            module.Save();
        }
        using (var module = ModuleFile.Open(path))
        {
            Assert.Equal(ModuleKind.Pack, PackSwap.Inspect(module, false, Find, AnyTlk).Kind);
            PackSwap.Apply(module, false);
            module.Save();
        }
        using var again = ModuleFile.Open(path);
        var ifo = again.Gff(again.Archive.Find("module", Ifo)!);
        Assert.True(GffDocument.DeepEquals(GffDocument.Load(before).Root, ifo.Root));
        Assert.True(PackSwap.Inspect(again, false, Find, AnyTlk).Done);
    }

    [Fact]
    public void A_module_without_prc8_is_refused_even_when_forced()
    {
        InstallPack();
        using var module = ModuleFile.Open(Module("cep260", "aielund_hakpack", "cep2_top_v21"));
        var check = PackSwap.Inspect(module, true, Find, AnyTlk);
        Assert.Equal(ModuleKind.Plain, check.Kind);
        Assert.Equal(FindingKind.NotPrc8, Assert.Single(check.Findings).Kind);
        Assert.True(check.Blocked(force: true));
        Assert.Empty(PackSwap.Apply(module, true));
        Assert.False(module.Changed);
        Assert.True(PackSwap.Inspect(module, false, Find, AnyTlk).Done);
    }

    [Fact]
    public void A_merged_talk_table_blocks_unless_forced_and_is_then_left_alone()
    {
        InstallPack();
        using var module = ModuleFile.Open(Module("prc8_cep271_mrg", "prc8_2das"));
        var check = PackSwap.Inspect(module, true, Find, AnyTlk);
        Assert.Equal("prc8_cep271_mrg", Assert.Single(check.Findings, f => f.Kind == FindingKind.OtherTlk).Subject);
        Assert.True(check.Blocked(force: false));
        Assert.False(check.Blocked(force: true));
        Assert.Equal(["prc8_2das.hak -> prc8_2d5c.hak"], PackSwap.Apply(module, true));
        Assert.Equal("prc8_cep271_mrg", PackSwap.Inspect(module, true, Find, AnyTlk).Tlk);
    }

    [Fact]
    public void A_hak_above_the_rules_that_hides_a_changed_table_is_reported()
    {
        InstallPack();
        Hak("top", ("classes", "theirs"), ("feat", "theirs"), ("appearance", "theirs"));
        Hak("below", ("racialtypes", "theirs"));
        using var module = ModuleFile.Open(Module("prc8_consortium", "top", "prc8_2das", "below"));
        var check = PackSwap.Inspect(module, true, Find, AnyTlk);
        var shadow = Assert.Single(check.Findings, f => f.Kind == FindingKind.Shadowed);
        Assert.Equal("top", shadow.Subject);
        Assert.Equal(["classes"], shadow.Tables);      // feat is the same in the pack as in PRC8; appearance is not in the pack
        Assert.True(check.Blocked(force: false));
        Assert.False(check.Blocked(force: true));
    }

    [Fact]
    public void A_pack_that_is_not_installed_blocks()
    {
        using var module = ModuleFile.Open(Module("prc8_consortium", "prc8_2das"));
        var check = PackSwap.Inspect(module, true, Find, _ => null);
        Assert.Equal(["prc8_2d5c.hak", "prc8_cons507cls.tlk"], check.Findings.Where(f => f.Kind == FindingKind.MissingFile).Select(f => f.Subject));
        Assert.True(check.Blocked(force: false));
    }

    [Fact]
    public void An_old_module_with_one_hak_field_is_converted()
    {
        InstallPack();
        var ifo = new GffDocument { FileType = "IFO " };
        ifo.Root.Set("Mod_Hak", GffType.String, "PRC8_2DAs"u8.ToArray());
        string path = Path.Combine(_dir, "old.mod");
        File.WriteAllBytes(path, ErfArchiveTests.Build(("module", Ifo, ifo.Serialize())));
        using var module = ModuleFile.Open(path);
        Assert.Equal(ModuleKind.Prc8, PackSwap.Inspect(module, true, Find, AnyTlk).Kind);
        Assert.Equal(2, PackSwap.Apply(module, true).Count);
        var check = PackSwap.Inspect(module, true, Find, AnyTlk);
        Assert.True(check.Done);
        Assert.Equal("prc8_cons507cls", check.Tlk);
    }
}
