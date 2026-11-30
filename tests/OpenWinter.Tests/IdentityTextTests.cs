using OpenWinter.Client.Gameplay;
using OpenWinter.Content;
using Xunit;

namespace OpenWinter.Tests;

public class IdentityTextTests
{
    [Fact]
    public void AlignmentIsTranslatedRaceIsNot() =>
        Assert.Equal(["人类, 守序中立", "战士 (1)"], IdentityText.Lines("人类", "Lawful Neutral", ["战士 (1)"], s => s == "Lawful Neutral" ? "守序中立" : "?"));

    // The box holds the race line and two class lines; a third class line runs into the Strength row.
    [Theory]
    [InlineData(1, 1), InlineData(2, 2), InlineData(3, 2), InlineData(4, 2)]
    public void ClassesUseAtMostTwoLinesUpToFour(int classes, int lines) =>
        Assert.Equal(lines, IdentityText.ClassLines(Enumerable.Range(0, classes).Select(i => $"C{i}").ToList()).Count());

    [Fact]
    public void ShippedChineseTableHasEveryAlignment()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "localization", "cn.tsv"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var table = UiStrings.Parse(File.ReadLines(Path.Combine(dir.FullName, "localization", "cn.tsv")));
        string[] law = ["Lawful", "Neutral", "Chaotic"], good = ["Good", "Neutral", "Evil"];
        foreach (var a in law)
            foreach (var b in good)
                Assert.Contains(a == "Neutral" && b == "Neutral" ? "True Neutral" : $"{a} {b}", table.Keys);
    }
}
