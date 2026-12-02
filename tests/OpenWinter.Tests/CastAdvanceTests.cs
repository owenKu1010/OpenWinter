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
/// A prestige class whose levels raise one existing spellcasting class the player picks (classes.2da ForkCastAdvance;
/// DMG 3.5 "+1 level of existing spellcasting class").
/// </summary>
public class CastAdvanceTests
{
    const int Sorcerer = 9, Wizard = 10, PaleMaster = 34;

    /// <summary>The Prelude's rules with the column written for the pale master (it raises arcane casting at levels 1, 3, 5...).</summary>
    static (World, Creature) Make(bool classic = false, int main = Sorcerer, int other = Wizard)
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var lines = Encoding.UTF8.GetString(rm.Read("classes", ResType.TwoDA)!).Replace("\r", "").Split('\n').ToList();
        int header = lines.FindIndex(2, l => l.Trim().Length > 0);
        lines[header] += " ForkCastAdvance";
        for (int i = header + 1; i < lines.Count; i++)
            if (lines[i].Trim().Length > 0) lines[i] += lines[i].TrimStart().StartsWith(PaleMaster + " ") || lines[i].TrimStart().StartsWith(PaleMaster + "\t") ? " 1" : " ****";
        var src = new MemorySource("cast advance");
        src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes(string.Join("\n", lines)));
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal("1", w.Resources.TwoDA("classes").Get(PaleMaster, CreatureRules.CastAdvanceColumn));

        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, 6, main));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        c.LawfulChaotic = c.GoodEvil = 50;
        c.Experience = CreatureRules.XPForLevel(w, 30);
        for (int i = 1; i < 6; i++) Level(w, c, main);
        Level(w, c, other);
        return (w, c);
    }

    static LevelPlan Level(World w, Creature c, int cls, int advance = -1)
    {
        var ch = PackageBuilder.Complete(w, c, new LevelChoice { Class = cls }, player: false);
        ch.CastAdvance = advance;
        var plan = ProgressionRules.Plan(w, c, ch, player: false);
        // What the package's list is short of (it has four cantrips), and the spells a raised class learns.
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

    static int Known(Creature c, int cls) => c.Classes.Single(k => k.Class == cls).KnownSpells.Sum(l => l.Count);

    [DataFact]
    public void EachLevelRaisesTheClassChosenForIt()
    {
        var (w, c) = Make();
        Assert.Equal(6, CreatureRules.CasterLevel(w, c, Sorcerer));
        Assert.Equal(1, CreatureRules.CasterLevel(w, c, Wizard));
        Assert.Equal(new[] { Sorcerer, Wizard }, CreatureRules.CastAdvanceTargets(w, c, PaleMaster));

        // Level 1 raises the wizard, as chosen.
        var first = Level(w, c, PaleMaster, Wizard);
        Assert.Equal(Wizard, first.CastAdvance);
        Assert.Equal(new[] { Sorcerer, Wizard }, first.CastAdvanceChoices);
        Assert.Equal(6, CreatureRules.CasterLevel(w, c, Sorcerer));
        Assert.Equal(2, CreatureRules.CasterLevel(w, c, Wizard));
        Assert.Equal(1, CreatureRules.CastAdvanceLevels(c, PaleMaster, Wizard));

        // Level 2 raises nothing, and can't be told to.
        var ch = PackageBuilder.Complete(w, c, new LevelChoice { Class = PaleMaster }, player: false);
        ch.CastAdvance = Sorcerer;
        Assert.Contains(ProgressionRules.Plan(w, c, ch, player: false).Errors, e => e.Code == "cast-advance");
        Assert.Equal(-1, Level(w, c, PaleMaster).CastAdvance);

        // Level 3, nothing chosen: the higher caster level, which learns the spells of its next level.
        int known = Known(c, Sorcerer), slots3 = CreatureRules.SpellSlots(w, c, Sorcerer, 3);
        var third = Level(w, c, PaleMaster);
        Assert.Equal(Sorcerer, third.CastAdvance);
        Assert.Equal(7, CreatureRules.CasterLevel(w, c, Sorcerer));
        Assert.Equal(2, CreatureRules.CasterLevel(w, c, Wizard));
        Assert.Equal(Sorcerer, CreatureRules.LastCastAdvance(c, PaleMaster));
        Assert.True(CreatureRules.SpellSlots(w, c, Sorcerer, 3) > slots3);
        int gain = Enumerable.Range(0, 10).Sum(l => ProgressionRules.KnownCount(w, Sorcerer, 7, l) - ProgressionRules.KnownCount(w, Sorcerer, 6, l));
        Assert.True(gain > 0);
        Assert.Equal(known + gain, Known(c, Sorcerer));
        Assert.Equal(7, CreatureRules.KnownSpellLevel(w, c, Sorcerer));

        // Its own next level learns from row 7 to 8.
        var own = ProgressionRules.Plan(w, c, new LevelChoice { Class = Sorcerer }, player: true);
        Assert.Equal(Enumerable.Range(0, 10).Sum(l => Math.Max(0, ProgressionRules.KnownCount(w, Sorcerer, 8, l) - ProgressionRules.KnownCount(w, Sorcerer, 7, l))),
            own.Spells.Single().PerLevel.Values.Sum());

        // Saved and loaded, the choices are still there.
        var loaded = w.Creatures.FromTemplate(Gff.Read(Gff.Write(ObjectSerializer.CreatureGff(w, c, 0, asCharacter: true), "BIC ")));
        Assert.Equal(7, CreatureRules.CasterLevel(w, loaded, Sorcerer));
        Assert.Equal(2, CreatureRules.CasterLevel(w, loaded, Wizard));

        // Losing the level takes the caster level and the spells back.
        Assert.True(CreatureRules.LevelDown(w, c));
        Assert.Equal(6, CreatureRules.CasterLevel(w, c, Sorcerer));
        Assert.Equal(known, Known(c, Sorcerer));
    }

    [DataFact]
    public void RecommendFillsForTheClassTheLevelWasToldToRaise()
    {
        // Request 269: the wizard is the default (higher caster level); the player switched to the sorcerer, who
        // learns the new spells known of its next level
        var (w, c) = Make(main: Wizard, other: Sorcerer);
        Assert.Equal(Wizard, ProgressionRules.Plan(w, c, new LevelChoice { Class = PaleMaster }, player: true).CastAdvance);
        var ch = PackageBuilder.Complete(w, c, new LevelChoice { Class = PaleMaster, CastAdvance = Sorcerer });
        Assert.Equal(Sorcerer, ch.CastAdvance);
        var plan = ProgressionRules.Plan(w, c, ch, player: true);
        Assert.Equal(Sorcerer, plan.CastAdvance);
        Assert.NotEmpty(ch.Spells.Values.SelectMany(l => l));
        Assert.DoesNotContain(plan.Errors, e => e.Code == "spells");
    }

    [DataFact]
    public void ALevelFromBeforeTheChoiceCountsTheOldWay()
    {
        var (w, c) = Make();
        Level(w, c, PaleMaster, Wizard);
        c.Template.GetList("LvlStatList")[^1].Remove(CreatureRules.CastAdvanceField);
        foreach (var k in c.Classes) k.CastAdvance = null;
        // The first arcane class the character took gets it.
        Assert.Equal(7, CreatureRules.CasterLevel(w, c, Sorcerer));
        Assert.Equal(1, CreatureRules.CasterLevel(w, c, Wizard));
    }

    [DataFact]
    public void TheClassicRulesKeepTheFirstClassOfTheKind()
    {
        var (w, c) = Make(classic: true);
        var plan = Level(w, c, PaleMaster);
        Assert.Equal(-1, plan.CastAdvance);
        Assert.Empty(plan.CastAdvanceChoices);
        Assert.Equal(7, CreatureRules.CasterLevel(w, c, Sorcerer));
        Assert.Equal(1, CreatureRules.CasterLevel(w, c, Wizard));
    }
}
