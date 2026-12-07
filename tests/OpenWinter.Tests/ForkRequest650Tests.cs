using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 650: items with a pool of power points.</summary>
public class ForkRequest650Tests
{
    [DataFact]
    public void ACrystalPaysOnceAttunedAndOnlyWhenItHoldsTheWholeCost()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Mind").Item1.Creature!;
        var w = f.Server.World;
        var crystal = w.Inventory.CreateOn("nw_it_mneck001", pc, 1, "CRYSTAL")!;
        Assert.Equal(2, ForkPsiPool.Choose(w, pc, crystal));        // no pool: not a crystal
        crystal.Locals.Ints[ForkPsiPool.PoolMax] = 9;
        crystal.Locals.Ints[ForkPsiPool.Pool] = 5;
        Assert.Equal(1, ForkPsiPool.Choose(w, pc, crystal));
        Assert.Null(ForkPsiPool.Source(w, pc, 3));                  // still attuning
        crystal.Locals.Ints[ForkPsiPool.Attuned] = 1;
        Assert.Equal(0, ForkPsiPool.Choose(w, pc, crystal));
        Assert.Same(crystal, ForkPsiPool.Source(w, pc, 5));
        Assert.Null(ForkPsiPool.Source(w, pc, 6));
        var slot = new OpenWinter.Game.Spells.SpellSlot { Points = 3, PoolItem = crystal.Id };
        ForkPsiPool.Pay(w, pc, slot);
        Assert.Equal(2, ForkPsiPool.Left(crystal));
        ForkPsiPool.Refund(w, pc, slot);
        Assert.Equal(5, ForkPsiPool.Left(crystal));
        Assert.Equal(0, ForkPsiPool.Charge(w, pc, crystal, 3));     // no points of its own to put in
        Assert.False(ForkPsiPool.Trigger(w, pc, crystal, 0, 8, null, pc.Location));   // a crown has to be worn
        Assert.Equal(5, ForkPsiPool.Left(crystal));
        Assert.Equal(0, ForkPsiPool.Choose(w, pc, null));
        Assert.Null(ForkPsiPool.Source(w, pc, 1));
    }
}
