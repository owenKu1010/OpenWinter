using System.Text.Json;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 772 items 3, 6 and 7.</summary>
public class ForkSheetMoreTests
{
    [DataFact]
    public void TheSheetCarriesLanguagesLevelsAndDailyAbilities()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Reader").Item1.Creature!;
        CreatureRules.EnsureInit(w, pc);

        var sheet = JsonSerializer.SerializeToElement(CharacterRequests.Sheet(w, pc));
        Assert.Equal(JsonValueKind.Array, sheet.GetProperty("languages").ValueKind);
        Assert.True(sheet.GetProperty("languagePicks").GetInt32() >= 0);
        Assert.Equal(sheet.GetProperty("level").GetInt32() + sheet.GetProperty("levelAdjustment").GetInt32(), sheet.GetProperty("ecl").GetInt32());
        Assert.InRange(sheet.GetProperty("xpPenalty").GetInt32(), 0, 100);
        foreach (var level in sheet.GetProperty("levels").EnumerateArray())
            Assert.InRange(level.GetProperty("ability").GetInt32(), -1, 5);
        foreach (var r in sheet.GetProperty("resources").EnumerateArray())
            Assert.InRange(r.GetProperty("left").GetInt32(), 0, r.GetProperty("max").GetInt32());

        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(JsonValueKind.Null, JsonSerializer.SerializeToElement(CharacterRequests.Sheet(w, pc)).GetProperty("languages").ValueKind);
    }
}
