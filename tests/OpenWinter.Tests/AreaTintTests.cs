using OpenWinter.Client.Gameplay;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The colour of a spell's area indicator.</summary>
public class AreaTintTests
{
    [Theory]
    [InlineData(1, AreaTint.HarmsEnemies)]    // Firebrand, the game's own table
    [InlineData(2, AreaTint.HarmsEnemies)]    // Firebrand, PRC8's table
    [InlineData(18, AreaTint.HarmsEnemies)]   // Fire Storm, PRC8's table (on the caster)
    [InlineData(5, AreaTint.HarmsEnemies)]    // Prayer
    [InlineData(6, AreaTint.HarmsEnemies)]    // Prayer, PRC8's table
    [InlineData(3, AreaTint.HarmsEveryone)]   // Fireball
    [InlineData(19, AreaTint.HarmsEveryone)]  // Burning Hands
    [InlineData(11, AreaTint.HarmsEveryone)]
    [InlineData(4, AreaTint.HelpsAllies)]     // Bless
    [InlineData(20, AreaTint.HelpsAllies)]
    [InlineData(0, AreaTint.Neutral)]
    [InlineData(16, AreaTint.Neutral)]
    public void OnlyFriendlyFireWarns(int flags, AreaTint expected) => Assert.Equal(expected, AreaTints.For(flags));
}
