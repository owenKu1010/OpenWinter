using System.Text;
using OpenWinter.Editor.Conversion;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public sealed class PackEditionTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("ow-edition-tests").FullName;
    const ushort Ifo = 2014, TwoDa = 2017;

    static PackEditionTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public void Dispose() => Directory.Delete(_root, true);

    string User => Path.Combine(_root, "user");
    string Modules => Path.Combine(User, "modules");
    string Game => Path.Combine(_root, "game");

    InstalledFiles Files => new(
        name => Existing(Path.Combine(User, "hak", name + ".hak")),
        name => Existing(Path.Combine(User, "tlk", name + ".tlk")),
        _ => null);

    static string? Existing(string path) => File.Exists(path) ? path : null;

    void InstallPack()
    {
        Directory.CreateDirectory(Path.Combine(User, "hak"));
        Directory.CreateDirectory(Path.Combine(User, "tlk"));
        foreach (var (name, table) in new[] { (PackSwap.BaseHak, "old"), (PackSwap.PackHak, "new"), ("prc8_scripts", "same") })
            File.WriteAllBytes(Path.Combine(User, "hak", name + ".hak"), ErfArchiveTests.Build(("classes", TwoDa, Encoding.ASCII.GetBytes(table))));
        foreach (var name in new[] { PackSwap.BaseTlk, PackSwap.PackTlk })
            File.WriteAllBytes(Path.Combine(User, "tlk", name + ".tlk"), "TLK V3.0"u8.ToArray());
        foreach (var file in Directory.EnumerateFiles(User, "*", SearchOption.AllDirectories))
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-2));
    }

    static string Module(string folder, string file, bool prc8 = true, bool pack = false)
    {
        string[] haks = prc8 ? [pack ? PackSwap.PackHak : PackSwap.BaseHak, "prc8_scripts"] : [];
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
        ifo.Root.Set("Mod_CustomTlk", GffType.String, Encoding.Latin1.GetBytes(!prc8 ? "" : pack ? PackSwap.PackTlk : PackSwap.BaseTlk));
        if (prc8) ifo.Root.Set("Mod_OnModLoad", GffType.ResRef, "hif_onmoduleload"u8.ToArray());
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, file);
        File.WriteAllBytes(path, ErfArchiveTests.Build(("module", Ifo, ifo.Serialize())));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-1));
        return path;
    }

    EditionPlan Plan(string module) => PackEdition.Plan(Modules, Game, module, Files);
    EditionResult Build(EditionPlan plan) => PackEdition.Build(name => Path.Combine(User, name), plan, Files);
    ModuleKind KindOf(string path)
    {
        using var module = ModuleFile.Open(path);
        return Prc8Install.Inspect(module, Files.Hak, Files.Tlk, Files.Erf).Kind;
    }

    [Fact]
    public void A_campaign_chapter_takes_its_whole_campaign_into_one_folder()
    {
        InstallPack();
        string nwm = Path.Combine(Game, "data", "nwm");
        var originals = new[] { "Prelude", "Chapter1", "Chapter1E", "XP1-Interlude", "XP2_Chapter1" }.Select(n => Module(nwm, n + ".nwm")).ToList();
        var before = originals.Select(File.ReadAllBytes).ToList();

        var plan = Plan(originals[1]);
        Assert.Equal(Path.Combine(Modules, "owpack", "oc"), plan.Folder);
        Assert.Equal(["Chapter1.mod", "Chapter1E.mod", "Prelude.mod"], plan.Members.Select(m => Path.GetFileName(m.Target)).Order(StringComparer.Ordinal));

        var result = Build(plan);
        Assert.Null(result.Problem);
        Assert.Equal(3, result.Written);
        Assert.Equal(Path.Combine(plan.Folder, "Chapter1.mod"), result.Play);
        Assert.All(plan.Members, m => Assert.Equal(ModuleKind.Pack, KindOf(m.Target)));
        Assert.Equal(before, originals.Select(File.ReadAllBytes));
        Assert.Empty(Directory.GetFiles(plan.Folder, "*.new"));

        // The game folder as a config writes it, with forward slashes, finds the same chapters.
        Assert.Equal(plan.Members.Count, PackEdition.Plan(Modules, Game.Replace('\\', '/') + "/", originals[1].Replace('\\', '/'), Files).Members.Count);

        // The second time nothing is made; a source newer than its copy is made again.
        Assert.Equal(0, Build(plan).Written);
        File.SetLastWriteTimeUtc(originals[0], DateTime.UtcNow.AddMinutes(5));
        Assert.Equal(1, Build(plan).Written);

        // A copy is played as it is.
        var again = Plan(result.Play!);
        Assert.Equal(result.Play, Build(again).Play);
    }

    [Fact]
    public void A_series_goes_together_and_other_editions_of_it_stay_out()
    {
        InstallPack();
        string first = Module(Modules, "Shadowlords 1 - The Message [PRC8][CN].mod");
        Module(Modules, "Shadowlords 2 - Hills Edge [PRC8][CN].mod");
        Module(Modules, "Shadowlords 3 - Skull Gorge [PRC8].mod");
        Module(Modules, "Kingmaker [PRC8].mod");

        var plan = Plan(first);
        Assert.Equal(Path.Combine(Modules, "owpack", "Shadowlords"), plan.Folder);
        Assert.Equal(2, plan.Members.Count);
        Assert.Equal(2, Build(plan).Written);

        string prophet = Module(Modules, "Prophet - CH0 - It Cannot Be Denied [PRC8][CN].mod");
        Module(Modules, "Prophet - CH1 - By the Will of Kings and Mortals [PRC8][CN].mod");
        Assert.Equal(2, Plan(prophet).Members.Count);
        string saga = Module(Modules, "The Aielund Saga Act I - Nature Abhors a Vacuum [PRC8].mod");
        Module(Modules, "The Aielund Saga Act IV - Aielund Finale [PRC8].mod");
        Assert.Equal(2, Plan(saga).Members.Count);
    }

    [Fact]
    public void A_dlc_without_prc8_is_taken_from_its_chinese_prc8_edition()
    {
        InstallPack();
        string dlc = Module(Path.Combine(Game, "data", "nwm"), "Neverwinter Nights - Doom of Icewind Dale.nwm", prc8: false);
        Module(Modules, "Doom of Icewind Dale [PRC8].mod");
        string chinese = Module(Path.Combine(Game, "data", "mod"), "Doom of Icewind Dale PRC8 CN.mod");
        Module(Path.Combine(Game, "data", "mod"), "Witchs Wake PRC8 CN.mod");

        var plan = Plan(dlc);
        Assert.Equal(chinese, Assert.Single(plan.Members).Source);
        var result = Build(plan);
        Assert.Equal(Path.Combine(Modules, "owpack", "Doom of Icewind Dale PRC8 CN", "Doom of Icewind Dale PRC8 CN.mod"), result.Play);

        string wake = Module(Path.Combine(Game, "data", "mod"), "Witch's Wake.mod", prc8: false);
        Assert.EndsWith("Witchs Wake PRC8 CN.mod", Plan(wake).Entry.Source);
    }

    [Fact]
    public void A_module_with_the_pack_already_is_started_itself()
    {
        InstallPack();
        string path = Module(Modules, "OW_Academy.mod", pack: true);
        var result = Build(Plan(path));
        Assert.Equal(path, result.Play);
        Assert.Equal(0, result.Written);
        Assert.False(Directory.Exists(Path.Combine(Modules, "owpack")));
    }

    [Fact]
    public void One_chapter_that_cannot_be_converted_leaves_no_copy()
    {
        InstallPack();
        string nwm = Path.Combine(Game, "data", "nwm");
        string first = Module(nwm, "XP2_Chapter1.nwm");
        File.WriteAllBytes(Path.Combine(nwm, "XP2_Chapter2.nwm"), [1, 2, 3]);

        var plan = Plan(first);
        var result = Build(plan);
        Assert.Null(result.Play);
        Assert.NotNull(result.Problem);
        Assert.False(Directory.Exists(plan.Folder) && Directory.EnumerateFiles(plan.Folder).Any());
    }
}
