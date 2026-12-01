using OpenWinter.Aurora.Formats;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Spells a class package picks when an NPC levels (LevelUpHenchman), as the original picks them (parity suite
/// package_spell_picks): only spells on the package's list, in its order, and a spellbook only from the levels the
/// class could cast before the level.
/// </summary>
public class PackageSpellPickTests
{
    static (World, Creature) Npc(int cls)
    {
        var w = new World(TestData.Module);
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, 6, cls));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        c.Experience = CreatureRules.XPForLevel(w, 20);
        return (w, c);
    }

    [DataFact]
    public void ASorcererLearnsOnlyItsPackagesSpellsInListOrder()
    {
        var (w, c) = Npc(NwRules.ClassSorcerer);
        for (int i = 1; i < 10; i++) Assert.Equal(i + 1, OpenWinter.Game.Society.HenchmanLevels.LevelUp(w, c, NwRules.ClassSorcerer, true, NwRules.ClassSorcerer));
        var known = c.Classes.Single().KnownSpells;
        // The sorcerer package's list (packspwiz1) holds four cantrips, so it stays at four.
        Assert.Equal(new[] { 37, 100, 144, 151 }, known[0]);
        Assert.Equal(new[] { 102, 174, 107, 86, 165 }, known[1]);
        Assert.Equal(new[] { 120, 115, 175, 90 }, known[2]);
        Assert.Equal(new[] { 58, 21, 176 }, known[3]);
        Assert.Equal(new[] { 172, 47 }, known[4]);
        Assert.Equal(new[] { 99 }, known[5]);
    }

    [DataFact]
    public void AWizardLearnsFromTheLevelsItCouldCastBeforeTheLevel()
    {
        var (w, c) = Npc(NwRules.ClassWizard);
        var book = c.Classes.Single().KnownSpells;
        for (int level = 2; level <= 10; level++)
        {
            var before = Enumerable.Range(0, 10).Select(l => book[l].ToList()).ToList();
            Assert.Equal(level, OpenWinter.Game.Society.HenchmanLevels.LevelUp(w, c, NwRules.ClassWizard, true, NwRules.ClassWizard));
            var learnt = Enumerable.Range(0, 10).SelectMany(l => book[l].Except(before[l]).Select(_ => l)).ToList();
            Assert.Equal(2, learnt.Count);
            Assert.All(learnt, l => Assert.Equal(ProgressionRules.MaxSpellLevel(w, NwRules.ClassWizard, level - 1), l));
        }
    }

    static int[] Prepared(Creature c, int level) => c.Classes.Single().Memorized[level].Select(m => m.Spell).Order().ToArray();

    /// <summary>A class that prepares spells gets its slots filled from the package's list (nwserver, parity suite package_memorized).</summary>
    [DataFact]
    public void AClericPreparesItsPackagesSpellsAsItLevels()
    {
        var (w, c) = Npc(NwRules.ClassCleric);
        c.Abilities[NwRules.AbilityWis] = 18;
        foreach (var l in c.Classes.Single().Memorized) l.Clear();
        void To(int level) { while (c.TotalLevel < level) Assert.NotEqual(0, OpenWinter.Game.Society.HenchmanLevels.LevelUp(w, c, NwRules.ClassCleric, true, NwRules.ClassCleric)); }
        To(3);
        Assert.Equal(new[] { 6, 32, 32, 432 }, Prepared(c, 1));
        Assert.Equal(new[] { 1, 34, 433 }, Prepared(c, 2));
        Assert.All(c.Classes.Single().Memorized[2], m => Assert.True(m.Ready));
        // What was already prepared stays; the new slot takes the spell prepared least often.
        c.Classes.Single().Memorized[1][0] = (154, 0, true);
        c.Classes.Single().Memorized[1][1] = (46, 0, true);
        var kept = c.Classes.Single().Memorized[1].ToList();
        To(4);
        Assert.Equal(kept, c.Classes.Single().Memorized[1].Take(4));
        Assert.Equal(5, c.Classes.Single().Memorized[1].Count);
        int Count(int s) => kept.Count(k => k.Spell == s);
        Assert.Equal(new[] { 32, 432, 6 }.MinBy(Count), c.Classes.Single().Memorized[1][4].Spell);
    }

    [DataFact]
    public void AWizardPreparesOnlyWhatItKnowsAndNotReadyUnlessAsked()
    {
        var (w, c) = Npc(NwRules.ClassWizard);
        foreach (var l in c.Classes.Single().Memorized) l.Clear();
        for (int level = 2; level <= 6; level++) Assert.Equal(level, OpenWinter.Game.Society.HenchmanLevels.LevelUp(w, c, NwRules.ClassWizard, false, NwRules.ClassWizard));
        var wizard = c.Classes.Single();
        Assert.NotEmpty(wizard.Memorized[2]);
        for (int l = 0; l < 10; l++)
            foreach (var m in wizard.Memorized[l].Where(m => m.Spell >= 0))
            {
                Assert.Contains(m.Spell, wizard.KnownSpells[l]);
                Assert.False(m.Ready);
            }
        // A repeat gives way to a spell learnt later.
        Assert.Equal(wizard.Memorized[2].Count, wizard.Memorized[2].Distinct().Count());
    }

    [DataFact]
    public void APlayerSorcererWithAScriptGrantedSpellStillLearnsTheRowDifference()
    {
        var (w, c) = Npc(NwRules.ClassSorcerer);
        var sorc = c.Classes.Single();
        // A cantrip granted outside levelling (a script or server plugin).
        int extra = ProgressionRules.ClassSpells(w, NwRules.ClassSorcerer, 0).First(sp => !sorc.KnownSpells[0].Contains(sp));
        sorc.KnownSpells[0].Add(extra);
        int row = ProgressionRules.KnownCount(w, NwRules.ClassSorcerer, 2, 0) - ProgressionRules.KnownCount(w, NwRules.ClassSorcerer, 1, 0);
        Assert.True(row > 0);
        var player = ProgressionRules.Plan(w, c, new LevelChoice { Class = NwRules.ClassSorcerer }, player: true);
        Assert.Equal(row, player.Spells.Single().PerLevel.GetValueOrDefault(0));
        // The package path fills up to the table's total, which the extra cantrip already reaches.
        var npc = ProgressionRules.Plan(w, c, new LevelChoice { Class = NwRules.ClassSorcerer }, player: false);
        Assert.Equal(0, npc.Spells.SingleOrDefault()?.PerLevel.GetValueOrDefault(0) ?? 0);
    }

    [DataFact]
    public void APlayersRecommendedSpellsFillWhatThePackageListLeavesOpen()
    {
        // The sorcerer package lists four cantrips; the table gives a fifth at level 2, so the recommended choice
        // of a player takes any other cantrip instead of leaving the level-up refused.
        var (w, c) = Npc(NwRules.ClassSorcerer);
        var choice = PackageBuilder.Complete(w, c, new LevelChoice { Class = NwRules.ClassSorcerer });
        var plan = ProgressionRules.Plan(w, c, choice);
        Assert.DoesNotContain(plan.Errors, e => e.Code == "spells");
        Assert.Single(choice.Spells[0]);
        // A creature levelled by its package still keeps to the list.
        var npc = PackageBuilder.Complete(w, c, new LevelChoice { Class = NwRules.ClassSorcerer }, player: false);
        Assert.False(npc.Spells.ContainsKey(0));
    }

    [DataFact]
    public void APlayerWhoseKnownSpellsWereLostLearnsThemAgainAtTheNextLevel()
    {
        // An earlier version emptied a bard's or sorcerer's known spells when the spellbook opened. The save has
        // nothing left of them, so the next level-up owes what the table gave up to the level before as well.
        var (w, c) = Npc(NwRules.ClassSorcerer);
        var sorc = c.Classes.Single();
        int had0 = ProgressionRules.KnownCount(w, NwRules.ClassSorcerer, 1, 0), had1 = ProgressionRules.KnownCount(w, NwRules.ClassSorcerer, 1, 1);
        Assert.Equal(had0, sorc.KnownSpells[0].Count);
        for (int lvl = 0; lvl < 10; lvl++) sorc.KnownSpells[lvl].Clear();
        var plan = ProgressionRules.Plan(w, c, new LevelChoice { Class = NwRules.ClassSorcerer }, player: true);
        var pick = plan.Spells.Single();
        Assert.Equal(ProgressionRules.KnownCount(w, NwRules.ClassSorcerer, 2, 0), pick.PerLevel.GetValueOrDefault(0));
        Assert.Equal(ProgressionRules.KnownCount(w, NwRules.ClassSorcerer, 2, 1), pick.PerLevel.GetValueOrDefault(1));
        Assert.True(had1 > 0);
        // The recommended choice fills all of it.
        var choice = PackageBuilder.Complete(w, c, new LevelChoice { Class = NwRules.ClassSorcerer });
        Assert.DoesNotContain(ProgressionRules.Plan(w, c, choice).Errors, e => e.Code == "spells");
        Assert.Equal(pick.PerLevel[1], choice.Spells[1].Count);
    }

    [DataFact]
    public void ACharacterWhoseKnownSpellsWereLostPicksThemAgainWithoutALevel()
    {
        var (w, c) = Npc(NwRules.ClassSorcerer);
        var sorc = c.Classes.Single();
        Assert.Equal(-1, SpellRelearn.OwedClass(w, c));
        int had0 = sorc.KnownSpells[0].Count, had1 = sorc.KnownSpells[1].Count;
        for (int lvl = 0; lvl < 10; lvl++) sorc.KnownSpells[lvl].Clear();

        Assert.Equal(NwRules.ClassSorcerer, SpellRelearn.OwedClass(w, c));
        var pick = SpellRelearn.Owed(w, c, sorc)!;
        Assert.Equal(had0, pick.PerLevel[0]);
        Assert.Equal(had1, pick.PerLevel[1]);
        // Nothing chosen, too few, or a spell off the list: refused, nothing learnt.
        Assert.NotEmpty(SpellRelearn.Learn(w, c, NwRules.ClassSorcerer, new()));
        var choice = SpellRelearn.Recommended(w, c, NwRules.ClassSorcerer);
        var wrong = choice.ToDictionary(k => k.Key, k => k.Value.ToList());
        wrong[1][0] = pick.Choices[0][0];
        Assert.Contains(SpellRelearn.Learn(w, c, NwRules.ClassSorcerer, wrong), e => e.Code == "spells");
        Assert.Empty(sorc.KnownSpells[0]);

        Assert.Empty(SpellRelearn.Learn(w, c, NwRules.ClassSorcerer, choice));
        Assert.Equal(had0, sorc.KnownSpells[0].Count);
        Assert.Equal(had1, sorc.KnownSpells[1].Count);
        Assert.Equal(-1, SpellRelearn.OwedClass(w, c));
        // A class that learns nothing from a known table is never owed.
        var (w2, wiz) = Npc(NwRules.ClassWizard);
        for (int lvl = 0; lvl < 10; lvl++) wiz.Classes.Single().KnownSpells[lvl].Clear();
        Assert.Equal(-1, SpellRelearn.OwedClass(w2, wiz));
    }
}
