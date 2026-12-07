using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using System.Text.Json;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 687: the cheat console's server side, first batch.</summary>
public class ForkRequest687Tests
{
    static JsonElement Json(object o) => JsonSerializer.SerializeToElement(o);

    [DataFact]
    public void LoweringExperienceTakesTheLevelAndAbilityKeysCanBeTakenBack()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Tester").Item1.Creature!;
        var w = f.Server.World;
        f.Server.Options.SaveGames = true;
        Assert.Equal("", ForkCheat.Change(w, pc, pc, "xp", CreatureRules.XPForLevel(w, 4).ToString()));
        int could = pc.TotalLevel;
        Assert.Equal("", ForkCheat.Change(w, pc, pc, "ability:0", "30"));
        Assert.Equal(30, pc.Abilities[0]);
        Assert.Equal("", ForkCheat.Undo(w, pc, 0));
        Assert.NotEqual(30, pc.Abilities[0]);
        Assert.Equal("", ForkCheat.Change(w, pc, pc, "xp", "0"));
        Assert.True(pc.TotalLevel <= could);
        Assert.Equal(1, pc.TotalLevel);
        Assert.Equal("", ForkCheat.Change(w, pc, pc, "flag:noprereq", "1"));
        Assert.Empty(ProgressionRules.ClassErrors(w, pc, 27, true));   // a prestige class a first-level character could not take
        Assert.Equal("", ForkCheat.Undo(w, pc, 0));
        Assert.NotEmpty(ProgressionRules.ClassErrors(w, pc, 27, true));
    }

    [DataFact]
    public void TakingBackItemPropertiesKeepsTheTemporaryOneTemporaryWithItsTag()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Smith").Item1.Creature!;
        var w = f.Server.World;
        f.Server.Options.SaveGames = true;
        var item = w.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().AddItemProperty(item, new ItemProperty { Type = 56, SubType = 0, CostTable = 2, CostTableValue = 1, Tag = "mine" }, k.Temporary, 600);
        int had = item.Properties.Count;
        Assert.Equal("", ForkCheat.Change(w, pc, item, "iprp", ""));
        Assert.Empty(item.Properties);
        var last = ForkCheat.Log(pc)[^1];
        Assert.NotEqual("", last.BeforeText);
        Assert.Equal("", ForkCheat.Undo(w, pc, 0));
        Assert.Equal(had, item.Properties.Count);
        var back = item.Properties.Single(p => p.Tag == "mine");
        Assert.Equal(k.Temporary, back.DurationType);
        Assert.True(back.ExpiresAt > 0);
    }

    [DataFact]
    public void TheListsAreFilteredGroupedAndPaged()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var spells = Json(ForkCheatList.Query(w, "spell", "", "nwn", "", -1, 0)!);
        Assert.True(spells.GetProperty("total").GetInt32() > 100);
        Assert.Equal(ForkCheatList.PageSize, spells.GetProperty("rows").GetArrayLength());
        Assert.Contains(spells.GetProperty("groups").EnumerateArray(), g => g.GetProperty("key").GetString() == "school:V");
        var third = Json(ForkCheatList.Query(w, "spell", "", "", "school:V", 3, 0)!);
        Assert.All(third.GetProperty("rows").EnumerateArray(), r => Assert.Equal("3 环", r.GetProperty("note").GetString()));
        var feats = Json(ForkCheatList.Query(w, "feat", "", "nwn", "", -1, 0)!);
        Assert.True(feats.GetProperty("total").GetInt32() > 100);
        var items = Json(ForkCheatList.Query(w, "item", "nw_wswls001", "", "", -1, 0)!);
        Assert.Equal("nwn", items.GetProperty("rows")[0].GetProperty("source").GetString());
        var creatures = Json(ForkCheatList.Query(w, "creature", "", "", "", -1, 1)!);
        Assert.True(creatures.GetProperty("total").GetInt32() > 100);
        Assert.NotEqual(0, Json(ForkCheatList.Query(w, "area", "", "", "", -1, 0)!).GetProperty("total").GetInt32());
        Assert.Null(ForkCheatList.Query(w, "nothing", "", "", "", -1, 0));
    }
}
