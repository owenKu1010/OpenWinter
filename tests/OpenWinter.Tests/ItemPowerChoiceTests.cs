using OpenWinter.Client.Gameplay;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>What pressing an item shortcut does when the item has several powers.</summary>
public class ItemPowerChoiceTests
{
    [Theory]
    [InlineData(false, -1, 2, true)]    // a staff with two spells, dragged whole from the inventory
    [InlineData(false, -1, 5, true)]
    [InlineData(false, -1, 1, false)]   // one power: use it
    [InlineData(false, -1, 0, false)]   // none: equip or unequip
    [InlineData(false, 1, 3, false)]    // a power picked from the item's ring: use exactly that one
    [InlineData(false, 0, 3, false)]
    [InlineData(true, -1, 3, false)]    // an equipment pair equips, whatever it carries
    public void OnlyAWholeItemWithSeveralPowersAsks(bool paired, int prop, int powers, bool asks)
        => Assert.Equal(asks, ItemPowerChoice.Asks(paired, prop, powers));
}
