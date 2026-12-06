using System.Text.Json;
using OpenWinter.Game;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The character sheet lists what a template gave: resistances, damage reduction, fast healing and the template's name.</summary>
public class ForkSheetProtectionsTests
{
    [DataFact]
    public void AVampireSheetShowsItsResistancesReductionRegenAndName()
    {
        string path = Environment.GetEnvironmentVariable("OW_TEMPLATE_2DA") ?? "";
        if (!File.Exists(path)) return;
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Fanged");
        var w = f.Server.World; w.EnableScripts();
        var src = new OpenWinter.Game.Persistence.MemorySource("sheettemplates");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of(ForkTemplates.Table, OpenWinter.Aurora.Resources.ResType.TwoDA), File.ReadAllBytes(path));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        var pc = session.Creature!;
        CreatureRules.EnsureInit(w, pc);
        pc.GoodEvil = 0;

        var before = JsonSerializer.SerializeToElement(ForkSheetProtections.Of(w, pc));
        Assert.Equal(0, before.GetProperty("templates").GetArrayLength());

        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Vampire"));
        var p = JsonSerializer.SerializeToElement(ForkSheetProtections.Of(w, pc));
        var resists = p.GetProperty("resists").EnumerateArray().ToDictionary(r => r.GetProperty("type").GetString()!, r => r.GetProperty("amount").GetInt32());
        Assert.Equal(10, resists["Cold"]);   // keyed by type: permanent ones only so far
        Assert.Equal(10, resists["Electrical"]);
        Assert.Contains(p.GetProperty("reductions").EnumerateArray(), r => r.GetProperty("amount").GetInt32() == 10);
        Assert.Equal(5, p.GetProperty("regen").GetInt32());
        Assert.Equal("Vampire", p.GetProperty("templates")[0].GetProperty("label").GetString());

        // A spell's stoneskin-like reduction shows apart, with what it has left to soak.
        var k = EffectConstants.Of(w);
        var skin = new Effect { Type = k.DamageReduction, DurationType = k.Temporary, ExpiresAt = w.Time + 60, Ints = [10, 5, 60, 0], Strings = ["adamantine", "", "", ""] };
        pc.Effects.Add(skin);
        var q = JsonSerializer.SerializeToElement(ForkSheetProtections.Of(w, pc));
        var temp = q.GetProperty("reductions").EnumerateArray().Single(r => r.GetProperty("temp").GetBoolean());
        Assert.Equal(60, temp.GetProperty("pool").GetInt32());
        Assert.InRange(temp.GetProperty("left").GetInt32(), 59, 61);
        Assert.Equal("adamantine", temp.GetProperty("bypass").GetString());
        Assert.Contains(q.GetProperty("reductions").EnumerateArray(), r => !r.GetProperty("temp").GetBoolean() && r.GetProperty("amount").GetInt32() == 10);
    }
}
