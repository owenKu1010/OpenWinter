using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 134: under the tabletop rules a class's spell levels come from fork_splvl_pnp where it differs.</summary>
public class SpellLevelOverrideTests
{
    const int Aid = 1, AnimateDead = 2, CatsGrace = 13, Wizard = 10, Sorcerer = 9, Paladin = 6, Druid = 3, Bard = 1;

    static void Table(World w, string name, string rows)
    {
        var source = new MemorySource(name);
        source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n   SpellID Class Level\r\n" + rows));
        w.Resources.AddFirst(source);
    }

    [DataFact]
    public void TheTabletopLevelsReplaceThe2daOnlyUnderTheTabletopRules()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, _) = f.Join("Alice");
        var w = f.Server.World;
        // Tables are read once: both are in place before the first question (the classic values are checked at the end).
        Table(w, ForkSpellLevels.Table30, $"0 {AnimateDead} Wiz_Sorc 5\r\n");
        Table(w, ForkSpellLevels.PnpTable, $"0 {AnimateDead} Wiz_Sorc 4\r\n1 {Aid} Paladin ****\r\n2 {CatsGrace} {Druid} 2\r\n3 {CatsGrace} Sorcerer 3\r\n");

        Assert.Equal(4, CreatureRules.SpellLevelForClass(w, Wizard, AnimateDead));
        Assert.Equal(4, ForkSpellLevels.ClassLevel(w, AnimateDead, Sorcerer));
        Assert.Equal(4, ForkSpellLevels.ColumnLevel(w, AnimateDead, "Wiz_Sorc"));
        Assert.Equal(-1, CreatureRules.SpellLevelForClass(w, Paladin, Aid));
        Assert.Equal(2, CreatureRules.SpellLevelForClass(w, Druid, CatsGrace));
        // A row naming one class by its label leaves the other readers of the column alone.
        Assert.Equal(3, CreatureRules.SpellLevelForClass(w, Sorcerer, CatsGrace));
        Assert.Equal(2, CreatureRules.SpellLevelForClass(w, Wizard, CatsGrace));
        // Asked by column, a row for one class answers where no row names the column.
        Assert.Equal(3, ForkSpellLevels.ColumnLevel(w, CatsGrace, "Wiz_Sorc"));

        Assert.Contains(AnimateDead, ProgressionRules.ClassSpells(w, Wizard, 4));
        Assert.DoesNotContain(AnimateDead, ProgressionRules.ClassSpells(w, Wizard, 5));
        Assert.DoesNotContain(Aid, ProgressionRules.ClassSpells(w, Paladin, 2));
        Assert.Contains(CatsGrace, ProgressionRules.ClassSpells(w, Druid, 2));

        // A spell the list lost stays where the character already holds it.
        var pc = s.Creature!; pc.Classes.Clear();
        var paladin = new CreatureClass { Class = Paladin, Level = 10 }; pc.Classes.Add(paladin);
        Assert.Equal(-1, CreatureRules.SpellLevelFor(w, pc, Paladin, Aid));
        paladin.Memorized[2].Add((Aid, 0, true));
        Assert.Equal(2, CreatureRules.SpellLevelFor(w, pc, Paladin, Aid));

        // 3.0 rows come first when OW_RULES_30 is set.
        w.Module.Locals.Ints[ForkEdition.Variable] = 1;
        Assert.Equal(5, CreatureRules.SpellLevelForClass(w, Wizard, AnimateDead));
        Assert.Equal(2, CreatureRules.SpellLevelForClass(w, Druid, CatsGrace));

        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(5, CreatureRules.SpellLevelForClass(w, Wizard, AnimateDead));
        Assert.Equal(2, CreatureRules.SpellLevelForClass(w, Paladin, Aid));
        Assert.Equal(-1, CreatureRules.SpellLevelForClass(w, Druid, CatsGrace));
        Assert.Contains(Aid, ProgressionRules.ClassSpells(w, Paladin, 2));
    }
}

/// <summary>Request 136: PRC's module switches read by the book under the tabletop rules.</summary>
public class PrcSwitchTests
{
    [DataFact]
    public void AModuleSwitchReadsByTheBookUnderTheTabletopRules()
    {
        using var f = new ModuleTransitionTests.Fixture(); f.Join("Alice");
        var w = f.Server.World;
        var source = new MemorySource(ForkPrcSwitches.Table);
        source.Set(ResKey.Of(ForkPrcSwitches.Table, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Switch PnP Rules30\r\n0 PRC_PNP_MINDBLANK 1 ****\r\n1 PRC_PNP_DARKNESS_35ED 1 0\r\n2 PRC_BIOWARE_HEAL 0 ****\r\n3 PRC_PNP_TRUESEEING **** ****\r\n"));
        w.Resources.AddFirst(source);
        w.Module.Locals.Ints["PRC_BIOWARE_HEAL"] = 1; w.Module.Locals.Ints["PRC_PNP_TRUESEEING"] = 7;
        var code = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile("void main(){object m=GetModule();"
            + "SetLocalInt(m,\"a\",GetLocalInt(m,\"PRC_PNP_MINDBLANK\")+10); SetLocalInt(m,\"b\",GetLocalInt(m,\"PRC_PNP_DARKNESS_35ED\")+10);"
            + "SetLocalInt(m,\"c\",GetLocalInt(m,\"PRC_BIOWARE_HEAL\")+10); SetLocalInt(m,\"d\",GetLocalInt(m,\"PRC_PNP_TRUESEEING\")+10);}",
            "sw_probe", w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register("sw_probe", new OpenWinter.Game.Scripting.NcsProgram("sw_probe", code!));
        (int, int, int, int) Read()
        {
            w.Scripts.Run("sw_probe", w.Module.Id);
            var i = w.Module.Locals.Ints; return (i["a"] - 10, i["b"] - 10, i["c"] - 10, i["d"] - 10);
        }
        Assert.Equal((1, 1, 0, 7), Read());
        Assert.Equal(1, w.Module.Locals.Ints["PRC_BIOWARE_HEAL"]);            // the module's own value is untouched
        w.Module.Locals.Ints[ForkPrcSwitches.KeepPrefix + "PRC_BIOWARE_HEAL"] = 1;
        Assert.Equal((1, 1, 1, 7), Read());
        w.Module.Locals.Ints[ForkEdition.Variable] = 1;
        Assert.Equal((1, 0, 1, 7), Read());
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal((0, 0, 1, 7), Read());
    }
}
