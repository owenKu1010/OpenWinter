using System.Text;
using OpenWinter.Aurora.Resources;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>User data folders moved elsewhere with nwn.ini's [Alias] section.</summary>
public sealed class UserFolderTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "ow-userfolders", Guid.NewGuid().ToString("N"));
    string User => Path.Combine(_root, "user");

    public UserFolderTests() => Directory.CreateDirectory(User);
    public void Dispose() => Directory.Delete(_root, true);

    string Moved(string name)
    {
        var dir = Path.Combine(_root, "搬走的 data", name);
        Directory.CreateDirectory(dir);
        return dir;
    }

    void Ini(string text, Encoding? encoding = null) => File.WriteAllBytes(Path.Combine(User, "nwn.ini"), (encoding ?? new UTF8Encoding(false)).GetBytes(text));
    GamePaths Paths => new(_root, User);

    [Fact]
    public void AliasMovesTheFolderForHaksTlksAndModules()
    {
        File.WriteAllText(Path.Combine(Moved("hak"), "big.hak"), "");
        File.WriteAllText(Path.Combine(Moved("tlk"), "big.tlk"), "");
        Ini($"[Display]\r\nHAK=C:\\nowhere\r\n[Alias]\r\nHAK={Moved("hak")}\r\nTLK={Moved("tlk")}{Path.DirectorySeparatorChar}\r\nMODULES={Moved("modules")}\r\n[Other]\r\nSAVES={Moved("saves")}\r\n");
        Assert.Equal(Path.Combine(Moved("hak"), "big.hak"), Paths.Hak("big"));
        Assert.Equal(Path.Combine(Moved("tlk"), "big.tlk"), Paths.Tlk("big"));
        Assert.Equal(Moved("modules"), Paths.UserFolder("modules"));
        Assert.True(Paths.IsModulePath(Path.Combine(Moved("modules"), "a.mod")));
        Assert.Equal(Path.Combine(User, "saves"), Paths.UserFolder("saves")); // another section's key is no alias
    }

    [Theory]
    [InlineData(936)]
    [InlineData(65001)]
    public void ReadsAChinesePathInEitherEncoding(int codePage)
    {
        var folder = Path.Combine(_root, "无冬之夜数据", "modules");
        Directory.CreateDirectory(folder);
        Ini($"[Alias]\r\nMODULES={folder}\r\n", codePage == 936 ? CodePagesEncodingProvider.Instance.GetEncoding(936) : null);
        Assert.Equal(folder, Paths.UserFolder("modules"));
    }

    [Fact]
    public void AMissingOrRelativeFolderKeepsTheUsualPlace()
    {
        Ini($"[Alias]\r\nHAK={Path.Combine(_root, "gone")}\r\nMODULES=modules\r\n");
        Assert.Equal(Path.Combine(User, "hak"), Paths.UserFolder("hak"));
        Assert.Equal(Path.Combine(User, "modules"), Paths.UserFolder("modules"));
    }

    [Fact]
    public void Hd0MovesTheFoldersThatHaveNoAliasOfTheirOwn()
    {
        var modules = Moved("modules");
        Ini($"[Alias]\r\nHD0={Path.GetDirectoryName(modules)}\r\n");
        Assert.Equal(modules, Paths.UserFolder("modules"));
    }

    [Fact]
    public void NoIniKeepsTheUsualPlace() => Assert.Equal(Path.Combine(User, "hak"), Paths.UserFolder("hak"));
}
