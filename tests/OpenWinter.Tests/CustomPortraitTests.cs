using OpenWinter.Aurora.Resources;
using Xunit;

namespace OpenWinter.Tests;

public class CustomPortraitTests
{
    [Theory]
    [InlineData("po_f_ae1_m.tga", "po_f_ae1_")]
    [InlineData("PO_F_AE1_H.DDS", "po_f_ae1_")]
    [InlineData("myguyh.tga", "myguy")]
    [InlineData("portraits.txi", null)]
    [InlineData("readme.txt", null)]
    [InlineData("po_bad-name_m.tga", null)]
    [InlineData("po_much_too_long_namem.tga", null)]
    public void AFileNamesItsPortraitWithoutTheSizeLetter(string file, string? resref) =>
        Assert.Equal(resref, CustomPortraits.ResRef(file));

    [Fact]
    public void UserAndWorkshopPortraitsAreListedOnce()
    {
        var root = Directory.CreateTempSubdirectory("owprt").FullName;
        try
        {
            var game = Path.Combine(root, "steamapps", "common", "game");
            var user = Path.Combine(root, "user");
            var item = Path.Combine(root, "steamapps", "workshop", "content", "704450", "123", "portraits");
            Directory.CreateDirectory(game);
            Directory.CreateDirectory(Path.Combine(user, "portraits"));
            Directory.CreateDirectory(item);
            foreach (var f in new[] { "minem.tga", "mineh.tga", "po_x_s.tga" }) File.WriteAllBytes(Path.Combine(user, "portraits", f), []);
            foreach (var f in new[] { "po_ws_m.tga", "po_x_m.tga", "portraits.txi" }) File.WriteAllBytes(Path.Combine(item, f), []);
            var paths = new GamePaths(game, user);
            Assert.Equal(new[] { "mine", "po_ws_", "po_x_" }, CustomPortraits.List(paths));
            Assert.Equal(2, CustomPortraits.Folders(paths).Count());
        }
        finally { Directory.Delete(root, true); }
    }
}
