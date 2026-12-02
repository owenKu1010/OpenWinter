using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>A spontaneous caster trading a known spell as it levels (SpellSwapPlanner; PHB 3.5 sorcerer and bard).</summary>
public class SpellSwapTests
{
    const int Sorc = NwRules.ClassSorcerer;

    static (World, Creature) Sorcerer(bool pnp = true)
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        if (!pnp) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, 6, Sorc));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        c.Experience = CreatureRules.XPForLevel(w, 20);
        return (w, c);
    }

    static LevelChoice Next(World w, Creature c)
    {
        var ch = PackageBuilder.Complete(w, c, new LevelChoice { Class = Sorc });
        // The package's list is short of what the table gives (it has four cantrips).
        foreach (var pick in ProgressionRules.Plan(w, c, ch).Spells)
            foreach (var (lvl, n) in pick.PerLevel)
            {
                var have = ch.Spells.GetValueOrDefault(lvl) ?? new List<int>();
                if (have.Count < n) ch.Spells[lvl] = have.Concat(pick.Choices[lvl].Except(have)).Take(n).ToList();
            }
        return ch;
    }

    static void To(World w, Creature c, int level)
    {
        while (c.TotalLevel < level) { var e = LevelUpRequests.LevelUp(w, c, Next(w, c)); Assert.True(e.Count == 0, string.Join("; ", e.Select(x => x.Message))); }
    }

    [DataFact]
    public void TheLevelsASorcererAndABardTrade()
    {
        var (w, _) = Sorcerer();
        Assert.Equal(new[] { 4, 6, 8, 10 }, Enumerable.Range(1, 10).Where(l => SpellSwapPlanner.AtLevel(w, Sorc, l)));
        Assert.Equal(new[] { 5, 8, 11, 14 }, Enumerable.Range(1, 14).Where(l => SpellSwapPlanner.AtLevel(w, NwRules.ClassBard, l)));
        Assert.DoesNotContain(Enumerable.Range(1, 20), l => SpellSwapPlanner.AtLevel(w, NwRules.ClassWizard, l));
        var (classic, _) = Sorcerer(pnp: false);
        Assert.DoesNotContain(Enumerable.Range(1, 20), l => SpellSwapPlanner.AtLevel(classic, Sorc, l));
    }

    [DataFact]
    public void AFourthLevelSorcererTradesACantripAndLosingTheLevelGivesItBack()
    {
        var (w, c) = Sorcerer();
        To(w, c, 3);
        var known = c.Classes.Single().KnownSpells;
        var ch = Next(w, c);
        var plan = ProgressionRules.Plan(w, c, ch);
        Assert.True(plan.Ok, string.Join("; ", plan.Errors.Select(e => e.Message)));
        Assert.True(plan.CanSwapSpell);
        // Highest it casts at 4 is 2nd level: only cantrips may go.
        Assert.Equal(new[] { 0 }, plan.SpellSwapKnown.Keys);
        int old = known[0][0], fresh = plan.SpellSwapChoices[0][0];

        // A first-level spell can't go yet, and a spell of another level can't come.
        ch.SpellSwapForget = known[1][0]; ch.SpellSwapLearn = fresh;
        Assert.Contains(ProgressionRules.Plan(w, c, ch).Errors, e => e.Code == "spell-swap");
        ch.SpellSwapForget = old; ch.SpellSwapLearn = -1;
        Assert.Contains(ProgressionRules.Plan(w, c, ch).Errors, e => e.Code == "spell-swap");

        ch.SpellSwapLearn = fresh;
        ch = LevelChoice.FromJson(System.Text.Json.JsonSerializer.SerializeToElement(ch.ToJson()));
        Assert.Empty(LevelUpRequests.LevelUp(w, c, ch));
        Assert.DoesNotContain(old, known[0]);
        Assert.Contains(fresh, known[0]);

        // The level remembers what it traded.
        Assert.True(CreatureRules.LevelDown(w, c));
        Assert.Contains(old, c.Classes.Single().KnownSpells[0]);
        Assert.DoesNotContain(fresh, c.Classes.Single().KnownSpells[0]);
    }

    [DataFact]
    public void NoTradeAtALevelThatHasNone()
    {
        var (w, c) = Sorcerer();
        To(w, c, 4);
        var ch = Next(w, c);
        var plan = ProgressionRules.Plan(w, c, ch);
        Assert.False(plan.CanSwapSpell);
        ch.SpellSwapForget = c.Classes.Single().KnownSpells[0][0]; ch.SpellSwapLearn = 0;
        Assert.Contains(ProgressionRules.Plan(w, c, ch).Errors, e => e.Code == "spell-swap");
    }
}
