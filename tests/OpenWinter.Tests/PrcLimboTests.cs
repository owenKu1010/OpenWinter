using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>PRC8's store chest (HEARTOFCHAOS) in modules that never imported the area it lives in.</summary>
public sealed class PrcLimboTests
{
    static void With(bool prc, Action<World> test)
    {
        var resources = ResMan.ForModule(TestData.Paths, TestData.Config!.Module);
        if (prc)
        {
            var source = new MemorySource("prc item script");
            source.Set(ResKey.Of(PrcLimbo.ItemScript, ResType.Ncs), "NCS V1.0"u8.ToArray());
            resources.AddFirst(source);
        }
        var world = new World(resources);
        try
        {
            world.LoadModule();
            test(world);
        }
        finally
        {
            world.System<PersistenceSystem>().Dispose();
            foreach (var s in resources.Sources.OfType<IDisposable>().Distinct()) s.Dispose();
        }
    }

    [DataFact]
    public void APrcModuleWithoutTheLimboAreaGetsItsChestOnce() => With(true, w =>
    {
        var chest = Assert.IsType<Placeable>(Assert.Single(w.ByTag(PrcLimbo.Tag)));
        Assert.True(chest.HasInventory);
        Assert.Null(chest.Area);
        Assert.Null(PrcLimbo.Ensure(w));
        Assert.Single(w.ByTag(PrcLimbo.Tag));
    });

    [DataFact]
    public void AModuleWithoutPrcGetsNoChest() => With(false, w => Assert.Empty(w.ByTag(PrcLimbo.Tag)));
}
