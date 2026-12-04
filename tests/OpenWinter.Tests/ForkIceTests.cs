using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 124: moving on ice asks a Balance check, and OW_ICE_WALK needs none.</summary>
public class ForkIceTests
{
    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Skater");
        var w = f.Server.World;
        var pc = session.Creature!;
        pc.MaxHitPoints = pc.CurrentHitPoints = 100;
        pc.Area!.Locals.Strings[ForkTerrain.TerrainLocal] = "Frozen";
        return (f, w, pc);
    }

    static bool Slips(World w, Creature pc, int rounds)
    {
        var ice = w.System<ForkIce>();
        for (int i = 0; i < rounds * 7; i++)
        {
            pc.Position += new Vector3(1, 0, 0);                         // keeps moving
            ice.Step(1f);
            if (ForkProne.Prone(pc)) return true;
        }
        return false;
    }

    [DataFact]
    public void MovingOnIceEventuallyFailsABalanceCheckUnlessItNeedsNone()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        Assert.Equal(Terrain.Frozen, ForkTerrain.Of(w, pc));
        pc.Locals.Ints[ForkIce.WalkLocal] = 1;
        Assert.False(Slips(w, pc, 40));                                   // the ice skate: no check
        pc.Locals.Ints.Remove(ForkIce.WalkLocal);
        Assert.True(Slips(w, pc, 60));                                    // DC 10 with no ranks: it falls sooner or later
    }

    [DataFact]
    public void StandingStillOrClassicRulesAskNothing()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        var ice = w.System<ForkIce>();
        for (int i = 0; i < 400; i++) ice.Step(1f);                       // never moves
        Assert.False(ForkProne.Prone(pc));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.False(Slips(w, pc, 60));
    }
}
