using OpenWinter.Game.Combat;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

public class ForkLegacy760Tests
{
    [DataFact]
    public void ALegacyItemIsHarderToBreak()                                      // request 760
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Heir");
        var w = f.Server.World;
        var pc = session.Creature!;
        var made = w.Items.FromBlueprint("nw_wswls001")!;
        var item = w.Inventory.CreateOn(made, pc, 1, "")!;
        var plain = ForkSunder.Of(w, item)!.Value;
        Assert.False(ForkSunder.IsLegacy(w, item));
        item.Locals.Ints[LegacyAbilities.CountLocal] = 1;
        item.Locals.Ints[LegacyAbilities.AbilityLocal + 1] = 1;
        item.Locals.Ints[LegacyAbilities.LevelLocal + 1] = 5;
        Assert.True(ForkSunder.IsLegacy(w, item));
        var legacy = ForkSunder.Of(w, item)!.Value;
        Assert.Equal(plain.Hardness + 10, legacy.Hardness);
        Assert.True(legacy.HitPoints >= 50);
    }
}
