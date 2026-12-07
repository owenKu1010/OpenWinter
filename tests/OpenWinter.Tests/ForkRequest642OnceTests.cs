using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 642 item 2: a one-time bonus waits for a roll it changes, or is used at once.</summary>
public class ForkRequest642OnceTests
{
    [DataFact]
    public void ByDefaultItWaitsForARollItChangesAndWithAlwaysItGoesOnTheNext()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Seer").Item1.Creature!;
        var w = f.Server.World;
        var fx = w.System<EffectSystem>();
        var k = EffectConstants.Of(w);
        fx.Apply(ForkOnceEffect.BonusOnce(w, 4, ForkOnceBonus.Save), k.Temporary, pc, 600f);
        Assert.Equal(0, ForkOnceEffect.TakeAlways(w, pc, ForkOnceBonus.Save));
        Assert.Equal(0, ForkOnceEffect.TakeBonus(w, pc, ForkOnceBonus.Save, 9));     // wouldn't change it: kept
        Assert.Equal(4, ForkOnceEffect.TakeBonus(w, pc, ForkOnceBonus.Save, 3));
        fx.Apply(ForkOnceEffect.BonusOnce(w, 2, ForkOnceBonus.Save | ForkOnceEffect.Always), k.Temporary, pc, 600f);
        Assert.Equal(0, ForkOnceEffect.TakeAlways(w, pc, ForkOnceBonus.Attack));
        Assert.Equal(0, ForkOnceEffect.TakeBonus(w, pc, ForkOnceBonus.Save, 1));
        Assert.Equal(2, ForkOnceEffect.TakeAlways(w, pc, ForkOnceBonus.Save));
        Assert.Equal(0, ForkOnceEffect.TakeAlways(w, pc, ForkOnceBonus.Save));
    }
}
