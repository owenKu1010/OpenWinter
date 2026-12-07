using OpenWinter.Client.UI.Nui.Model;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The soulmeld window's reading of the engine's "incarnum-state" (專案資料/暫存/A12-魂能窗協定.md).</summary>
public class IncarnumStateTests
{
    const string Sample = IncarnumState.Sample;

    [Fact]
    public void TheWindowReadsExpandedCapacityShapeSoulmeldAndShareSoulmeld()
    {
        var s = IncarnumState.Parse("""
        {"enabled":true,"canShape":true,"expandedCount":1,"share":false,
         "shaped":[{"meld":3,"label":"a","name":"A","cls":76,"chakra":["Waist"],"links":[],"essentia":0,"capacity":3,"dc":10,"save":false,"expanded":true}],
         "choose":[{"feat":28266,"name":"Shape Soulmeld"}],
         "allMelds":[{"feat":28266,"melds":[{"meld":5,"label":"b","name":"B"},{"meld":6,"label":"c","name":"C"}]}]}
        """);
        Assert.Equal(1, s.ExpandedCount);
        Assert.True(s.Melds[0].Expanded);
        Assert.False(s.Share);
        var ch = Assert.Single(s.Choose);
        Assert.Equal(28266, ch.Feat);
        Assert.Equal(new[] { 5, 6 }, ch.Melds.Select(m => m.Meld));
        // An older server: no checkbox, no share, nothing to choose.
        var old = IncarnumState.Parse(Sample);
        Assert.Equal(0, old.ExpandedCount);
        Assert.Null(old.Share);
        Assert.Empty(old.Choose);
    }

    [Fact]
    public void TheSoulmeldWindowReadsTheEnginesState()
    {
        var s = IncarnumState.Parse(Sample);
        Assert.True(s.Enabled);
        Assert.Equal(7, s.Pool);
        Assert.Equal(1, s.Damage);
        Assert.Single(s.Classes);
        Assert.Equal(new[] { "Crown", "Feet", "Palm" }, s.Classes[0].Chakras);
        Assert.Equal(2, s.Melds.Count);
        Assert.Equal(new[] { "Crown" }, s.Melds[1].Links);
        Assert.True(s.Melds[1].Save);
        Assert.Single(s.Acts);
        Assert.True(s.Acts[0].Aimed);
        Assert.Equal("F28207", s.Others[0].Name);
        Assert.True(s.Detect);
        Assert.Contains(s.Activated, x => x.Kind == "Smite" && x.Left == 2);
        Assert.Equal(5, s.Melds.Sum(m => m.Essentia) + s.Others.Sum(o => o.Essentia));

        // Off, or an older server without acts, still reads; links sent as "Crown|Totem" read too.
        Assert.False(IncarnumState.Parse("""{"enabled":false}""").Enabled);
        Assert.Empty(IncarnumState.Parse("""{"enabled":true,"pool":2}""").Acts);
        Assert.Equal(new[] { "Crown", "Totem" }, IncarnumState.Parse("""{"enabled":true,"shaped":[{"links":"Crown|Totem"}]}""").Melds[0].Links);
    }

    [Fact]
    public void AGreyedSoulmeldSaysWhy()
    {
        var s = IncarnumState.Parse(Sample);
        var taken = new HashSet<string>(["Waist", "Crown"], StringComparer.OrdinalIgnoreCase);
        var robe = s.Choices.First(a => a.Meld == 9);
        var horn = s.Choices.First(a => a.Meld == 11);
        var helm = s.Choices.First(a => a.Meld == 12);
        Assert.Equal("Every chakra it can take already holds a soulmeld.", s.WhyNot(robe, taken, 2));
        Assert.Equal("Your alignment or level does not suit it yet.", s.WhyNot(horn, taken, 2));
        Assert.Equal("", s.WhyNot(helm, taken, 2));
        Assert.Equal("No room for more soulmelds.", s.WhyNot(helm, taken, 3));
        Assert.Equal("You have shaped today: rest first.", (s with { CanShape = false }).WhyNot(helm, taken, 2));
    }
}
