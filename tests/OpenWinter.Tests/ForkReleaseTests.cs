using OpenWinter.Content;
using Xunit;

namespace OpenWinter.Tests;

public class ForkReleaseTests
{
    [Theory]
    [InlineData("v0.2.0-zh.2", "v0.2.0-zh.1", true)]
    [InlineData("v0.2.0-zh.14.1", "v0.2.0-zh.14", true)]
    [InlineData("v0.2.0-zh.14", "v0.2.0-zh.14.1", false)]
    [InlineData("v0.2.0-zh.15", "v0.2.0-zh.14.1", true)]
    [InlineData("v0.2.0-zh.14.1", "v0.2.0-zh.14.1", false)]
    [InlineData("v0.2.0-zh.14.2", "v0.2.0-zh.14.1", true)]
    [InlineData("v0.2.0-zh.10", "v0.2.0-zh.9", true)]
    [InlineData("v0.3.0-zh.1", "v0.2.0-zh.9", true)]
    [InlineData("v0.2.0-zh.2", "v0.2.0-zh.2", false)]
    [InlineData("v0.2.0-zh.1", "v0.2.0-zh.2", false)]
    public void ComparesTagsByTheirNumbers(string tag, string than, bool newer) => Assert.Equal(newer, ForkRelease.IsNewer(tag, than));

    [Theory]
    [InlineData("v0.2.0-zh.5-dev.2", "v0.2.0-zh.5-dev.1", true)]
    [InlineData("v0.2.0-zh.5", "v0.2.0-zh.5-dev.9", true)]     // the finished release beats its dev builds
    [InlineData("v0.2.0-zh.5-dev.9", "v0.2.0-zh.5", false)]
    [InlineData("v0.2.0-zh.5-dev.1", "v0.2.0-zh.4", true)]
    [InlineData("v0.2.0-zh.6-dev.1", "v0.2.0-zh.5", true)]
    [InlineData("v0.2.0-zh.5-dev.2", "v0.2.0-zh.5-test1", true)]
    [InlineData("v0.2.0-zh.5-dev.1", "v0.2.0-zh.5-dev.1", false)]
    public void DevBuildsComeBeforeTheirFinishedRelease(string tag, string than, bool newer) => Assert.Equal(newer, ForkRelease.IsNewer(tag, than));

    [Theory]
    [InlineData("whiteku", true)]
    [InlineData("  WhiteKu ", true)]
    [InlineData("白古", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("whiteku2", false)]
    [InlineData("white ku", false)]
    [InlineData(null, false)]
    public void TheDevCode(string? code, bool accepted) => Assert.Equal(accepted, ForkRelease.IsDevCode(code));

    [Fact]
    public void DevTagsAreReadOnlyOnTheDevChannel()
    {
        const string dev = """{"tag_name":"v0.2.0-zh.5-dev.3"}""";
        Assert.Null(ForkRelease.TagOf(dev));
        Assert.Equal("v0.2.0-zh.5-dev.3", ForkRelease.TagOf(dev, allowDev: true));
        Assert.Equal("v0.2.0-zh.4", ForkRelease.TagOf("""{"tag_name":"v0.2.0-zh.4"}""", allowDev: true));
        Assert.Null(ForkRelease.TagOf("""{"tag_name":"v0.2.0-zh.5-dev.3-x"}""", allowDev: true));
        Assert.Null(ForkRelease.TagOf("""{"tag_name":"v0.2.0-zh.5-evil.3"}""", allowDev: true));
    }

    const string List = """
        [
          {"tag_name":"v0.2.0-zh.4","draft":false,"prerelease":false},
          {"tag_name":"v0.2.0-zh.5-dev.2","draft":false,"prerelease":true},
          {"tag_name":"v0.2.0-zh.5-dev.3","draft":true,"prerelease":true},
          {"tag_name":"v9.9.9","draft":false},
          {"tag_name":"v0.2.0-zh.5-dev.1","draft":false,"prerelease":true},
          "junk", 7
        ]
        """;

    [Fact]
    public void PicksTheNewestReleaseOfTheChannel()
    {
        // Drafts are skipped, foreign tags ignored; the stable channel never sees a dev build.
        Assert.Equal("v0.2.0-zh.5-dev.2", ForkRelease.TagOf(ForkRelease.PickLatest(List, includeDev: true)!, allowDev: true));
        Assert.Equal("v0.2.0-zh.4", ForkRelease.TagOf(ForkRelease.PickLatest(List, includeDev: false)!));
        const string finished = """[{"tag_name":"v0.2.0-zh.5-dev.4"},{"tag_name":"v0.2.0-zh.5"},{"tag_name":"v0.2.0-zh.4"}]""";
        Assert.Equal("v0.2.0-zh.5", ForkRelease.TagOf(ForkRelease.PickLatest(finished, includeDev: true)!, allowDev: true));
        Assert.Null(ForkRelease.PickLatest("[]", includeDev: true));
        Assert.Null(ForkRelease.PickLatest("""{"message":"Not Found"}""", includeDev: true));
        Assert.Null(ForkRelease.PickLatest("nope", includeDev: true));
    }

    [Fact]
    public void ADevBuildIsInstalledFromAnAddressBuiltFromItsTag()
    {
        string digest = "sha256:" + new string('a', 64);
        string release = $$"""
            {"tag_name":"v0.2.0-zh.5-dev.2","assets":[{"name":"OpenWinter-ZH-0.2.0-zh.5-dev.2-windows-x64.zip","size":1000,"digest":"{{digest}}",
              "browser_download_url":"https://evil.invalid/x.zip"}]}
            """;
        Assert.Null(ForkUpdate.AssetOf(release));
        var asset = ForkUpdate.AssetOf(release, allowDev: true)!;
        Assert.Equal("https://github.com/owenKu1010/OpenWinter/releases/download/v0.2.0-zh.5-dev.2/OpenWinter-ZH-0.2.0-zh.5-dev.2-windows-x64.zip", asset.Url);
        Assert.Equal(new string('a', 64), asset.Sha256);
    }

    [Fact]
    public void ReadsOnlyThisForksTags()
    {
        Assert.Equal("v0.2.0-zh.3", ForkRelease.TagOf("""{"tag_name":"v0.2.0-zh.3","html_url":"https://example.invalid/"}"""));
        Assert.Null(ForkRelease.TagOf("""{"tag_name":"v0.3.0"}"""));
        Assert.Null(ForkRelease.TagOf("""{"tag_name":"v0.2.0-zh.3 <script>"}"""));
        Assert.Null(ForkRelease.TagOf("""{"message":"Not Found"}"""));
        Assert.Null(ForkRelease.TagOf("[]"));
        Assert.Null(ForkRelease.TagOf("not json"));
        Assert.Matches(@"^v\d+\.\d+\.\d+-zh\.\d+(\.\d+)?(-dev\.\d+)?$", ForkRelease.Current);   // a test build is a dev pre-release
    }
}
