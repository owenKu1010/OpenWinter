using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 259: a script casts a copy of a spell for a creature, at a caster level it names, for nothing.</summary>
public class ForkCastAsTests
{
    const int Spell = 107;   // Magic Missile, its impact script replaced by one that writes down what it saw

    static void Script(World w, string name, string body)
    {
        var bytes = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile("void main(){" + body + "}", name, w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(bytes != null, error);
        w.Scripts.Register(name, new NcsProgram(name, bytes!));
    }

    static (World W, Creature C, Creature Foe) Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.EnableScripts();
        w.Register(w.Module);
        var area = new Area { ResRef = "castas", Width = 8, Height = 8 };
        w.Register(area);
        w.Areas.Add(area);
        Creature Add(Vector3 at)
        {
            var c = new Creature { MaxHitPoints = 60, CurrentHitPoints = 60 };
            for (int i = 0; i < 6; i++) c.Abilities[i] = 18;
            CreatureRules.EnsureInit(w, c);
            w.Register(c);
            w.AddToArea(c, area, at, 0);
            return c;
        }
        var c = Add(new Vector3(10, 10, 0));
        c.Classes.Add(new CreatureClass { Class = NwRules.ClassFighter, Level = 3 });
        var foe = Add(new Vector3(14, 10, 0));
        Script(w, SpellTable.ImpactScript(w, Spell),
            "object m = GetModule(); SetLocalInt(m, \"cl\", GetCasterLevel(OBJECT_SELF)); SetLocalInt(m, \"dc\", GetSpellSaveDC());"
            + "SetLocalInt(m, \"hit\", GetSpellTargetObject() == GetLocalObject(m, \"foe\") ? 1 : 2); SetLocalInt(m, \"n\", GetLocalInt(m, \"n\") + 1);");
        w.Module.Locals.Objects["foe"] = foe.Id;
        return (w, c, foe);
    }

    [DataFact]
    public void ACopyGoesOffAtOnceAtTheLevelGivenAndCostsNothing()
    {
        var (w, c, foe) = Make();
        var m = w.Module.Locals.Ints;
        c.Society.Seen.Add(foe.Id);                                   // a creature casts only at what it sees
        Assert.True(ForkCastAs.Cast(w, c, Spell, foe, Location.Invalid, 13));
        Assert.Equal((1, 13, 1), (m["n"], m["cl"], m["hit"]));        // a fighter with no spells: at once, outside the queue
        Assert.Empty(c.Actions);
        int Mod(int ability) => CreatureRules.AbilityModifier(w, c, ability);
        Assert.Equal(10 + SpellTable.Innate(w, Spell) + Mod(NwRules.AbilityCha), m["dc"]);   // no class: innate level, Charisma

        Assert.True(ForkCastAs.Cast(w, c, Spell, foe, Location.Invalid, 9, NwRules.ClassWizard, 5));
        Assert.Equal((2, 9, 10 + 5 + Mod(NwRules.AbilityInt)), (m["n"], m["cl"], m["dc"]));  // as a wizard's 5th-level spell: Intelligence

        Assert.False(ForkCastAs.Cast(w, c, -1, foe, Location.Invalid, 9));
        Assert.False(ForkCastAs.Cast(w, c, Spell, null, Location.Invalid, 9));
    }

    [DataFact]
    public void ASaveDcCanBeGivenAndATimedEffectCanBeCutShort()
    {
        var (w, c, foe) = Make();
        var m = w.Module.Locals.Ints;
        c.Society.Seen.Add(foe.Id);
        Assert.True(ForkCastAs.Cast(w, c, Spell, foe, Location.Invalid, 5, NwRules.ClassWizard, 5, 31));
        Assert.Equal(31, m["dc"]);                                    // the DC asked for, not the wizard's

        Script(w, SpellTable.ImpactScript(w, Spell),
            "ApplyEffectToObject(DURATION_TYPE_TEMPORARY, EffectAbilityIncrease(ABILITY_STRENGTH, 2), GetSpellTargetObject(), 600.0);");
        Assert.True(ForkCastAs.Cast(w, c, Spell, foe, Location.Invalid, 5, NwRules.ClassInvalid, -1, 27, 12f));
        var e = foe.Effects.Where(x => x.Type == NwRules.EffectAbilityIncrease).ToList();
        Assert.Single(e);
        Assert.Equal(27, e[0].SpellCast?.SaveDC);                     // what OW_EffectSaveDC reads
        Assert.Equal(12f, e[0].Duration);                             // 600 s cut to the 12 s asked for
        Assert.True(e[0].ExpiresAt <= w.RuleTime + 12.01);

        var (w2, c2, foe2) = Make();                                  // a new world: no cap waiting
        c2.Society.Seen.Add(foe2.Id);
        Script(w2, SpellTable.ImpactScript(w2, Spell),
            "ApplyEffectToObject(DURATION_TYPE_TEMPORARY, EffectAbilityIncrease(ABILITY_STRENGTH, 2), GetSpellTargetObject(), 600.0);");
        Assert.True(ForkCastAs.Cast(w2, c2, Spell, foe2, Location.Invalid, 5));
        Assert.Contains(foe2.Effects, x => x.Type == NwRules.EffectAbilityIncrease && x.Duration == 600f);   // without a cap: 600 s
    }

    [DataFact]
    public void ACopiedPowerRunsTheScriptForkPowersGivesIt()
    {
        var (w, c, foe) = Make();
        var table = new MemorySource("castas722");
        table.Set(ResKey.Of("fork_powers", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes($"2DA V2.0\n\n  Spell Script Augment\n0 {Spell} zz_power722 0\n"));
        w.Resources.AddFirst(table);
        w.Resources.ClearCaches();
        Script(w, "zz_power722", "object m = GetModule(); SetLocalInt(m, \"ml\", GetLocalInt(OBJECT_SELF, \"OW_PSI_ML\")); SetLocalInt(m, \"aug\", GetLocalInt(OBJECT_SELF, \"OW_PSI_AUGMENT_USED\")); SetLocalInt(m, \"cl\", GetCasterLevel(OBJECT_SELF));");
        var m = w.Module.Locals.Ints;
        c.Society.Seen.Add(foe.Id);
        c.Locals.Ints["OW_PSI_AUGMENT_USED"] = 6;                      // left by an earlier manifestation
        Assert.True(ForkCastAs.Cast(w, c, Spell, foe, Location.Invalid, 11));
        Assert.Equal((11, 0, 11), (m["ml"], m.GetValueOrDefault("aug"), m["cl"]));
        Assert.False(m.ContainsKey("n"));                              // not the spell's ImpactScript
    }
}
