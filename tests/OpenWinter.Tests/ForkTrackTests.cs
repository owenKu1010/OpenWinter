using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The DC to follow tracks (Player's Handbook, Survival): ground, group size, creature size and light.</summary>
public class ForkTrackTests
{
    [Theory]
    [InlineData(15, 1, SkillIds.SizeMedium, false, false, 15)]
    [InlineData(15, 6, SkillIds.SizeMedium, false, false, 13)]     // one less for every three
    [InlineData(15, 1, SkillIds.SizeTiny, false, false, 17)]
    [InlineData(15, 1, SkillIds.SizeSmall, false, false, 16)]
    [InlineData(15, 1, SkillIds.SizeLarge, false, false, 14)]
    [InlineData(15, 1, SkillIds.SizeHuge, false, false, 13)]
    [InlineData(20, 1, SkillIds.SizeMedium, false, true, 23)]      // hard ground, seen by moonlight
    [InlineData(10, 1, SkillIds.SizeMedium, true, true, 10)]       // smelled, so the light does not matter
    public void TheDcFollowsTheBook(int ground, int count, int size, bool scent, bool dark, int dc) =>
        Assert.Equal(dc, SkillSystem.TrackDc(ground, count, size, scent, dark));
}
