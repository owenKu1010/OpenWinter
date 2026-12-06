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

    [Theory]
    [InlineData("moon_3", "3")]
    [InlineData("MOONC_7_l", "7")]
    [InlineData("moon_0_xl.png", "0")]
    public void AMoonNameGivesTheMoonSet(string name, string code)
    {
        Assert.True(PackIconNames.Parse(name, out var set, out var got));
        Assert.Equal(("moon", code), (set.Folder, got));
    }

    [Fact]
    public void TheXlSizeIsForNinetySixPixelsAndMore()
    {
        Assert.Equal("_l", PackIconNames.SizeSuffix(95));
        Assert.Equal("_xl", PackIconNames.SizeSuffix(96));
        Assert.Equal("_xl", PackIconNames.SizeSuffix(128));
        Assert.Equal("_s", PackIconNames.SizeSuffix(16));
        Assert.Equal("", PackIconNames.SizeSuffix(22));
    }

    [Fact]
    public void TheMoonsFilesFollowThePhaseTheColourSettingAndAFullMoon()
    {
        // silhouettes first unless colour is chosen; the other set follows; a full-moon day adds the ring (its own name, no colour pair)
        var plain = PackIconNames.MoonFiles(3, colour: false, full: false, pixels: 22);
        Assert.Equal(new[] { "moon_3", "moonc_3" }, plain.Phase);
        Assert.Empty(plain.Ring);
        var colour = PackIconNames.MoonFiles(4, colour: true, full: true, pixels: 64);
        Assert.Equal(new[] { "moonc_4_l", "moonc_4", "moon_4_l", "moon_4" }, colour.Phase);
        Assert.Equal(new[] { "moon_full_ring_l", "moon_full_ring" }, colour.Ring);
        Assert.Equal(new[] { "moon_full_ring_xl", "moon_full_ring" }, PackIconNames.MoonFiles(4, false, true, 128).Ring);
        // a phase outside 0-7 wraps round
        Assert.Equal("moon_7", PackIconNames.MoonFiles(-1, false, false, 22).Phase[0]);
        Assert.Equal("moon_1", PackIconNames.MoonFiles(9, false, false, 22).Phase[0]);
    }

    [Fact]
    public void TheCharacterScreensAgeRangeGrowsByTheBiggestPickedScale()
    {
        // request 476 (AgeScale lives with the other Godot-free gameplay logic)
        var rows = new[] { new AgeScale.Row(new[] { 3841, 3842 }, 5), new AgeScale.Row(new[] { 3851 }, 10) };
        Assert.Equal(1, AgeScale.Mult(rows, new[] { 12 }));
        Assert.Equal(5, AgeScale.Mult(rows, new[] { 12, 3842 }));
        Assert.Equal(10, AgeScale.Mult(rows, new[] { 3842, 3851 }));            // the biggest, not the product
        Assert.Equal(1, AgeScale.Mult(null, new[] { 3851 }));                   // an older server sends no scales
        var same = AgeScale.Apply((16, 70, new[] { 35, 53, 70 }), 1);
        Assert.Equal((16, 70), (same.Min, same.Max));
        Assert.Equal(new[] { 35, 53, 70 }, same.Stages);
        var big = AgeScale.Apply((16, 70, new[] { 35, 53, 70 }), 10);
        Assert.Equal((160, 700), (big.Min, big.Max));
        Assert.Equal(new[] { 350, 530, 700 }, big.Stages);
    }
}
