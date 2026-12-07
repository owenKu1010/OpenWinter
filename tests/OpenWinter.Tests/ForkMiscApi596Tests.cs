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


    static void Table(World w, string name, string text)
    {
        var source = new OpenWinter.Game.Persistence.MemorySource("move " + name);
        source.Set(OpenWinter.Aurora.Resources.ResKey.Of(name, OpenWinter.Aurora.Resources.ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
    }

    [DataFact]
    public void AFeatGivesSwimAndLandSpeedWhileItsConditionsHold()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, ForkFeatMove.Table, "  Feat Kind Feet Cond\n0 9610 Swim 10 swimmer\n1 9610 Climb half armor:light\n2 9611 Land 10 ****\n");
        s.Pc.Feats.Add(9610); s.Pc.Feats.Add(9611);
        var move = s.W.System<ForkFeatMove>();
        move.Sync(s.Pc);
        Assert.False(s.Pc.Locals.Ints.ContainsKey("OW_SWIM"));
        Assert.True(s.Pc.Locals.Ints.GetValueOrDefault(CreatureRules.ClimbSpeedLocal) > 0);
        Assert.Contains(s.Pc.Effects, e => e.Tag == ForkFeatMove.EffectTag);
        s.Pc.Locals.Ints["OW_SWIM"] = 20;
        move.Sync(s.Pc);
        Assert.Equal(30, s.Pc.Locals.Ints["OW_SWIM"]);
        move.Sync(s.Pc);
        Assert.Equal(30, s.Pc.Locals.Ints["OW_SWIM"]);
        s.Pc.Feats.Remove(9610); s.Pc.Feats.Remove(9611);
        move.Sync(s.Pc);
        Assert.Equal(20, s.Pc.Locals.Ints["OW_SWIM"]);
        Assert.False(s.Pc.Locals.Ints.ContainsKey(CreatureRules.ClimbSpeedLocal));
        Assert.DoesNotContain(s.Pc.Effects, e => e.Tag == ForkFeatMove.EffectTag);
    }

    [DataFact]
    public void AVariantsChangesPutOnWhatTheMasterCallsAndOnlyForThatMaster()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, ForkCompanionMod.Table, "  Variant Assoc Row Stat Value Param\n0 TestVar Companion **** Str 2 ****\n1 TestVar Companion **** NatAC 3 ****\n2 TestVar **** **** Level -3 ****\n3 TestVar Companion **** Burrow 10 ****\n4 TestVar Companion **** Type 0 Elemental\n");
        var called = s.Spawn(3f, 0);
        int str = CreatureRules.AbilityScore(s.W, called, NwRules.AbilityStr);
        Assert.Equal(0, ForkCompanionMod.Apply(s.W, s.Pc, called, false, 0));             // no variant taken
        Assert.Equal(0, ForkCompanionMod.LevelShift(s.W, s.Pc, false, 0));
        int cls = s.Pc.Classes[0].Class;
        s.Pc.Locals.Strings[OpenWinter.Game.Progression.ForkVariants.Local + cls] = "TestVar";
        Assert.True(OpenWinter.Game.Progression.ForkVariants.Has(s.W, s.Pc, "TestVar"));
        Assert.Equal(-3, ForkCompanionMod.LevelShift(s.W, s.Pc, false, 0));
        Assert.Equal(-3, ForkCompanionMod.LevelShift(s.W, s.Pc, true, 0));
        Assert.Equal(5, ForkCompanionMod.Apply(s.W, s.Pc, called, false, 0));
        Assert.Equal(str + 2, CreatureRules.AbilityScore(s.W, called, NwRules.AbilityStr));
        Assert.Equal(10, called.Locals.Ints[CreatureRules.BurrowSpeedLocal]);
        Assert.Equal("Elemental", called.Locals.Strings[CreatureRules.TypeLocal]);
    }

    [DataFact]
    public void TheSlopeAheadIsAFiniteNumberAndLevelGroundIsNotASlope()
    {
        using var s = new ForkManeuversTests.Scene(false);
        float slope = ForkTerrain.Slope(s.W, s.Pc);
        Assert.True(float.IsFinite(slope));
        Assert.True(Math.Abs(slope) < 5f);
        Assert.True(ForkTerrain.SlopeLimit > 0.2f && ForkTerrain.SlopeLimit < 0.5f);
    }

    [DataFact]
    public void ALeapGoesAsFarAsItsFeetAllowAndNoFartherWithoutThem()
    {
        using var s = new ForkManeuversTests.Scene(false);
        var start = s.Pc.Position;
        Assert.Equal(0f, ForkLeap.Leap(s.W, s.Pc, 5f, 0f));                       // no feet, no leap
        s.Pc.Locals.Ints[ForkLeap.FeetLocal] = 10;
        float went = ForkLeap.Leap(s.W, s.Pc, 50f, 0f);
        Assert.True(went <= 10 * 0.3048f + 0.01f);                                 // never past its feet
        if (went > 0) Assert.True(Math.Abs(s.Pc.Position.X - start.X - went) < 0.05f);
        Assert.Equal(0f, ForkLeap.Leap(s.W, s.Pc, 5f, 0f, 1));                     // no wall-run feet
    }
}
