using OpenWinter.Aurora.Resources;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The main menu's start-up suggestion: which of CEP 1/2/3 and Project Q the game would find, and where.</summary>
public class AssetPackTests
{
    static string Make(string root, params string[] parts)
    {
        var file = Path.Combine([root, .. parts]);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "");
        return file;
    }

    static AssetPacks.Where Of(GamePaths paths, string id) => AssetPacks.Find(paths, AssetPacks.All.Single(p => p.Id == id));

    [Fact]
    public void PacksAreFoundInTheUserFolderAndTheWorkshop()
    {
        var root = Directory.CreateTempSubdirectory("openwinter-packs").FullName;
        try
        {
            var game = Path.Combine(root, "steamapps", "common", "Neverwinter Nights");
            Directory.CreateDirectory(game);
            var user = Path.Combine(root, "user");
            Make(root, "user", "hak", "cep3_core0.hak");
            string[] item = ["steamapps", "workshop", "content", "704450", "2670483287", "hak"];
            Make(root, [.. item, "cep2_core0.hak"]);
            Make(root, [.. item, "cep2da.hak"]);
            var paths = new GamePaths(game, user);

            Assert.Equal(AssetPacks.Where.Workshop, Of(paths, "cep1"));
            Assert.Equal(AssetPacks.Where.Workshop, Of(paths, "cep2"));
            Assert.Equal(AssetPacks.Where.Folder, Of(paths, "cep3"));
            Assert.Equal(AssetPacks.Where.Missing, Of(paths, "projectq"));
            Assert.Equal(["cep1", "cep2", "cep3", "projectq"], AssetPacks.Check(paths).Select(c => c.Pack.Id));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void AnyCoreHakCountsAndTheUserFolderWinsOverTheWorkshop()
    {
        var root = Directory.CreateTempSubdirectory("openwinter-packs").FullName;
        try
        {
            var game = Path.Combine(root, "steamapps", "common", "Neverwinter Nights");
            Directory.CreateDirectory(game);
            Make(root, "user", "hak", "Q_2DA.hak");   // any case, as modules name haks
            Make(root, "steamapps", "workshop", "content", "704450", "2537022106", "hak", "q_2da.hak");
            Make(root, "steamapps", "workshop", "content", "704450", "2537022106", "hak", "projectQ_Lite.hak");
            var paths = new GamePaths(game, Path.Combine(root, "user"));
            // Windows matches the exact name; elsewhere the case-blind search finds it. Either way, the user folder first.
            Assert.Equal(AssetPacks.Where.Folder, Of(paths, "projectq"));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void NothingInstalledMeansEveryPackIsMissing()
    {
        var root = Directory.CreateTempSubdirectory("openwinter-packs").FullName;
        try
        {
            var paths = new GamePaths(Path.Combine(root, "game"), Path.Combine(root, "user"));
            Assert.All(AssetPacks.Check(paths), c => Assert.Equal(AssetPacks.Where.Missing, c.Where));
            Assert.All(AssetPacks.All, p => Assert.StartsWith("https://steamcommunity.com/sharedfiles/filedetails/?id=", AssetPacks.WorkshopPage(p)));
        }
        finally { Directory.Delete(root, true); }
    }
}
