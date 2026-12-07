using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

public class ForkCraftCompTests
{
    [DataFact]
    public void MakingPaysItsOwnColumns()                                      // request 713
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Scribe");
        var w = f.Server.World;
        var pc = session.Creature!;
        ForkBeholderTests.Table(w, "fork_spellcomp", "  Spell Gold XP CraftGold CraftXP\n0 5 10 20 **** 5000\n1 6 10 20 **** ****\n2 7 **** **** **** -1\n");
        Assert.Equal((10, 5000, false), ItemCreation.CraftComponents(w, 5));
        Assert.Equal((10, 20, false), ItemCreation.CraftComponents(w, 6));
        Assert.Equal((10, 20), ItemCreation.Components(w, 5));
        Assert.True(ItemCreation.CraftComponents(w, 7).Never);
        Assert.Contains(ItemCreation.NeverAnItem, ItemCreation.Evaluate(w, pc, CraftKind.Scroll, 7, -1, 1).Problems);
        Assert.DoesNotContain(ItemCreation.NeverAnItem, ItemCreation.Evaluate(w, pc, CraftKind.Scroll, 6, -1, 1).Problems);
    }
}
