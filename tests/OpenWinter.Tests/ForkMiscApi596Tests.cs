using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 596 (items 4, 6) and 597 (items 11, 12, 20): door states, a creature's weight, the extra terrain names, slow fall, moving a body by power.</summary>
public class ForkMiscApi596Tests
{
    [DataFact]
    public void ADoorStateIsBitsThatCanBeSetAndTakenAway()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Assert.Equal(0, ForkDoorState.Of(s.Pc));
        ForkDoorState.Set(s.Pc, ForkDoorState.Stuck | ForkDoorState.Barred | 64);
        Assert.Equal(3, ForkDoorState.Of(s.Pc));                                          // only the known bits
        Assert.Equal(ForkDoorState.Stuck, ForkDoorState.Clear(s.Pc, ForkDoorState.Stuck | ForkDoorState.Secret));
        Assert.Equal(ForkDoorState.Barred, ForkDoorState.Of(s.Pc));
        Assert.Equal(0, ForkDoorState.Clear(s.Pc, ForkDoorState.Stuck));
        ForkDoorState.Set(s.Pc, 0);
        Assert.False(s.Pc.Locals.Ints.ContainsKey(ForkDoorState.Local));
    }

    [DataFact]
    public void AWeightIsTheOwnOrTheAppearancesOrTheSizes()
    {
        using var s = new ForkManeuversTests.Scene(false);
        s.Pc.Size = 3;
        Assert.Equal(150, ForkCreatureWeight.Pounds(s.W, s.Pc));
        s.Pc.Size = 4;
        Assert.Equal(1000, ForkCreatureWeight.Pounds(s.W, s.Pc));
        s.Pc.Locals.Ints[ForkCreatureWeight.Local] = 17;
        Assert.Equal(17, ForkCreatureWeight.Pounds(s.W, s.Pc));
    }

    [DataFact]
    public void CliffRiverLakeAndSwampAreTerrainNames()
    {
        using var s = new ForkManeuversTests.Scene(false);
        if (!s.W.Pnp(PnpRule.Environment)) return;
        var area = s.Pc.Area!;
        foreach (var (name, want) in new[] { ("Cliff", Terrain.Cliff), ("river", Terrain.River), ("LAKE", Terrain.Lake), ("Swamp", Terrain.Marsh) })
        {
            area.Locals.Strings[ForkTerrain.TerrainLocal] = name;
            Assert.Equal(want, ForkTerrain.Of(s.W, area, s.Pc.Position));
        }
    }

    [DataFact]
    public void SlowFallPutsTheFeatherEffectOnForTheRounds()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Assert.False(ForkFlight.FeatherFalls(s.Pc));
        Assert.False(ForkTelekinesis.SlowFall(s.W, s.Pc, 0));
        Assert.True(ForkTelekinesis.SlowFall(s.W, s.Pc, 3));
        Assert.True(ForkFlight.FeatherFalls(s.Pc));
    }

    [DataFact]
    public void ABodyMovedByPowerGoesAsFarAsTheGroundLetsIt()
    {
        using var s = new ForkManeuversTests.Scene(false);
        var foe = s.Foe(3f, 0);
        float x = foe.Position.X;
        float moved = ForkTelekinesis.Move(s.W, foe, 2f, 0);
        Assert.InRange(moved, 0f, 2.01f);
        Assert.True(foe.Position.X >= x);
        Assert.Equal(0f, ForkTelekinesis.Move(s.W, foe, 0f, 0f));
    }
}
