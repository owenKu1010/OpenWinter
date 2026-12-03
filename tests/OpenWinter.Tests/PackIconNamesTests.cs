using OpenWinter.Client.Gameplay;
using OpenWinter.Client.Preferences;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 336: the icons the client ships itself (template icons tm_ / tmc_ in Assets/ui/template).</summary>
public class PackIconNamesTests
{
    [Theory]
    [InlineData("tm_claws", "claws")]
    [InlineData("TMC_Claws", "claws")]
    [InlineData("tm_halfdragon_s", "halfdragon")]
    [InlineData("tmc_vampire_l.png", "vampire")]
    public void ANameGivesItsSetAndCode(string name, string code)
    {
        Assert.True(PackIconNames.Parse(name, out var set, out var got));
        Assert.Equal(("template", code), (set.Folder, got));
    }

    [Theory]
    [InlineData("ife_x2claw")]
    [InlineData("tm_")]
    [InlineData("tmx_claws")]
    [InlineData("")]
    [InlineData(null)]
    public void OtherNamesAreNotTheirs(string? name) => Assert.False(PackIconNames.Handles(name));

    [Fact]
    public void TheChosenSetComesFirstThenTheOtherAndTheSizeBeforeThe32Pixel()
    {
        PackIconNames.Parse("tm_bite", out var set, out var code);
        Assert.Equal(new[] { "tm_bite_s", "tm_bite", "tmc_bite_s", "tmc_bite" }, PackIconNames.Candidates(set, code, colour: false, pixels: 16));
        Assert.Equal(new[] { "tmc_bite", "tm_bite" }, PackIconNames.Candidates(set, code, colour: true, pixels: 32));
        Assert.Equal(new[] { "tmc_bite_l", "tmc_bite", "tm_bite_l", "tm_bite" }, PackIconNames.Candidates(set, code, colour: true, pixels: 64));
        Assert.Equal(new[] { "tm_bite", "tmc_bite" }, PackIconNames.Candidates(set, code, colour: false, pixels: 0));
    }

    [Fact]
    public void SilhouettesUnlessThePlayerChoseColour()
    {
        Assert.False(new GameSettings().Interface.ColourIcons);
        var s = new GameSettings();
        s.Interface.ColourIcons = true;
        Assert.True(GameSettings.FromJson(s.ToJson()).Interface.ColourIcons);
    }
}
