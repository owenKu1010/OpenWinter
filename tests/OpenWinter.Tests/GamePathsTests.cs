using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using Xunit;

namespace OpenWinter.Tests;

public class GamePathsTests
{
    [Fact]
    public void HaksTlksAndModulesMatchWithoutRegardToCase()
    {
        var root = Directory.CreateTempSubdirectory("openwinter-paths").FullName;
        try
        {
            var user = Path.Combine(root, "user");
            var game = Path.Combine(root, "game");
            Directory.CreateDirectory(Path.Combine(user, "hak"));
            Directory.CreateDirectory(Path.Combine(game, "data", "tlk"));
            File.WriteAllText(Path.Combine(user, "hak", "CEP2_Top.hak"), "");
            File.WriteAllText(Path.Combine(game, "data", "tlk", "MyServer.tlk"), "");
            var paths = new GamePaths(game, user);

            Assert.Equal("CEP2_Top.hak", Path.GetFileName(paths.Hak("cep2_top")), ignoreCase: true);
            Assert.True(File.Exists(paths.Hak("cep2_top")));
            Assert.True(File.Exists(paths.Tlk("myserver")));
            Assert.Null(paths.Tlk("missing"));
            Assert.Null(GamePaths.Find(Path.Combine(root, "absent"), "x.mod"));
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>
    /// Premium modules keep their haks in data/hk and a Steam subscription (CEP and the like) keeps its own in the
    /// Workshop folder; both load without being copied, and the player's own folder still comes first.
    /// </summary>
    [Fact]
    public void HaksAndTlksAreFoundInTheInstallAndTheSteamWorkshop()
    {
        var root = Directory.CreateTempSubdirectory("openwinter-paths").FullName;
        try
        {
            string Make(params string[] parts)
            {
                var file = Path.Combine([root, .. parts]);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, "");
                return Path.GetFullPath(file);
            }
            var game = Path.Combine(root, "steamapps", "common", "Neverwinter Nights");
            var user = Path.Combine(root, "user");
            string[] item = ["steamapps", "workshop", "content", "704450", "2670483287"];
            var premium = Make("steamapps", "common", "Neverwinter Nights", "data", "hk", "wc_top.hak");
            var workshop = Make([.. item, "hak", "cep2_core0.hak"]);
            var workshopTlk = Make([.. item, "tlk", "cep260.tlk"]);
            Make([.. item, "hak", "mine.hak"]);
            var mine = Make("user", "hak", "mine.hak");
            Make([.. item, "hak", "wc_top.hak"]);
            Make("steamapps", "workshop", "content", "999999", "1", "hak", "other.hak");
            var paths = new GamePaths(game, user);

            Assert.Equal(premium, Path.GetFullPath(paths.Hak("wc_top")));
            Assert.Equal(workshop, Path.GetFullPath(paths.Hak("cep2_core0")));
            Assert.Equal(workshopTlk, Path.GetFullPath(paths.Tlk("cep260")!));
            Assert.Equal(mine, Path.GetFullPath(paths.Hak("mine")));
            Assert.False(File.Exists(paths.Hak("other")));
            Assert.Equal("", paths.Hak("../mine"));
            Assert.Null(paths.Tlk("../cep260"));
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>The check behind the warning before a module starts: its haks and custom TLK that aren't installed.</summary>
    [Fact]
    public void MissingContentNamesTheHaksAndTlkAModuleLacks()
    {
        var root = Directory.CreateTempSubdirectory("openwinter-paths").FullName;
        try
        {
            var user = Path.Combine(root, "user");
            Directory.CreateDirectory(Path.Combine(user, "hak"));
            Directory.CreateDirectory(Path.Combine(user, "tlk"));
            File.WriteAllText(Path.Combine(user, "hak", "here.hak"), "");
            var paths = new GamePaths(Path.Combine(root, "game"), user);
            string Module(string name, string tlk, params string[] haks)
            {
                var folder = Path.Combine(root, name);
                Directory.CreateDirectory(folder);
                var ifo = new GffStruct().SetString("Mod_CustomTlk", tlk)
                    .SetList("Mod_HakList", [.. haks.Select(h => new GffStruct { StructType = 8 }.SetString("Mod_Hak", h))]);
                File.WriteAllBytes(Path.Combine(folder, "module.ifo"), Gff.Write(ifo, "IFO "));
                return folder;
            }

            var lacking = Module("lacking", "words", "here", "gone1", "gone2");
            Assert.Equal(["gone1", "gone2", "words.tlk"], ResMan.MissingContent(paths, lacking));
            File.WriteAllText(Path.Combine(user, "tlk", "words.tlk"), "");
            Assert.Equal(["gone1", "gone2"], ResMan.MissingContent(paths, lacking));
            Assert.Empty(ResMan.MissingContent(paths, Module("plain", "", "here")));
            Assert.Empty(ResMan.MissingContent(paths, Path.Combine(root, "absent.mod")));
            // A terminator written into the field ("ddf_zh\0", the Chinese editions of the premium modules) ends the name.
            var terminated = Module("terminated", "words\0", "here\0");
            Assert.Empty(ResMan.MissingContent(paths, terminated));
            Assert.Equal("words", ResMan.ModuleTlk(Gff.Read(File.ReadAllBytes(Path.Combine(terminated, "module.ifo")))));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void ADamagedHakStopsTheModuleUntilThePlayerAgreesToGoWithoutIt()
    {
        var root = Directory.CreateTempSubdirectory("openwinter-damaged").FullName;
        try
        {
            var user = Path.Combine(root, "user");
            Directory.CreateDirectory(Path.Combine(user, "hak"));
            var paths = new GamePaths(Path.Combine(root, "game"), user);
            var hak = Erf.Write(new List<ErfEntry> { new("thing", 2017, new byte[] { 1, 2, 3 }), new("other", 2017, new byte[] { 4 }) },
                "HAK ", 0, new Dictionary<int, string>(), new DateTime(2020, 1, 1));
            File.WriteAllBytes(Path.Combine(user, "hak", "good.hak"), hak);
            string cut = Path.Combine(user, "hak", "cut.hak");
            File.WriteAllBytes(cut, hak[..170]);    // a copy that didn't finish
            var folder = Path.Combine(root, "mod");
            Directory.CreateDirectory(folder);
            var ifo = new GffStruct().SetList("Mod_HakList", [.. new[] { "good", "cut" }.Select(h => new GffStruct { StructType = 8 }.SetString("Mod_Hak", h))]);
            File.WriteAllBytes(Path.Combine(folder, "module.ifo"), Gff.Write(ifo, "IFO "));

            var damaged = ResMan.DamagedContent(paths, folder);
            var only = Assert.Single(damaged);
            Assert.Equal((Path.GetFullPath(cut), ResMan.DamagedKind.ModuleHak), only);
            // still an error by default...
            var e = Assert.Throws<InvalidDataException>(() => ResMan.ForModule(paths, folder));
            Assert.Contains("cut.hak", e.Message);
            // ...and the module starts without that file once the player said so
            ResMan.GoWithout.Add(only.Path);
            try
            {
                using var rm = ResMan.ForModule(paths, folder);
                Assert.Equal([cut], rm.LeftOut);
                Assert.NotNull(rm.Read("thing", ResType.FromExtension("2da")));
            }
            finally { ResMan.GoWithout.Remove(only.Path); }
        }
        finally { Directory.Delete(root, true); }
    }
}
