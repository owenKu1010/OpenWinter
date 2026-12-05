using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// A prestige class raising an arcane and a divine class at each level, each chosen apiece (classes.2da
/// ForkCastAdvance "2": Races of the Wild arcane hierophant, DMG mystic theurge).
/// </summary>
public class CastAdvanceTwoTests
{
    const int Cleric = 2, Druid = 3, Sorcerer = 9, Wizard = 10, PaleMaster = 34, SecondProvider = 4;

    /// <summary>The Prelude's rules with the pale master made a two-kind class (both kinds every level).</summary>
    static (World, Creature) Make(bool classic = false, bool second = false)
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var lines = Encoding.UTF8.GetString(rm.Read("classes", ResType.TwoDA)!).Replace("\r", "").Split('\n').ToList();
        int header = lines.FindIndex(2, l => l.Trim().Length > 0);
        var have = lines[header].Split(' ', '\t', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var header2 = lines[header].Split(' ', '	', StringSplitOptions.RemoveEmptyEntries);
        var add = new[] { ("ForkCastAdvance", "2"), ("ArcCastProg", "1111111111"), ("DivCastProg", "1111111111") }.Where(x => !have.Contains(x.Item1)).ToList();
        Assert.Contains(add, x => x.Item1 == "ForkCastAdvance");
        lines[header] += " " + string.Join(" ", add.Select(x => x.Item1));
        for (int i = header + 1; i < lines.Count; i++)
        {
            if (lines[i].Trim().Length == 0) continue;
            string id = lines[i].TrimStart().Split(' ', '	')[0];
            bool pm = id == PaleMaster.ToString() || (second && id == SecondProvider.ToString());
            if (second && id == SecondProvider.ToString() && Array.FindIndex(header2, h => h.Equals("PreReqTable", StringComparison.OrdinalIgnoreCase)) is >= 0 and var pre)
            {
                // The second provider stands in for any prestige class: drop its own prerequisites (the class limit is raised below).
                var tok = lines[i].Split(' ', '	', StringSplitOptions.RemoveEmptyEntries);
                tok[pre + 1] = "****";
                lines[i] = string.Join(" ", tok);
            }
            lines[i] += " " + string.Join(" ", add.Select(x => pm ? x.Item2 : "****"));
        }
        var src = new MemorySource("cast advance two");
        src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes(string.Join("\n", lines)));
        src.Set(ResKey.Of("ruleset", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n  Label Value\r\n0 MULTICLASS_LIMIT " + (second ? "6" : "5") + "\r\n"));
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.True(CreatureRules.AdvancesTwoKinds(w, PaleMaster));

        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, 6, Sorcerer));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        c.LawfulChaotic = c.GoodEvil = 50;
        // The pale master's own prerequisites (CLS_PRES_PALEMA: Skill Focus Lore, 8 ranks of Lore) and the shifter's none we rely on.
        c.Feats.Add(180);
        c.Skills[7] = 8;
        c.Experience = CreatureRules.XPForLevel(w, 30);
        for (int i = 1; i < 6; i++) Level(w, c, Sorcerer);
        Level(w, c, Wizard);
        Level(w, c, Cleric);
        Level(w, c, Druid);
        return (w, c);
    }

    static LevelPlan Level(World w, Creature c, int cls, int arcane = -1, int divine = -1)
    {
        var ch = PackageBuilder.Complete(w, c, new LevelChoice { Class = cls }, player: false);
        ch.Spells.Clear(); // a package fills spells in; the plan below says which ones this level really learns
        ch.CastAdvance = arcane;
        ch.CastAdvanceDivine = divine;
        var plan = ProgressionRules.Plan(w, c, ch, player: false);
        foreach (var pick in plan.Spells)
            foreach (var (lvl, n) in pick.PerLevel)
            {
                var have = ch.Spells.GetValueOrDefault(lvl) ?? new List<int>();
                if (have.Count < n) ch.Spells[lvl] = have.Concat(pick.Choices[lvl].Except(have)).Take(n).ToList();
            }
        plan = ProgressionRules.Plan(w, c, ch, player: false);
        Assert.True(plan.Ok, string.Join("; ", plan.Errors.Select(e => e.Message)));
        LevelApplier.Apply(w, c, ch, plan, hitDie: 4);
        return plan;
    }

    [DataFact]
    public void EachLevelRaisesTheArcaneAndTheDivineClassChosenForIt()
    {
        var (w, c) = Make();
        var first = Level(w, c, PaleMaster, Wizard, Druid);
        Assert.Equal((Wizard, Druid), (first.CastAdvance, first.CastAdvanceDivine));
        Assert.Equal(new[] { Sorcerer, Wizard }, first.CastAdvanceChoices);
        Assert.Equal(2, first.CastAdvanceDivineChoices.Count);
        Assert.Equal((6, 2, 1, 2), (CreatureRules.CasterLevel(w, c, Sorcerer), CreatureRules.CasterLevel(w, c, Wizard),
            CreatureRules.CasterLevel(w, c, Cleric), CreatureRules.CasterLevel(w, c, Druid)));

        // Nothing chosen: the highest caster level of each kind.
        var second = Level(w, c, PaleMaster);
        Assert.Equal((Sorcerer, Druid), (second.CastAdvance, second.CastAdvanceDivine));
        Assert.Equal((7, 2, 1, 3), (CreatureRules.CasterLevel(w, c, Sorcerer), CreatureRules.CasterLevel(w, c, Wizard),
            CreatureRules.CasterLevel(w, c, Cleric), CreatureRules.CasterLevel(w, c, Druid)));

        // A divine class that is not of the kind is refused.
        var ch = PackageBuilder.Complete(w, c, new LevelChoice { Class = PaleMaster }, player: false);
        ch.CastAdvanceDivine = Wizard;
        Assert.Contains(ProgressionRules.Plan(w, c, ch, player: false).Errors, e => e.Code == "cast-advance");

        var loaded = w.Creatures.FromTemplate(Gff.Read(Gff.Write(ObjectSerializer.CreatureGff(w, c, 0, asCharacter: true), "BIC ")));
        Assert.Equal(3, CreatureRules.CasterLevel(w, loaded, Druid));
        Assert.True(CreatureRules.LevelDown(w, c));
        Assert.Equal((6, 2), (CreatureRules.CasterLevel(w, c, Sorcerer), CreatureRules.CasterLevel(w, c, Druid)));
    }

    [DataFact]
    public void UnrecordedLevelsGoToTheFirstClassOfEachKind()
    {
        var (w, c) = Make();
        Level(w, c, PaleMaster, Wizard, Druid);
        var e = c.Template.GetList("LvlStatList")[^1];
        e.Remove(CreatureRules.CastAdvanceField);
        e.Remove(CreatureRules.CastAdvanceDivineField);
        foreach (var k in c.Classes) k.CastAdvance = null;
        Assert.Equal((7, 1, 2, 1), (CreatureRules.CasterLevel(w, c, Sorcerer), CreatureRules.CasterLevel(w, c, Wizard),
            CreatureRules.CasterLevel(w, c, Cleric), CreatureRules.CasterLevel(w, c, Druid)));
    }

    /// <summary>Two two-kind classes together (mystic theurge with arcane hierophant): each adds its own levels to the classes it was given.</summary>
    [DataFact]
    public void TwoTwoKindClassesStackOnTheSameClasses()
    {
        var (w, c) = Make(second: true);
        Assert.True(CreatureRules.AdvancesTwoKinds(w, SecondProvider));
        Level(w, c, PaleMaster, Wizard, Druid);
        var plan = Level(w, c, SecondProvider, Wizard, Cleric);
        Assert.Equal((Wizard, Cleric), (plan.CastAdvance, plan.CastAdvanceDivine));
        (int, int, int, int) Now(Creature k) => (CreatureRules.CasterLevel(w, k, Sorcerer), CreatureRules.CasterLevel(w, k, Wizard),
            CreatureRules.CasterLevel(w, k, Cleric), CreatureRules.CasterLevel(w, k, Druid));
        Assert.Equal((6, 3, 2, 2), Now(c));
        var loaded = w.Creatures.FromTemplate(Gff.Read(Gff.Write(ObjectSerializer.CreatureGff(w, c, 0, asCharacter: true), "BIC ")));
        Assert.Equal((6, 3, 2, 2), Now(loaded));
        Assert.True(CreatureRules.LevelDown(w, c));
        Assert.Equal((6, 2, 1, 2), Now(c));

        // Levels of the second class with no record go the old way (first class of each kind), the first class's stay put.
        var (w2, c2) = Make(second: true);
        Level(w2, c2, PaleMaster, Wizard, Druid);
        Level(w2, c2, SecondProvider, Wizard, Cleric);
        var e = c2.Template.GetList("LvlStatList")[^1];
        e.Remove(CreatureRules.CastAdvanceField);
        e.Remove(CreatureRules.CastAdvanceDivineField);
        foreach (var k in c2.Classes.Where(k => k.Class == SecondProvider)) k.CastAdvance = null;
        Assert.Equal((7, 2, 2, 2), (CreatureRules.CasterLevel(w2, c2, Sorcerer), CreatureRules.CasterLevel(w2, c2, Wizard),
            CreatureRules.CasterLevel(w2, c2, Cleric), CreatureRules.CasterLevel(w2, c2, Druid)));
    }

    [DataFact]
    public void TheClassicRulesAskToo()
    {
        var (w, c) = Make(classic: true);
        var plan = Level(w, c, PaleMaster, Wizard, Druid);
        Assert.Equal((Wizard, Druid), (plan.CastAdvance, plan.CastAdvanceDivine));
        Assert.Equal(2, CreatureRules.CasterLevel(w, c, Druid));
    }
}
