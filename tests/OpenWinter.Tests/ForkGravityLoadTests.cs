using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 168: a player's load weighs what gravity makes it (the items' own weights stay).</summary>
public class ForkGravityLoadTests
{
    [DataFact]
    public void HeavyGravityDoublesTheLoadAndLightHalvesIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Carrier").Item1.Creature!;
        var w = f.Server.World;
        var sword = new Item { BaseItem = 1, StackSize = 1, ResRef = "grav_sword", Tag = "grav_sword" };
        w.Register(sword);
        pc.Inventory.Add(sword);
        sword.Possessor = pc.Id;
        int carried = w.Inventory.Rules.CarriedTenths(pc);
        Assert.True(carried > 0);
        // One row (every Strength falls on it): encumbered past three quarters of the load, overloaded past one and a half.
        var source = new MemorySource("gravity load");
        source.Set(ResKey.Of("encumbrance", ResType.TwoDA), Encoding.ASCII.GetBytes(
            $"2DA V2.0\n\n   Label Normal Heavy\n0 Any {carried * 3 / 4} {carried * 3 / 2}\n"));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();

        int At(int gravity) { pc.Area!.Locals.Ints[ForkGravity.GravityLocal] = gravity; return w.Inventory.Rules.Encumbrance(pc); }
        Assert.Equal(1, At(0));
        Assert.Equal(2, At(1));
        Assert.Equal(0, At(2));
        Assert.Equal(0, At(3));
        Assert.Equal(carried, w.Inventory.Rules.CarriedTenths(pc));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(1, At(1));                                            // classic rules: gravity is always normal
    }
}
