using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The save DC a spell gains from Heighten Spell reaches PRC's scripts for the areas of effect it makes (fork addition).</summary>
public class ForkAreaDcTests
{
    const int Cloud = 58;
    const string Log = "SetLocalInt(GetModule(), \"{0}\", 1 + GetLocalInt({1}, \"PRC_DC_ADJUSTMENT\"));";

    static void Script(World w, string name, string body)
    {
        var bytes = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile("void main(){" + body + "}", name, w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(bytes != null, error);
        w.Scripts.Register(name, new NcsProgram(name, bytes!));
    }

    static (World W, Creature C) Make(bool classic)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.EnableScripts();
        w.Register(w.Module);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        var area = new Area { ResRef = "areadc", Width = 8, Height = 8 };
        w.Register(area);
        w.Areas.Add(area);
        var c = new Creature { MaxHitPoints = 60, CurrentHitPoints = 60 };
        for (int i = 0; i < 6; i++) c.Abilities[i] = 18;
        CreatureRules.EnsureInit(w, c);
        c.Classes.Add(new CreatureClass { Class = NwRules.ClassWizard, Level = 12 });
        w.Register(c);
        w.AddToArea(c, area, new Vector3(10, 10, 0), 0);
        Script(w, "adc_in", string.Format(Log, "in", "GetAreaOfEffectCreator()") + "SetLocalInt(GetModule(), \"dc\", GetSpellSaveDC());");
        Script(w, "adc_hb", string.Format(Log, "hb", "GetAreaOfEffectCreator()"));
        Script(w, "adc_out", string.Format(Log, "out", "GetAreaOfEffectCreator()"));
        Script(w, "adc_make", "ApplyEffectAtLocation(DURATION_TYPE_TEMPORARY, EffectAreaOfEffect(AOE_PER_FOGACID, \"adc_in\", \"adc_hb\", \"adc_out\"), GetLocation(OBJECT_SELF), 12.0);"
            + string.Format(Log, "impact", "OBJECT_SELF"));
        Script(w, "adc_plain", string.Format(Log, "impact", "OBJECT_SELF"));
        return (w, c);
    }

    static SpellCastInfo Info(Creature c, int meta) => new()
    {
        SpellId = Cloud, CasterLevel = 12, ClassType = NwRules.ClassWizard, SpellLevel = 3, MetaMagic = meta, Target = c.Id, TargetLocation = c.Location,
    };

    static void Step(World w, float seconds) { for (float t = 0; t < seconds; t += .25f) w.Step(.25f); }

    [DataTheory]
    [InlineData(false, 2)]
    [InlineData(true, 0)]
    public void AnAreaOfEffectKeepsWhatItsSpellGainedAndCountsItOnce(bool classic, int gain)
    {
        var (w, c) = Make(classic);
        var m = w.Module.Locals.Ints;
        c.LastSpell = Info(c, 0);
        int plain = CreatureRules.SpellSaveDC(w, c);
        var spells = w.System<SpellSystem>();
        spells.RunImpact(c, Info(c, ForkMetaMagic.HeightenMeta(2)), impactScript: "adc_make");
        Assert.Equal(1 + gain, m["impact"]);
        Step(w, .25f);
        Assert.Equal(1 + gain, m["in"]);                         // entered once the spell's own script is done
        Assert.Equal(plain + gain, m["dc"]);
        Assert.False(c.Locals.Ints.ContainsKey("PRC_DC_ADJUSTMENT"));

        spells.RunImpact(c, Info(c, 0), impactScript: "adc_plain");    // another spell does not change the area's
        Assert.Equal(1, m["impact"]);
        Step(w, 7);
        Assert.Equal(1 + gain, m["hb"]);
        Step(w, 6);
        Assert.Equal(1 + gain, m["out"]);
        Assert.False(c.Locals.Ints.ContainsKey("PRC_DC_ADJUSTMENT"));
    }

    [DataFact]
    public void APlainAreaEnteredDuringAHeightenedSpellDoesNotGainItsLevelsAndTheModulesAdjustmentStays()
    {
        var (w, c) = Make(false);
        var m = w.Module.Locals.Ints;
        c.Locals.Ints["PRC_DC_ADJUSTMENT"] = 1;                  // the module's own
        var spells = w.System<SpellSystem>();
        spells.RunImpact(c, Info(c, 0), impactScript: "adc_make");
        Step(w, .25f);
        Assert.Equal(2, m["in"]);
        var aoe = Assert.Single(c.Area!.Objects.OfType<AreaOfEffect>());
        Script(w, "adc_kill", string.Format(Log, "before", "OBJECT_SELF")
            + "object o = GetFirstObjectInArea(GetArea(OBJECT_SELF)); while (GetIsObjectValid(o)) { if (GetObjectType(o) == OBJECT_TYPE_AREA_OF_EFFECT) DestroyObject(o); o = GetNextObjectInArea(GetArea(OBJECT_SELF)); }");
        spells.RunImpact(c, Info(c, ForkMetaMagic.HeightenMeta(2)), impactScript: "adc_kill");
        Assert.Equal(4, m["before"]);
        Step(w, 1);
        Assert.True(aoe.IsDestroyed);
        Assert.Equal(2, m["out"]);                               // its exit script: only the module's
        Assert.Equal(1, c.Locals.Ints["PRC_DC_ADJUSTMENT"]);
    }

    [DataFact]
    public void WhatASpellOrItsAreaDelaysHasItsGainToo()
    {
        var (w, c) = Make(false);
        var m = w.Module.Locals.Ints;
        Script(w, "adc_later", "DelayCommand(2.0, ExecuteScript(\"adc_late\", OBJECT_SELF)); AssignCommand(GetModule(), ExecuteScript(\"adc_mod\", GetModule()));");
        Script(w, "adc_late", string.Format(Log, "late", "OBJECT_SELF") + "if (!GetLocalInt(GetModule(), \"twice\")) { SetLocalInt(GetModule(), \"twice\", 1); DelayCommand(1.0, ExecuteScript(\"adc_again\", OBJECT_SELF)); }");
        Script(w, "adc_again", string.Format(Log, "again", "OBJECT_SELF"));
        Script(w, "adc_mod", "SetLocalInt(GetModule(), \"assigned\", 1);");
        var spells = w.System<SpellSystem>();
        spells.RunImpact(c, Info(c, ForkMetaMagic.HeightenMeta(2)), impactScript: "adc_later");
        spells.RunImpact(c, Info(c, 0), impactScript: "adc_plain");
        Assert.Equal(1, m["impact"]);
        Assert.False(m.ContainsKey("late"));
        Step(w, 4);
        Assert.Equal(1, m["assigned"]);
        Assert.Equal(3, m["late"]);
        Assert.Equal(3, m["again"]);                             // a command delayed by a delayed command
        Assert.False(c.Locals.Ints.ContainsKey("PRC_DC_ADJUSTMENT"));

        Script(w, "adc_hb", "object o = GetAreaOfEffectCreator(); DelayCommand(1.0, SetLocalInt(GetModule(), \"areadelay\", 1 + GetLocalInt(o, \"PRC_DC_ADJUSTMENT\")));");
        spells.RunImpact(c, Info(c, ForkMetaMagic.HeightenMeta(3)), impactScript: "adc_make");
        Step(w, 8);
        Assert.Equal(4, m["areadelay"]);
        Assert.False(c.Locals.Ints.ContainsKey("PRC_DC_ADJUSTMENT"));
    }

    [DataFact]
    public void ACommandTheSpellQueuesHasItsGainToo()
    {
        var (w, c) = Make(false);
        var m = w.Module.Locals.Ints;
        Script(w, "adc_queue", "ActionWait(2.0); ActionDoCommand(ExecuteScript(\"adc_done\", OBJECT_SELF)); AssignCommand(OBJECT_SELF, ActionDoCommand(ExecuteScript(\"adc_done2\", OBJECT_SELF)));");
        Script(w, "adc_done", string.Format(Log, "done", "OBJECT_SELF"));
        Script(w, "adc_done2", string.Format(Log, "done2", "OBJECT_SELF"));
        var spells = w.System<SpellSystem>();
        spells.RunImpact(c, Info(c, ForkMetaMagic.HeightenMeta(2)), impactScript: "adc_queue");
        spells.RunImpact(c, Info(c, 0), impactScript: "adc_plain");
        Assert.Equal(1, m["impact"]);
        Step(w, 4);
        Assert.Equal(3, m["done"]);
        Assert.Equal(3, m["done2"]);
        Assert.False(c.Locals.Ints.ContainsKey("PRC_DC_ADJUSTMENT"));

        spells.RunImpact(c, Info(c, 0), impactScript: "adc_queue");
        Step(w, 4);
        Assert.Equal(1, m["done"]);                              // a plain spell's command gains nothing
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        spells.RunImpact(c, Info(c, ForkMetaMagic.HeightenMeta(2)), impactScript: "adc_queue");
        Step(w, 4);
        Assert.Equal(1, m["done"]);
    }

    [DataFact]
    public void UurhoonsPenetrationReachesTheAreasScriptsWhileItLasts()
    {
        var (w, c) = Make(false);
        var m = w.Module.Locals.Ints;
        foreach (var name in new[] { "in", "hb", "out" })
            Script(w, "adc_" + name, $"SetLocalInt(GetModule(), \"{name}\", 1 + GetLocalInt(GetAreaOfEffectCreator(), \"MagicPowerAura\"));");
        var spells = w.System<SpellSystem>();
        spells.RunImpact(c, Info(c, 0), impactScript: "adc_make");
        Step(w, .25f);
        Assert.Equal(1, m["in"]);
        c.Locals.Ints[ForkRaceWords.WordsLocal] = ForkRaceWords.Uurhoon;
        c.Locals.Ints[ForkRaceWords.LevelLocal] = 1;
        c.Locals.Ints[ForkRaceWords.RequestLocal] = ForkRaceWords.Uurhoon;
        Assert.True(ForkRaceWords.Take(w, c, -1));
        int dex = CreatureRules.AbilityModifier(w, c, NwRules.AbilityDex);
        Assert.Equal(dex, ForkRaceWords.Penetration(w, c));
        Step(w, 7);
        Assert.Equal(1 + dex, m["hb"]);
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Step(w, 6);
        Assert.Equal(1, m["out"]);
        Assert.False(c.Locals.Ints.ContainsKey("MagicPowerAura"));
    }

    [DataFact]
    public void AUserDefinedEventOfTheAreaHasItsSpellsGain()
    {
        var (w, c) = Make(false);
        var m = w.Module.Locals.Ints;
        Script(w, "adc_user", string.Format(Log, "user", "GetAreaOfEffectCreator()"));
        w.System<SpellSystem>().RunImpact(c, Info(c, ForkMetaMagic.HeightenMeta(2)), impactScript: "adc_make");
        var aoe = Assert.Single(c.Area!.Objects.OfType<AreaOfEffect>());
        aoe.Scripts["OnUserDefined"] = "adc_user";
        w.RunEvent(aoe, "OnUserDefined", new EventContext());
        Assert.Equal(3, m["user"]);
        Assert.False(c.Locals.Ints.ContainsKey("PRC_DC_ADJUSTMENT"));
    }
}
