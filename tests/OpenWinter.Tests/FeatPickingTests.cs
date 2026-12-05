using OpenWinter.Client.Gameplay;
using Xunit;

public class FeatPickingTests
{
    // 1, 2 are general only; 11, 12 bonus only; 21, 22 both.
    static readonly int[] General = [1, 2, 21, 22], Bonus = [11, 12, 21, 22];

    [Theory]
    // feat, chosen, general slots, bonus slots -> offered
    [InlineData(1, new int[0], 1, 1, true)]
    [InlineData(11, new int[0], 1, 1, true)]
    [InlineData(12, new[] { 11 }, 1, 1, false)]      // the bonus slot is used
    [InlineData(1, new[] { 11 }, 1, 1, true)]
    [InlineData(21, new[] { 11 }, 1, 1, true)]       // takes the general slot
    [InlineData(2, new[] { 1 }, 1, 1, false)]        // the general slot is used
    [InlineData(11, new[] { 1 }, 1, 1, true)]
    [InlineData(21, new[] { 1 }, 1, 1, true)]        // takes the bonus slot
    [InlineData(1, new[] { 21 }, 1, 1, true)]        // the feat taken moves to the other slot
    [InlineData(11, new[] { 21 }, 1, 1, true)]
    [InlineData(22, new[] { 21 }, 1, 1, true)]
    [InlineData(1, new[] { 21, 22 }, 1, 1, false)]   // both slots used
    [InlineData(1, new[] { 11, 21 }, 1, 1, false)]
    [InlineData(11, new int[0], 1, 0, false)]
    [InlineData(12, new[] { 11 }, 1, 2, true)]
    [InlineData(11, new[] { 11 }, 1, 2, false)]      // already chosen
    [InlineData(1, new[] { 99 }, 1, 0, false)]       // one that lost its prerequisites still uses a slot
    [InlineData(1, new int[0], 0, 0, false)]
    public void Fits(int feat, int[] chosen, int general, int bonus, bool expected) =>
        Assert.Equal(expected, FeatPicking.Fits(feat, chosen, General, Bonus, general, bonus));

    // A group of one pick (fork_pick): 31 and 32 only through it, 2 also a general feat.
    [Theory]
    [InlineData(31, new int[0], 0, 0, true)]
    [InlineData(32, new[] { 31 }, 1, 1, false)]      // the group's pick is used
    [InlineData(2, new[] { 31 }, 1, 0, true)]        // takes the general slot
    [InlineData(31, new[] { 2 }, 1, 0, true)]        // the general feat moves out of the group
    [InlineData(11, new[] { 31 }, 0, 1, true)]
    [InlineData(1, new[] { 31 }, 0, 1, false)]
    public void FitsWithAGroup(int feat, int[] chosen, int general, int bonus, bool expected) =>
        Assert.Equal(expected, FeatPicking.Fits(feat, chosen, General, Bonus, general, bonus, [(1, new[] { 2, 31, 32 })]));

    [Theory]
    [InlineData("Power Attack", "1", "combat")]
    [InlineData("Dodge", "3", "defense")]
    [InlineData("Combat Casting", "4", "cast")]
    [InlineData("灵能武器", "1", "psionic")]
    [InlineData("Psionic Fist", "4", "psionic")]
    [InlineData("Bard Song", "5", "class")]
    [InlineData("Alertness", "6", "other")]
    [InlineData("Unlisted", "", "other")]
    public void Tab(string name, string category, string expected) => Assert.Equal(expected, FeatPicking.TabOf(name, category));
}
