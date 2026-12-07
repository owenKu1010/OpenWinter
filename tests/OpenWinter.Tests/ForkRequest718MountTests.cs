using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 718: the conjured mount of a legacy item.</summary>
public class ForkRequest718MountTests
{
    [DataFact]
    public void AConjuredMountIsNotStabledOrOutfittedAndGoesWithoutATrace()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var source = new MemorySource("r718");
        source.Set(ResKey.Of(ForkOwnedMounts.Table, ResType.TwoDA),
            Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n    Label       Resref     Task\r\n0   light_horse nw_goblina ****\r\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var pc = f.Join("Rider").Item1.Creature!;
        Assert.True(LegacyAbilities.Handles("become_mount"));
        int id = ForkOwnedMounts.Conjure(w, pc, 0);
        Assert.True(id > 0);
        Assert.NotNull(ForkOwnedMounts.Live(w, pc, id));
        Assert.Equal(ForkOwnedMounts.NotSuited, ForkOwnedMounts.Stable(w, pc, id));
        Assert.Equal(ForkOwnedMounts.NotSuited, ForkOwnedMounts.BuyGear(w, pc, id, "bags", 0));
        ForkOwnedMounts.Dismiss(w, pc, id);
        f.Server.Tick(0.1f);
        Assert.Empty(ForkOwnedMounts.Of(pc));
        Assert.Null(ForkOwnedMounts.Live(w, pc, id));
    }
}
