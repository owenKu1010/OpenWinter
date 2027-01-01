using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The kind of land a place is, and difficult terrain.</summary>
public class ForkTerrainTests
{
    static World Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("terrain table");
        source.Set(ResKey.Of("fork_terrain", ResType.TwoDA),
            Encoding.ASCII.GetBytes("2DA V2.0\n\n Tileset Terrain\n0 zzz01 Marsh\n1 ttf01 Hills\n2 zzz02 Nonsense\n"));
        rm.AddFirst(source);
        return new World(rm);
    }

    static Terrain At(World w, Area a) => ForkTerrain.Of(w, a, Vector3.Zero);

    static void Classic(World w) => w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;

    static Trigger Square(Area a, float x, float y, float size)
    {
        var t = new Trigger { Geometry = [new(x, y, 0), new(x + size, y, 0), new(x + size, y + size, 0), new(x, y + size, 0)] };
        a.Objects.Add(t);
        a.TriggerCache = null;
        return t;
    }

    [DataFact]
    public void TheTilesetOrTheFlagTellsTheKindOfLandAndUnknownMeansNone()
    {
        var w = Make();
        Assert.Equal(Terrain.Desert, At(w, new Area { Tileset = "TTD01" }));
        Assert.Equal(Terrain.Frozen, At(w, new Area { Tileset = "tts01" }));
        Assert.Equal(Terrain.Marsh, At(w, new Area { Tileset = "zzz01" }));          // the table
        Assert.Equal(Terrain.Hills, At(w, new Area { Tileset = "ttf01" }));          // and before the built-in list
        Assert.Equal(Terrain.None, At(w, new Area { Tileset = "zzz02" }));           // a name nobody knows
        Assert.Equal(Terrain.None, At(w, new Area()));
        var cave = new Area { Tileset = "other" };
        Assert.Equal(Terrain.None, At(w, cave));
        cave.Are.SetInt("Flags", 2);
        Assert.Equal(Terrain.Underground, At(w, cave));
        Classic(w);
        Assert.Equal(Terrain.None, At(w, cave));
        Assert.Equal(Terrain.None, At(w, new Area { Tileset = "ttd01" }));
    }

    [DataFact]
    public void AMarkedAreaOrTriggerOverridesTheGuess()
    {
        var w = Make();
        var a = new Area { Tileset = "ttd01" };
        a.Locals.Strings["OW_TERRAIN"] = "beach";
        Assert.Equal(Terrain.Beach, At(w, a));
        a.Locals.Strings["OW_TERRAIN"] = "None";
        Assert.Equal(Terrain.None, At(w, a));
        a.Locals.Strings["OW_TERRAIN"] = "5";                                         // not a name: the guess stands
        Assert.Equal(Terrain.Desert, At(w, a));
        Square(a, 10, 10, 5).Locals.Strings["OW_TERRAIN"] = "Rock";
        Assert.Equal(Terrain.Rock, ForkTerrain.Of(w, a, new Vector3(12, 12, 0)));
        Assert.Equal(Terrain.Desert, At(w, a));
    }

    [Fact]
    public void RaisedGroundLiftsTheWalkmeshHeightAndLevelsBack()
    {
        var a = new Area();
        a.Walkmesh.Add(new(0, 0, 0), new(40, 0, 0), new(40, 40, 0), 4, true);
        a.Walkmesh.Add(new(0, 0, 0), new(40, 40, 0), new(0, 40, 0), 4, true);
        Assert.Equal(0f, a.Walkmesh.GroundHeight(20, 10, 0)!.Value, 3);
        int bank = ForkTerrain.RaiseGround(a, new Vector2(20, 10), 3f, 0.6f);                 // a rampart
        Assert.Equal(1, bank);
        Assert.Equal(0.6f, a.Walkmesh.GroundHeight(20, 10, 0.6f)!.Value, 3);                  // a creature at the new height stands on it
        Assert.Equal(0f, a.Walkmesh.GroundHeight(30, 30, 0)!.Value, 3);                       // elsewhere as before
        int ditch = ForkTerrain.RaiseGround(a, new Vector2(20, 10), 1f, -0.6f);               // a ditch dug into it: they add up
        Assert.Equal(0f, a.Walkmesh.GroundHeight(20, 10, 0)!.Value, 3);
        var copy = new Area();
        copy.Locals.Strings[ForkTerrain.HeightLocal] = a.Locals.Strings[ForkTerrain.HeightLocal];   // a saved game keeps it
        Assert.Equal(2, ForkTerrain.Rises(copy).Length);
        Assert.Equal(2, ForkTerrain.LevelGround(a, 0));
        Assert.Equal(0f, ForkTerrain.HeightChange(a, 20, 10));
        Assert.Equal(0, ForkTerrain.RaiseGround(a, new Vector2(1, 1), 2f, 0f));               // nothing to raise
    }

    [DataFact]
    public void AScriptLaysDownAndTakesAwayPatchesOfGround()
    {
        var w = Make();
        var a = new Area { Tileset = "ttf01" };
        Vector3 inside = new(12, 12, 0), far = new(30, 30, 0);
        int mud = ForkTerrain.AddPatch(a, new Vector2(12, 12), 3f, 1);
        Assert.Equal(1, mud);
        Assert.Equal(1, ForkTerrain.Difficulty(w, a, inside));
        Assert.Equal(0, ForkTerrain.Difficulty(w, a, far));
        int bog = ForkTerrain.AddPatch(a, new Vector2(14, 14), new Vector2(10, 10), 2);   // corners in any order
        Assert.Equal(2, bog);
        Assert.Equal(2, ForkTerrain.Difficulty(w, a, inside));
        Assert.Equal(0, ForkTerrain.AddPatch(a, new Vector2(1, 1), 0f, 1));
        Assert.Equal(0, ForkTerrain.AddPatch(a, new Vector2(1, 1), 2f, 0));
        // It is the area's own variable, so a save keeps it: read back from the text alone.
        var copy = new Area { Tileset = "ttf01" };
        copy.Locals.Strings[ForkTerrain.PatchLocal] = a.Locals.Strings[ForkTerrain.PatchLocal] + ";nonsense;9,c,x,1,1,1";
        Assert.Equal(2, ForkTerrain.Patches(copy).Length);
        Assert.Equal(2, ForkTerrain.Difficulty(w, copy, inside));
        Assert.Equal(1, ForkTerrain.RemovePatch(a, bog));
        Assert.Equal(1, ForkTerrain.Difficulty(w, a, inside));
        // A path through difficult land.
        a.Locals.Ints["OW_DIFFICULT"] = 1;
        Assert.Equal(1, ForkTerrain.Difficulty(w, a, far));
        ForkTerrain.AddPatch(a, new Vector2(30, 30), 2f, -1);
        Assert.Equal(0, ForkTerrain.Difficulty(w, a, far));
        Assert.Equal(2, ForkTerrain.RemovePatch(a, 0));
        Assert.False(a.Locals.Strings.ContainsKey(ForkTerrain.PatchLocal));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        ForkTerrain.AddPatch(a, new Vector2(12, 12), 3f, 2);
        Assert.Equal(0, ForkTerrain.Difficulty(w, a, inside));
    }

    [DataFact]
    public void OnlyMarkedGroundIsDifficultAndTheWorstTriggerCounts()
    {
        var w = Make();
        var a = new Area { Tileset = "ttf01" };
        Vector3 inside = new(12, 12, 0);
        Assert.Equal(0, ForkTerrain.Difficulty(w, a, inside));
        Square(a, 10, 10, 5).Locals.Ints["OW_DIFFICULT"] = 1;
        Assert.Equal(1, ForkTerrain.Difficulty(w, a, inside));
        Assert.Equal(0, ForkTerrain.Difficulty(w, a, Vector3.Zero));
        Square(a, 10, 10, 5).Locals.Ints["OW_DIFFICULT"] = 9;
        Assert.Equal(2, ForkTerrain.Difficulty(w, a, inside));
        Square(a, 10, 10, 5).Locals.Ints["OW_DIFFICULT"] = -1;
        Assert.Equal(2, ForkTerrain.Difficulty(w, a, inside));                        // mud on the path
        a.Locals.Ints["OW_DIFFICULT"] = 1;
        Assert.Equal(1, ForkTerrain.Difficulty(w, a, Vector3.Zero));
        Square(a, -1, -1, 3).Locals.Ints["OW_DIFFICULT"] = -1;
        Assert.Equal(0, ForkTerrain.Difficulty(w, a, Vector3.Zero));                  // the path through difficult land
        Classic(w);
        Assert.Equal(0, ForkTerrain.Difficulty(w, a, inside));
    }

    [DataFact]
    public void DifficultGroundSlowsWalkersButNotFliersAndNotUnderClassicRules()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Walker");
        var w = f.Server.World; var pc = session.Creature!;
        float open = Movement.MaxSpeed(w, pc, out _);
        Assert.True(open > 0);
        pc.Area!.Locals.Ints["OW_DIFFICULT"] = 1;
        Assert.Equal(open / 2, Movement.MaxSpeed(w, pc, out _), 3);
        pc.Area.Locals.Ints["OW_DIFFICULT"] = 2;
        Assert.Equal(open / 4, Movement.MaxSpeed(w, pc, out _), 3);
        pc.Locals.Ints["OW_FLY"] = 20;
        Assert.Equal(open, Movement.MaxSpeed(w, pc, out _), 3);
        pc.Locals.Ints.Remove("OW_FLY");
        Assert.Equal(open / 4, Movement.MaxSpeed(w, pc, out _), 3);
        Classic(w);
        Assert.Equal(open, Movement.MaxSpeed(w, pc, out _), 3);
    }

    [DataFact]
    public void ThereIsNoFiveFootStepIntoDifficultGround()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Stepper");
        var w = f.Server.World; var pc = session.Creature!;
        var start = pc.Position;
        Square(pc.Area!, start.X + 1, start.Y - 3, 6).Locals.Ints["OW_DIFFICULT"] = 1;
        Assert.False(FiveFootStep.Take(w, pc, start + new Vector3(3, 0, 0)));
        Assert.Equal(start, pc.Position);
        Assert.Equal(double.NegativeInfinity, pc.StepRoundStart);                      // a refused step costs nothing
        Assert.True(ForkTerrain.Crosses(w, pc, start + new Vector3(6, 0, 0)));
        Assert.False(ForkTerrain.Crosses(w, pc, start + new Vector3(0, 3, 0)));
        Assert.True(FiveFootStep.Take(w, pc, start + new Vector3(0, 3, 0)));          // beside it

        pc.Position = start;
        pc.StepRoundStart = pc.StepRootUntil = double.NegativeInfinity;
        pc.Feats.Add(FiveFootStep.CapriciousStep);
        Classic(w);
        Assert.False(ForkTerrain.Crosses(w, pc, start + new Vector3(6, 0, 0)));
        Assert.True(FiveFootStep.Take(w, pc, start + new Vector3(3, 0, 0)));          // classic rules know no such ground
    }

    [DataFact]
    public void WoodlandStrideWalksThroughUndergrowthButNotBogOrSnow()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Druid");
        var w = f.Server.World; var pc = session.Creature!;
        float open = Movement.MaxSpeed(w, pc, out _);
        var area = pc.Area!;
        area.Locals.Strings["OW_TERRAIN"] = "forest";
        area.Locals.Ints["OW_DIFFICULT"] = 1;
        Assert.Equal(open / 2, Movement.MaxSpeed(w, pc, out _), 3);
        int stride = w.Resources.TwoDA("feat").Find("LABEL", ForkTerrain.StrideFeat);
        Assert.True(stride >= 0);
        pc.Feats.Add(stride);
        Assert.Equal(open, Movement.MaxSpeed(w, pc, out _), 3);                      // undergrowth in a forest
        area.Locals.Ints["OW_UNDERGROWTH"] = -1;
        Assert.Equal(open / 2, Movement.MaxSpeed(w, pc, out _), 3);                  // a bog in the forest
        area.Locals.Strings["OW_TERRAIN"] = "plains";
        area.Locals.Ints["OW_UNDERGROWTH"] = 1;
        Assert.Equal(open, Movement.MaxSpeed(w, pc, out _), 3);                      // marked undergrowth anywhere
        area.Locals.Ints.Remove("OW_UNDERGROWTH");
        Assert.Equal(open / 2, Movement.MaxSpeed(w, pc, out _), 3);                  // plains: not undergrowth
    }

    [DataFact]
    public void ATilesetRowCanMakeTheWholeAreaRubbleThatMarksBeat()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("ground table");
        source.Set(ResKey.Of("fork_terrain", ResType.TwoDA),
            Encoding.ASCII.GetBytes("2DA V2.0\n\n Tileset Terrain Ground Difficult\n0 zzz01 Underground Rubble 1\n1 zzz02 **** **** ****\n"));
        rm.AddFirst(source);
        var w = new World(rm);
        var cave = new Area { Tileset = "zzz01" };
        Assert.Equal(("Rubble", 1), ForkTerrain.TilesetGround(w, cave));
        Assert.Equal(1, ForkTerrain.Difficulty(w, cave, Vector3.Zero));
        Assert.Equal("Rubble", ForkFeatTerrain.GroundKind(w, cave, Vector3.Zero));
        cave.Locals.Ints["OW_DIFFICULT"] = 2;                                          // the area's own mark beats the table
        cave.Locals.Strings["OW_GROUND_KIND"] = "Bog";
        Assert.Equal(2, ForkTerrain.Difficulty(w, cave, Vector3.Zero));
        Assert.Equal("Bog", ForkFeatTerrain.GroundKind(w, cave, Vector3.Zero));
        cave.Locals.Ints.Remove("OW_DIFFICULT");
        var path = Square(cave, 0, 0, 4); path.Locals.Ints["OW_DIFFICULT"] = -1;      // a path through the rubble
        Assert.Equal(0, ForkTerrain.Difficulty(w, cave, new Vector3(1, 1, 0)));
        Assert.Equal(("", 0), ForkTerrain.TilesetGround(w, new Area { Tileset = "zzz02" }));
        Assert.Equal(("", 0), ForkTerrain.TilesetGround(w, new Area { Tileset = "other" }));
        Classic(w);
        Assert.Equal(0, ForkTerrain.Difficulty(w, cave, new Vector3(9, 9, 0)));
    }

    [DataFact]
    public void TheSlopeAheadIsReadTheWayTheCreatureFacesAtAnyHeading()
    {
        var w = Make();
        var a = new Area();
        a.Walkmesh.Add(new(0, 0, 0), new(40, 0, 0), new(40, 40, 0), 4, true);
        a.Walkmesh.Add(new(0, 0, 0), new(40, 40, 0), new(0, 40, 0), 4, true);
        w.Register(a);
        w.Areas.Add(a);
        var c = new Creature { MaxHitPoints = 10, CurrentHitPoints = 10 };
        w.AddToArea(c, a, new Vector3(20, 10, 0), MathF.PI / 2, exact: true, enterEvent: false);   // radians: north
        Assert.NotEqual(0, ForkTerrain.RaiseGround(a, new Vector2(20, 11.5f), 1f, 0.6f));         // a rise 1.5 m ahead of it
        c.Facing = MathF.PI / 2;
        Assert.Equal(0.4f, ForkTerrain.Slope(w, c), 2);
        Assert.True(ForkTerrain.Slope(w, c) >= ForkTerrain.SlopeLimit);
        c.Facing = 0;                                                                    // east: the rise is beside it, not ahead
        Assert.Equal(0f, ForkTerrain.Slope(w, c), 2);
        Classic(w);
        Assert.Equal(0f, ForkTerrain.Slope(w, c), 2);
    }
}
