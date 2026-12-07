using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Where picked legacy abilities land on the slots of levels 5 to 20 (Weapons of Legacy ch.4).</summary>
public class LegacyDiscoveryTests
{
    static int[] Levels(string lists) => LegacyDiscovery.Place(lists).Select(p => p.Level).ToArray();

    [Fact]
    public void A_bigger_list_takes_the_slots_before_it_too()
    {
        Assert.Equal([5, 7, 10], Levels("ABC"));
    }

    [Fact]
    public void A_higher_list_waits_for_its_tier_and_a_lower_one_takes_one_slot()
    {
        Assert.Equal([5, 11, 12, 17], Levels("ADCG"));
    }

    [Fact]
    public void An_ability_does_not_cross_into_the_next_tier()
    {
        var placed = LegacyDiscovery.Place("AAAAAC");
        Assert.Equal(0, placed[^1].Level);
        Assert.NotEqual("", placed[^1].Problem);
    }

    [Theory]
    [InlineData('A', false, 0, 1)]
    [InlineData('A', false, 1, 0)]
    [InlineData('C', true, 2, 2)]
    [InlineData('G', true, 3, 4)]
    [InlineData('H', false, 2, 4)]
    [InlineData('I', false, 8, 2)]
    [InlineData('H', true, 8, 2)]
    public void Enhancement_abilities_follow_the_chapter_tables(char list, bool armour, int current, int gain)
    {
        Assert.Equal(gain, LegacyDiscovery.EnhancementGain(list, armour, current));
    }

    [Fact]
    public void Nothing_fits_after_level_twenty()
    {
        Assert.Equal([19, 20, 0], Levels("IAA"));
    }
}
