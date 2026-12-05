using System.Text.Json;
using OpenWinter.Client.Preferences;
using OpenWinter.Content;
using Xunit;

namespace OpenWinter.Tests;

public class ForkChangelogTests
{
    [Fact]
    public void ReadsEntriesAndLeavesOutCommentsAndEmptyOnes()
    {
        var entries = ForkChangelog.Parse("# note\r\n\r\n== v0.2.0-zh.12 2026-12-10\r\n- 甲\r\n- 乙\r\n\r\n== v0.2.0-zh.11\r\n\r\n== v0.2.0-zh.10 2026-12-03\r\n- 丙\r\n");
        Assert.Equal(new[] { "v0.2.0-zh.12", "v0.2.0-zh.10" }, entries.Select(e => e.Version));
        Assert.Equal("2026-12-10", entries[0].Date);
        Assert.Equal(new[] { "甲", "乙" }, entries[0].Items);
    }

    [Fact]
    public void NotesWrittenAheadStayHiddenUntilTheirRelease()
    {
        var entries = ForkChangelog.Parse("== v0.2.0-zh.12\n- 下一版\n== v0.2.0-zh.10\n- 这一版\n== v0.2.0-zh.9\n- 上一版\n");
        Assert.Equal(new[] { "v0.2.0-zh.10", "v0.2.0-zh.9" }, ForkChangelog.UpTo(entries, "v0.2.0-zh.10").Select(e => e.Version));
    }

    [Fact]
    public void TheReleaseBeingBuiltHasItsNotes()
    {
        // Bumping ForkRelease.Current without writing its section in changelog_zh.txt fails here.
        Assert.NotNull(ForkChangelog.Of(ForkRelease.Current));
        Assert.Equal(ForkRelease.Current, ForkChangelog.UpTo(ForkChangelog.All, ForkRelease.Current).First().Version);
    }

    [Fact]
    public void TakesTheHighlightsFromAReleasesNotes()
    {
        string body = "# 说明\r\n- 不算\r\n## 更新重点\r\n- **甲**\r\n\r\n* `乙`\r\n说明文字\r\n## 下载\r\n- 也不算\r\n";
        Assert.Equal(new[] { "甲", "乙" }, ForkChangelog.Highlights(JsonSerializer.Serialize(new { tag_name = "v0.2.0-zh.11", body })));
    }

    [Fact]
    public void HighlightsAreFewAndShort()
    {
        string body = "## 更新重点\n" + string.Concat(Enumerable.Range(0, 20).Select(_ => "- " + new string('长', 200) + "\n"));
        var found = ForkChangelog.Highlights(JsonSerializer.Serialize(new { body }));
        Assert.Equal(ForkChangelog.MostHighlights, found.Length);
        Assert.All(found, f => Assert.Equal(ForkChangelog.LongestHighlight + 1, f.Length));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"body\":null}")]
    [InlineData("{\"body\":\"- 没有标题\"}")]
    [InlineData("[]")]
    [InlineData("not json")]
    public void NoHighlightsWithoutThatPart(string reply) => Assert.Empty(ForkChangelog.Highlights(reply));

    [Fact]
    public void AnotherReleaseBringsTheNoticesBack()
    {
        var s = new GameSettings();
        Assert.True(s.RearmNotices("v0.2.0-zh.10"));
        s.Interface.HideAssetPackPrompt = s.Gameplay.HideRulesNotice = s.Gameplay.HideClassPanelNotice = s.Gameplay.HidePackNotice = true;
        s.Interface.LastPromptedUpdate = "v0.2.0-zh.11";
        s.Interface.HideNotesRelease = "v0.2.0-zh.10";
        s.Interface.AutoCheckUpdates = false;

        // The same release: the ticks hold, also across saving and loading.
        s = GameSettings.FromJson(s.ToJson());
        Assert.False(s.RearmNotices("v0.2.0-zh.10"));
        Assert.True(s.Interface.HideAssetPackPrompt && s.Gameplay.HideRulesNotice && s.Gameplay.HideClassPanelNotice && s.Gameplay.HidePackNotice);

        Assert.True(s.RearmNotices("v0.2.0-zh.11"));
        Assert.False(s.Interface.HideAssetPackPrompt || s.Gameplay.HideRulesNotice || s.Gameplay.HideClassPanelNotice || s.Gameplay.HidePackNotice);
        Assert.Equal("", s.Interface.LastPromptedUpdate);
        Assert.Equal("", s.Interface.HideNotesRelease);
        Assert.False(s.Interface.AutoCheckUpdates);   // an option, not a notice
    }

    [Fact]
    public void SettingsSavedBeforeThisRearmAtTheirFirstStart()
    {
        var s = GameSettings.FromJson("{\"Gameplay\":{\"HideRulesNotice\":true,\"HideClassPanelNotice\":true,\"HidePackNotice\":true},\"Interface\":{\"HideAssetPackPrompt\":true}}");
        Assert.True(s.RearmNotices("v0.2.0-zh.11"));
        Assert.False(s.Interface.HideAssetPackPrompt || s.Gameplay.HideRulesNotice || s.Gameplay.HideClassPanelNotice || s.Gameplay.HidePackNotice);
    }
}
