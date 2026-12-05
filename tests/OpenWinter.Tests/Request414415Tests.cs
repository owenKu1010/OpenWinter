using System.Text.Json;
using OpenWinter.Game.Rules;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 414 (the rules-info notify) and 415 (terrain marks for the dragon spells).</summary>
public class Request414415Tests
{
    [DataFact]
    public void RulesInfoSaysWhichRulesAreInPlay()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Rules");
        var w = f.Server.World; var pc = session.Creature!;

        var json = JsonSerializer.SerializeToElement(ForkRulesInfo.Describe(w, pc));
        Assert.Equal(ForkClassRules_Classic(w), json.GetProperty("classic").GetBoolean());
        var systems = json.GetProperty("systems").EnumerateArray().ToList();
        Assert.Contains(systems, s => s.GetProperty("code").GetString() == ForkSystems.Psionics);
        foreach (var s in systems)
            Assert.Equal(ForkSystems.On(w, s.GetProperty("code").GetString()!), s.GetProperty("on").GetBoolean());
        Assert.Equal(JsonValueKind.Array, json.GetProperty("templates").ValueKind);
        Assert.Equal(ForkTemplates.TotalLA(w, pc), json.GetProperty("la").GetProperty("total").GetInt32());

        // A record the character carries and a template it wears come through.
        pc.Locals.Ints[ForkSystems.RecordPrefix + ForkSystems.Psionics] = ForkSystems.Prc;
        pc.Locals.Strings[ForkTemplates.ListLocal] = "NoSuchTemplate";
        json = JsonSerializer.SerializeToElement(ForkRulesInfo.Describe(w, pc));
        var psi = json.GetProperty("systems").EnumerateArray().First(s => s.GetProperty("code").GetString() == ForkSystems.Psionics);
        Assert.False(psi.GetProperty("record").GetBoolean());
        Assert.Equal("NoSuchTemplate", json.GetProperty("templates")[0].GetProperty("label").GetString());
    }

    static bool ForkClassRules_Classic(OpenWinter.Game.World w) => !OpenWinter.Game.Combat.ForkClassRules.Pnp(w);

    [DataFact]
    public void TerrainMarkPutsTheGroundBack()
    {
        using var f = new ModuleTransitionTests.Fixture(); f.Join("Alice");
        var w = f.Server.World;
        var area = AreaInstancing.CreateTerrain(w, "ttr01", 8, 8, "circle=4,4,2,water", "mark", "Mark")!;
        var was = (OpenWinter.Net.TileInfo[])area.Tiles.Clone();

        int mark = AreaInstancing.MarkTerrain(area);
        Assert.True(mark > 0);
        Assert.Equal(1, AreaInstancing.PaintTerrain(w, area, "rect=0,0,2,2,hill"));
        Assert.NotEqual(was[0], area.Tiles[0]);
        Assert.Equal(1, AreaInstancing.RevertTerrain(w, area, mark));
        Assert.Equal(was, area.Tiles);
        Assert.Equal(-1, AreaInstancing.RevertTerrain(w, area, mark));      // used up
        Assert.Equal(-1, AreaInstancing.ForgetTerrain(area, 9999));

        int keep = AreaInstancing.MarkTerrain(area);
        Assert.Equal(1, AreaInstancing.ForgetTerrain(area, keep));
        Assert.Equal(-1, AreaInstancing.RevertTerrain(w, area, keep));
        Assert.Equal(1, AreaInstancing.Destroy(w, area));
    }
}
