using OpenWinter.Client.Preferences;
using Xunit;

namespace OpenWinter.Tests;

public class UpdateChannelSettingsTests
{
    [Fact]
    public void StartsOnTheStableChannelAndKeepsTheDevChoice()
    {
        var settings = new GameSettings();
        Assert.Equal("", settings.Interface.UpdateChannel);
        settings.Interface.UpdateChannel = "dev";
        Assert.Equal("dev", settings.Clone().Interface.UpdateChannel);
        Assert.Equal("dev", GameSettings.FromJson(settings.ToJson()).Interface.UpdateChannel);
    }

    [Fact]
    public void StartUpPromptAsksOncePerNewerVersion()
    {
        Assert.True(new GameSettings().Interface.AutoCheckUpdates);
        Assert.True(OpenWinter.Content.ForkRelease.ShouldPrompt("v0.2.0-zh.6", "v0.2.0-zh.5", ""));
        Assert.False(OpenWinter.Content.ForkRelease.ShouldPrompt("v0.2.0-zh.6", "v0.2.0-zh.5", "v0.2.0-zh.6"));
        Assert.False(OpenWinter.Content.ForkRelease.ShouldPrompt("v0.2.0-zh.5", "v0.2.0-zh.5", ""));
        Assert.True(OpenWinter.Content.ForkRelease.ShouldPrompt("v0.2.0-zh.7", "v0.2.0-zh.5", "v0.2.0-zh.6"));
    }
}
