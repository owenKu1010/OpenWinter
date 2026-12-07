using System.Text.Json;
using OpenWinter.Game.Progression;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 774 item 2: what the level-up screen sends for a mantle exchange reaches the server.</summary>
public class ForkMantleSwapChoiceTests
{
    [Fact]
    public void TheExchangedMantlesTravelWithTheLevelChoice()
    {
        var sent = new LevelChoice { Class = 1, MantleSwapPrimary = 28001, MantleSwapSecondary = 28002 };
        var got = LevelChoice.FromJson(JsonSerializer.SerializeToElement(sent.ToJson()));
        Assert.Equal(28001, got.MantleSwapPrimary);
        Assert.Equal(28002, got.MantleSwapSecondary);
    }
}
