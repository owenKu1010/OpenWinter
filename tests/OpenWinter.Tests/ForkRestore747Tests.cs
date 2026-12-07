using OpenWinter.Game.Inventory;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

public class ForkRestore747Tests
{
    [DataFact]
    public void ADeclaredBonusAndAPaidWishAndAFireProperty()                                      // requests 747, 748
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Wisher");
        var w = f.Server.World;
        var pc = session.Creature!;

        var e = ForkOnceEffect.BonusOnce(w, 1, ForkOnceBonus.Save | ForkOnceEffect.Declare);
        w.System<EffectSystem>().Apply(e, EffectConstants.Of(w).Permanent, pc, 0);
        Assert.Equal(0, ForkOnceEffect.TakeBonus(w, pc, ForkOnceBonus.Save, 1));
        Assert.Equal(0, ForkOnceEffect.TakeAlways(w, pc, ForkOnceBonus.Save));
        Assert.Equal(1, ForkOnceEffect.DeclareBonus(w, pc, true));
        Assert.True(ForkOnceEffect.Declarable(w, pc).Declared);
        Assert.Equal(1, ForkOnceEffect.TakeAlways(w, pc, ForkOnceBonus.Save));
        Assert.Equal(0, ForkOnceEffect.Declarable(w, pc).Count);

        ForkWishEnchant.Open(w, pc, 17);
        Assert.Equal(ForkWishEnchant.Experience, ForkWishEnchant.Base(pc));
        pc.Locals.Ints[ForkWishEnchant.PaidLocal] = 1;
        Assert.Equal(0, ForkWishEnchant.Base(pc));
        ForkWishEnchant.End(w, pc);
        Assert.Equal(ForkWishEnchant.Experience, ForkWishEnchant.Base(pc));

        Assert.True(ForkItemSuppression.IsFire(w, new ItemProperty { Type = 16, SubType = 10 }));
        Assert.False(ForkItemSuppression.IsFire(w, new ItemProperty { Type = 16, SubType = 6 }));
        Assert.True(ForkItemSuppression.IsFire(w, new ItemProperty { Type = 17, SubType = 1, Param1Value = 10 }));
    }
}
