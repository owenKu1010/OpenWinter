using OpenWinter.Client.Gameplay;
using Xunit;

public class SkillRankStepTests
{
    [Theory]
    // added, up, all, current, max, cost, left -> added
    [InlineData(0, true, false, 0, 4, 1, 10, 1)]
    [InlineData(0, true, true, 0, 4, 1, 10, 4)]   // up to the cap
    [InlineData(1, true, true, 2, 8, 1, 3, 4)]    // up to the points
    [InlineData(0, true, true, 0, 4, 2, 5, 2)]    // cross-class: two points a rank, the odd point stays
    [InlineData(0, true, true, 0, 4, 2, 1, 0)]
    [InlineData(4, true, false, 0, 4, 1, 10, 4)]  // at the cap
    [InlineData(2, true, true, 5, 4, 1, 10, 2)]   // already past the cap
    [InlineData(2, true, true, 0, 4, 1, -3, 2)]   // overspent
    [InlineData(3, false, false, 2, 8, 1, 0, 2)]
    [InlineData(3, false, true, 2, 8, 1, 0, 0)]   // earlier levels' ranks stay
    [InlineData(0, false, false, 2, 8, 1, 0, 0)]
    public void Click(int added, bool up, bool all, int current, int max, int cost, int left, int expected) =>
        Assert.Equal(expected, SkillRankStep.After(added, up, all, current, max, cost, left));
}
