using OpenWinter.Client.Gameplay;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The line naming the metamagic chosen in the prepare view.</summary>
public class MetaCaptionTests
{
    static string? Name(int meta) => meta switch { 1 => "empower", 16384 => "chain", 64 => "persistent", _ => null };

    [Theory]
    [InlineData(new int[] { 1 }, "empower")]
    [InlineData(new int[] { 16384 }, "chain")]                  // not one of the six original ones
    [InlineData(new int[] { 1, 64 }, "empower, persistent")]    // two together
    [InlineData(new int[] { 777 }, "")]                         // a value nobody named: no name, no crash
    [InlineData(new int[0], "")]
    public void NamesWhatIsChosen(int[] picks, string expected) => Assert.Equal(expected, MetaCaption.Of(picks, Name));
}
