using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 393: fork_feat_terrain (Ignore, Initiative, Speed on a kind of ground).</summary>
public class ForkFeatTerrainTests
{
    const int Feat = 39021;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(string rows)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Walker");
        var w = f.Server.World;
        var src = new OpenWinter.Game.Persistence.MemorySource("feat393");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of("fork_feat_terrain", OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.UTF8.GetBytes("2DA V2.0\n\n  Feat Terrain Kind Amount\n" + rows));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        return (f, w, session.Creature!);
    }

    [DataFact]
    public void AFeatIgnoresRubbleAndUndergrowthSlowingOnlyOnThatGround()
    {
        var (f, w, pc) = Setup($"0 {Feat} Rubble Ignore ****\n1 {Feat} Undergrowth Ignore 1\n"); using var fx = f;
        float open = Movement.MaxSpeed(w, pc, out _);
        var area = pc.Area!;
        area.Locals.Ints["OW_DIFFICULT"] = 2;
        area.Locals.Strings["OW_GROUND_KIND"] = "Rubble";
        Assert.Equal(open / 4, Movement.MaxSpeed(w, pc, out _), 3);
        pc.Feats.Add(Feat);
        Assert.Equal(open, Movement.MaxSpeed(w, pc, out _), 3);
        area.Locals.Strings["OW_GROUND_KIND"] = "Bog";
        Assert.Equal(open / 4, Movement.MaxSpeed(w, pc, out _), 3);
        area.Locals.Strings["OW_GROUND_KIND"] = "Rubble";
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(open, Movement.MaxSpeed(w, pc, out _), 3);   // classic: no terrain at all
    }

    [DataFact]
    public void TheAmountCapsTheLevelIgnored()
    {
        var (f, w, pc) = Setup($"0 {Feat} Undergrowth Ignore 1\n"); using var fx = f;
        float open = Movement.MaxSpeed(w, pc, out _);
        var area = pc.Area!;
        area.Locals.Ints["OW_UNDERGROWTH"] = 1;
        area.Locals.Ints["OW_DIFFICULT"] = 1;
        pc.Feats.Add(Feat);
        Assert.Equal(open, Movement.MaxSpeed(w, pc, out _), 3);
        area.Locals.Ints["OW_DIFFICULT"] = 2;
        Assert.Equal(open / 4, Movement.MaxSpeed(w, pc, out _), 3);
    }

    [DataFact]
    public void InitiativeAndSpeedAreGrantedOnlyOnTheNamedTerrain()
    {
        var (f, w, pc) = Setup($"0 {Feat} Frozen Initiative 2\n1 {Feat} Frozen Speed 10\n2 {Feat} Forest Initiative 5\n"); using var fx = f;
        var combat = w.System<CombatSystem>();
        pc.Feats.Add(Feat);
        pc.Area!.Locals.Strings["OW_TERRAIN"] = "plains";
        Assert.Equal(0, ForkFeatTerrain.Initiative(w, pc));
        Assert.Equal(0, ForkFeatTerrain.Speed(w, pc));
        int before = combat.Initiative(pc), feet = CreatureRules.LandSpeedFeet(w, pc);
        pc.Area.Locals.Strings["OW_TERRAIN"] = "frozen";
        Assert.Equal(2, ForkFeatTerrain.Initiative(w, pc));
        Assert.Equal(10, ForkFeatTerrain.Speed(w, pc));
        Assert.Equal(before + 2, combat.Initiative(pc));
        Assert.Equal(feet + 10, CreatureRules.LandSpeedFeet(w, pc));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(0, ForkFeatTerrain.Initiative(w, pc));
        Assert.Equal(0, ForkFeatTerrain.Speed(w, pc));
    }
}
