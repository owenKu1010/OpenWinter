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

/// <summary>Request 380's E43 (fork_spelllist Known) and E30, E46, E73 (fork_summon).</summary>
public class ForkSummonBonusTests
{
    const int Human = 6, Sorcerer = 9, FeatMark = 28999, SpellA = 12, SpellB = 13;

    static (World, Creature) Make(string spelllist, string summon, bool classic = false)
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var src = new MemorySource("summon bonus");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Set("fork_spelllist", "    Feat Class MinLevel Spell SpellLevel ToClass Known\n" + spelllist);
        Set("fork_summon", "    Feat Class MinLevel Spell Kind Value ForUndead\n" + summon);
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, Human, Sorcerer));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        return (w, c);
    }

    static Creature Beast(World w, int race = 6)
    {
        var b = new Creature { RulesInitialised = true, BaseHitPoints = 20, CurrentHitPoints = 20, MaxHitPoints = 20, Race = (ushort)race };
        Array.Fill(b.Abilities, 10);
        w.Register(b);
        return b;
    }

    [DataFact]
    public void ASpellListRowWithKnownMakesTheSpellKnownWithoutUsingAPlace()
    {
        var (w, c) = Make($"0 {FeatMark} **** **** {SpellA} 1 **** 1\n1 {FeatMark} **** **** {SpellB} 2 **** ****\n", "");
        var cc = c.Classes.First(k => k.Class == Sorcerer);
        Assert.Equal(0, ForkSpellLists.GrantKnown(w, c));                           // the feat marks it
        c.Feats.Add(FeatMark);
        Assert.Equal(1, ForkSpellLists.GrantKnown(w, c));
        Assert.Contains(SpellA, cc.KnownSpells[1]);
        Assert.DoesNotContain(SpellB, cc.KnownSpells[2]);                           // no Known: only on the list
        Assert.Equal(0, ForkSpellLists.GrantKnown(w, c));                           // once
    }

    [DataFact]
    public void ASummonedCreatureGetsTheMastersBonuses()
    {
        var (w, master) = Make("", $"0 {FeatMark} **** **** **** STR 4 ****\n1 {FeatMark} **** **** **** HP 10 ****\n2 {FeatMark} **** **** **** FEAT 5 ****\n3 **** **** **** **** CHA 2 1\n");
        var beast = Beast(w);
        Assert.Equal(0, ForkSummonBonus.Apply(w, master, beast, 100));               // no feat
        master.Feats.Add(FeatMark);
        Assert.Equal(3, ForkSummonBonus.Apply(w, master, beast, 100));
        Assert.Equal(30, beast.MaxHitPoints);
        Assert.Equal(30, beast.CurrentHitPoints);
        Assert.Contains(5, beast.Feats);
        Assert.Equal(14, CreatureRules.AbilityScore(w, beast, NwRules.AbilityStr));
    }

    [DataFact]
    public void AnUndeadOnlyRowGivesToTheUndeadAndNothingGoesWithTheClassicRules()
    {
        var (w, master) = Make("", $"0 {FeatMark} **** **** **** HP 15 1\n");
        master.Feats.Add(FeatMark);
        var skeleton = Beast(w, NwRules.RacialTypeUndead);
        var human = Beast(w);
        Assert.Equal(1, ForkSummonBonus.Apply(w, master, skeleton, 100));
        Assert.Equal(35, skeleton.MaxHitPoints);
        Assert.Equal(0, ForkSummonBonus.Apply(w, master, human, 100));
        var (cw, cmaster) = Make("", $"0 {FeatMark} **** **** **** HP 15 ****\n", classic: true);
        cmaster.Feats.Add(FeatMark);
        Assert.Equal(0, ForkSummonBonus.Apply(cw, cmaster, Beast(cw), 100));
    }

    [DataFact]
    public void ARowCanBeLimitedToASpell()
    {
        var (w, master) = Make("", $"0 {FeatMark} **** **** 77 HP 6 ****\n");
        master.Feats.Add(FeatMark);
        Assert.Equal(0, ForkSummonBonus.Apply(w, master, Beast(w), 76));
        Assert.Equal(1, ForkSummonBonus.Apply(w, master, Beast(w), 77));
    }
}
