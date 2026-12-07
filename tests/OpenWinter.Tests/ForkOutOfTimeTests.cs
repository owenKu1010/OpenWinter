using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 577 item 2: a thing of up to 300 pounds leaves the time stream for a while and comes back.</summary>
public class ForkOutOfTimeTests
{
    [DataFact]
    public void AnItemOrPlaceableGoesWhereNobodyTouchesItAndComesBack()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Hopper").Session.Creature!;
        var w = f.Server.World;
        var area = pc.Area!;
        var oot = w.System<ForkOutOfTime>();
        var item = new Item { BaseItem = 1 };
        w.AddToArea(item, area, pc.Position + new Vector3(1, 0, 0), 0);
        Assert.True(ForkPlaneLayer.Touches(w, pc, item));
        Assert.Equal(ForkOutOfTime.Done, oot.Take(item, 30));
        Assert.True(ForkOutOfTime.IsOut(item));
        Assert.False(ForkPlaneLayer.Touches(w, pc, item));
        Assert.False(ForkPlaneLayer.Sees(w, pc, item));
        // the end
        item.Locals.Ints[ForkOutOfTime.UntilLocal] = -1;
        oot.Step(1f);
        Assert.False(ForkOutOfTime.IsOut(item));
        Assert.True(ForkPlaneLayer.Touches(w, pc, item));
        Assert.False(item.Locals.Ints.ContainsKey(ForkPlaneLayer.Local));
    }

    [DataFact]
    public void AWeightOverTheLimitOrNoWeightAtAllStaysPut()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Hopper").Session.Creature!;
        var w = f.Server.World;
        var oot = w.System<ForkOutOfTime>();
        var chest = new Placeable { Appearance = 4 };
        w.AddToArea(chest, pc.Area!, pc.Position + new Vector3(2, 0, 0), 0);
        Assert.Equal(ForkOutOfTime.TooHeavy, oot.Take(chest, 30));                    // no weight known
        chest.Locals.Ints[ForkOutOfTime.WeightLocal] = 301;
        Assert.Equal(ForkOutOfTime.TooHeavy, oot.Take(chest, 30));
        chest.Locals.Ints[ForkOutOfTime.WeightLocal] = 300;
        Assert.Equal(ForkOutOfTime.NoTime, oot.Take(chest, 0));
        Assert.Equal(ForkOutOfTime.Done, oot.Take(chest, 30));
        Assert.True(oot.Return(chest));
        Assert.False(oot.Return(chest));
        Assert.Equal(ForkOutOfTime.NotAThing, oot.Take(pc, 30));                     // a creature is not
    }
}
