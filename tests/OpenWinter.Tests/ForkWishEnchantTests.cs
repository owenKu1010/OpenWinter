using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 690: the wish that makes or improves a magic item.</summary>
public class ForkWishEnchantTests
{
    [DataFact]
    public void AWishTakesExperienceOnlyAndEndsWithTheWork()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Wisher");
        var w = f.Server.World;
        var pc = session.Creature!;
        Assert.Null(ForkWishEnchant.Conjure(w, pc, 0));                  // no wish
        ForkWishEnchant.Open(w, pc, 17);
        var blanks = ForkWishEnchant.Blanks(w);
        Assert.NotEmpty(blanks);
        var item = ForkWishEnchant.Conjure(w, pc, blanks.Keys.First())!;
        Assert.Empty(item.Properties);
        var prop = ItemEnchanting.Parse("0,0,2,1,255,0")!;              // Strength +1
        var plan = ItemEnchanting.Evaluate(w, pc, item, [prop]);
        Assert.Equal(0, plan.Quote.Gold);
        Assert.Equal(0, plan.Quote.Days);
        Assert.True(plan.Quote.Xp >= ForkWishEnchant.Experience);
        Assert.Empty(plan.Spells);
        Assert.Contains(plan.Problems, p => p.Contains("XP"));           // a first-level character can't pay
        ForkWishEnchant.End(w, pc);
        Assert.Equal(0, ForkWishEnchant.Level(pc));
        Assert.True(item.IsDestroyed);                                    // the unused conjured item goes
    }
}
