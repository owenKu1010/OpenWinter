using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 378 (3, 5, 6): what a taken variant adds to the companion's level and to trap sense, and its leave-the-area flag.</summary>
public class ForkVariantRiderTests
{
    const int Human = 6, Fighter = 4;

    static (World, Creature) Make(bool classic = false, string replace = "****", int cls = Fighter)
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var src = new MemorySource("variant riders");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Set(ForkVariants.SlotTable, $"    Class Slot Name Kind Feats Levels\n0   {Fighter} PLAIN **** FEAT 100 1\n1   {cls} TRAP_SENSE **** SCRIPT **** ****\n2   {cls} COMPANION **** FEAT {NwRules.FeatAnimalCompanion} 1\n");
        Set(ForkVariants.VariantTable,
            "    Label Name Desc Class Kind Replaces Gives Races Excludes System Level Align Max Domain TrapSense Companion LeaveOnSave FoeStep FoeBoost FoeSkills CompanionRow ReplaceSpells PickTable PickGroup PickCount PickFree CompanionList FoeEvery FoeTypes TrapFind SearchSkill DisarmSeconds BookFree DomainSlot DisarmMagic TrapBreak TrapGuard BreakStr WallSlam\n" +
            $"0   Rider **** **** {cls} ALT PLAIN **** **** **** **** 0 **** 0 **** 2 4:2+1;3:1 1 3 1 7 2 {replace} vpicks Rider 2 1 1;2 3 {CombatK.FavoredEnemies.First(f => f.Race == 1).Feat} 1 17:-5 2 V:2 1 1 1 2:2;6:4 2:5;6:10 2:4d6x2;6:8d6x3\n" +
            $"1   Plain **** **** {cls} ALT PLAIN **** **** **** **** 0 **** 0 **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** ****\n" +
            $"2   Listed **** **** {cls} ALT PLAIN **** **** **** **** 0 **** 0 **** **** **** **** **** **** **** **** **** **** **** **** **** 1;2 **** **** **** **** **** **** **** **** **** **** **** ****\n" +
            $"5   ElemLike **** **** {cls} ALT COMPANION **** **** **** **** 0 **** 0 **** **** **** **** **** **** **** **** **** **** **** **** **** 3;5 **** **** **** **** **** **** **** **** **** **** **** ****\n" +
            $"6   NoPet **** **** {cls} ALT COMPANION **** **** **** **** 0 **** 0 **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** ****\n" +
            $"4   Totem **** **** {cls} ALT TRAP_SENSE **** **** **** **** 0 **** 0 **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** ****\n");
        Set("vpicks", "    Label FeatIndex GrantedOnLevel\n0   A 0 0\n1   B 1 1\n2   C 2 1\n");
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, Human, cls));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        return (w, c);
    }

    [DataFact]
    public void AVariantAddsToTheCompanionsLevelTrapSenseAndLeavesTheAreaOnASave()
    {
        var (w, c) = Make();
        c.Classes.First(k => k.Class == Fighter).Level = 6;
        Assert.Equal(0, ForkVariantEffects.CompanionLevels(w, c));
        Assert.Equal(0, ForkVariantEffects.TrapSense(w, c));
        Assert.False(ForkVariantEffects.LeavesOnSave(w, c));
        c.Locals.Strings[ForkVariants.Local + Fighter] = "Plain";                       // a variant without the columns does nothing
        Assert.Equal(0, ForkVariantEffects.TrapSense(w, c));

        c.Locals.Strings[ForkVariants.Local + Fighter] = "Rider";
        Assert.Equal(6 / 2 + 1, ForkVariantEffects.CompanionLevels(w, c));              // 4:2+1; no druid levels for 3:1
        Assert.Equal(2, ForkVariantEffects.TrapSense(w, c));
        Assert.Equal(2, ForkClassCounts.TrapSense(w, c));                               // on top of the classes' own (a fighter has none)
        Assert.True(ForkVariantEffects.LeavesOnSave(w, c));
        int master = CreatureRules.MasterLevel(w, c, NwRules.AssociateCompanion);
        c.Locals.Strings.Remove(ForkVariants.Local + Fighter);
        Assert.Equal(master - 4, CreatureRules.MasterLevel(w, c, NwRules.AssociateCompanion));

        var (cw, cc) = Make(classic: true);
        cc.Locals.Strings[ForkVariants.Local + Fighter] = "Rider";
        Assert.Equal(0, ForkVariantEffects.CompanionLevels(cw, cc));                    // the classic rules: nothing
        Assert.Equal(0, ForkVariantEffects.TrapSense(cw, cc));
        Assert.False(ForkVariantEffects.LeavesOnSave(cw, cc));
    }

    [DataFact]
    public void AVariantFixesTheFavouredEnemyStepItsSkillsTheCompanionAndSwapsSpells()
    {
        var (w, c) = Make();
        var skills = w.Resources.TwoDA("skills");
        int bluff = Enumerable.Range(0, skills.RowCount).First(r => skills.Get(r, "Label") == "Bluff");
        var elf = CombatK.FavoredEnemies.First(f => f.Race == 1).Feat;
        var orc = CombatK.FavoredEnemies.First(f => f.Race == 14).Feat;
        Assert.Equal(2, ForkFavoredEnemy.StepOf(w, c, elf));
        Assert.True(ForkFavoredEnemy.Helps(w, c, bluff));
        Assert.Equal(-1, ForkVariantEffects.CompanionRow(w, c));

        c.Locals.Strings[ForkVariants.Local + Fighter] = "Rider";
        Assert.Equal(3, ForkFavoredEnemy.StepOf(w, c, elf));                            // FoeBoost 1 (elves) at FoeStep 3
        Assert.Equal(2, ForkFavoredEnemy.StepOf(w, c, orc));                            // the others stay at 2
        c.Feats.Add(elf);
        Assert.Equal(3, ForkFavoredEnemy.Amount(w, c, elf));
        Assert.False(ForkFavoredEnemy.Helps(w, c, bluff));                              // FoeSkills names skill 7 instead of the five
        Assert.True(ForkFavoredEnemy.Helps(w, c, 7));
        Assert.Equal(2, ForkVariantEffects.CompanionRow(w, c));

        // ReplaceSpells: entangle-like swap on the ranger's list
        var spells = w.Resources.TwoDA("spells");
        int ranger = 7;
        int old = Enumerable.Range(0, spells.RowCount).First(r => spells.GetInt(r, "Ranger", -1) == 1);
        int other = Enumerable.Range(0, spells.RowCount).First(r => spells.GetInt(r, "Ranger", -1) < 0 && spells.Get(r, "Label").Length > 0 && r != old);
        var (sw, sc) = Make(replace: $"{old}>{other}");
        sc.Locals.Strings[ForkVariants.Local + ranger] = "Rider";
        Assert.Equal([(old, other, -1)], ForkVariantEffects.SpellSwaps(sw, sc, ranger));
        Assert.Equal(-1, CreatureRules.SpellLevelFor(sw, sc, ranger, old));
        Assert.Equal(1, CreatureRules.SpellLevelFor(sw, sc, ranger, other));
        Assert.Contains(other, CreatureRules.ClassSpellsFor(sw, sc, ranger, 1));
        Assert.DoesNotContain(old, CreatureRules.ClassSpellsFor(sw, sc, ranger, 1));
        Assert.Equal(-1, CreatureRules.SpellLevelForCaller(sw, sc, ranger, old));                // a script of that creature: GetSpellLevelByClass follows the variant
        Assert.Equal(1, CreatureRules.SpellLevelForCaller(sw, sc, ranger, other));
        Assert.Equal(1, CreatureRules.SpellLevelForCaller(sw, null, ranger, old));               // no creature: the class's list
        sc.Locals.Strings.Remove(ForkVariants.Local + ranger);
        Assert.Equal(1, CreatureRules.SpellLevelFor(sw, sc, ranger, old));              // without the variant, the list as it was
        Assert.Equal(-1, CreatureRules.SpellLevelFor(sw, sc, ranger, other));

        // request 453: "old>" takes a spell off the list, ">new@level" puts one on at a stated level
        var (rw, rc) = Make(replace: $"{old}>;>{other}@2");
        rc.Locals.Strings[ForkVariants.Local + ranger] = "Rider";
        Assert.Equal([(old, -1, -1), (-1, other, 2)], ForkVariantEffects.SpellSwaps(rw, rc, ranger));
        Assert.Equal(-1, CreatureRules.SpellLevelFor(rw, rc, ranger, old));
        Assert.Equal(2, CreatureRules.SpellLevelFor(rw, rc, ranger, other));
        Assert.Contains(other, CreatureRules.ClassSpellsFor(rw, rc, ranger, 2));
        Assert.DoesNotContain(other, CreatureRules.ClassSpellsFor(rw, rc, ranger, 1));
        Assert.DoesNotContain(old, CreatureRules.ClassSpellsFor(rw, rc, ranger, 1));

        var (cw, cc) = Make(classic: true);
        cc.Locals.Strings[ForkVariants.Local + Fighter] = "Rider";
        Assert.Equal(2, ForkFavoredEnemy.StepOf(cw, cc, elf));                          // the classic rules: nothing
        Assert.Equal(-1, ForkVariantEffects.CompanionRow(cw, cc));
    }

    [DataFact]
    public void AVariantGivesAPickGroupAtTheLevelsOfWhatItReplacesAndAListOfCompanions()
    {
        var (w, c) = Make();
        Assert.Empty(ForkPickGroups.For(w, c, Fighter, 1));                              // no variant taken
        c.Locals.Strings[ForkVariants.Local + Fighter] = "Rider";
        var g = Assert.Single(ForkPickGroups.For(w, c, Fighter, 1));                     // the replaced slot's level 1
        Assert.Equal("Rider", g.Key);
        Assert.Equal(2, g.Slots);
        Assert.True(g.NoPrereq);
        Assert.Equal([0, 1, 2], g.Feats.Keys.OrderBy(k => k));
        Assert.Equal(0, Assert.Single(ForkPickGroups.For(w, c, Fighter, 2)).Slots);      // other levels: no picks, feats still reserved
        Assert.Equal([1, 2], ForkVariantEffects.CompanionList(w, c));
        c.Locals.Strings[ForkVariants.Local + Fighter] = "Plain";
        Assert.Empty(ForkPickGroups.For(w, c, Fighter, 1));
        Assert.Empty(ForkVariantEffects.CompanionList(w, c));
        var (cw, cc) = Make(classic: true);
        cc.Locals.Strings[ForkVariants.Local + Fighter] = "Rider";
        Assert.Empty(ForkPickGroups.For(cw, cc, Fighter, 1));
    }

    [DataFact]
    public void AVariantSetsHowOftenFavouredEnemiesRiseAndWhichMayRise()
    {
        var (w, c) = Make();
        var elf = CombatK.FavoredEnemies.First(f => f.Race == 1).Feat;
        var orc = CombatK.FavoredEnemies.First(f => f.Race == 14).Feat;
        c.Classes.Add(new CreatureClass { Class = NwRules.ClassRanger, Level = 6 });
        c.Feats.Add(elf);
        c.Feats.Add(orc);
        Assert.Equal(5, ForkFavoredEnemy.Every(w, c));
        Assert.Equal(1, ForkFavoredEnemy.Steps(w, c));
        Assert.Equal([elf, orc], ForkFavoredEnemy.Raisable(w, c));

        c.Locals.Strings[ForkVariants.Local + Fighter] = "Rider";
        Assert.Equal(3, ForkFavoredEnemy.Every(w, c));                                  // FoeEvery 3: a rise every third ranger level
        Assert.Equal(2, ForkFavoredEnemy.Steps(w, c));
        Assert.Equal([elf], ForkFavoredEnemy.Raisable(w, c));                           // FoeTypes: only the elf enemy may rise

        var (cw, cc) = Make(classic: true);
        cc.Classes.Add(new CreatureClass { Class = NwRules.ClassRanger, Level = 6 });
        cc.Feats.Add(elf);
        cc.Locals.Strings[ForkVariants.Local + Fighter] = "Rider";
        Assert.Equal(5, ForkFavoredEnemy.Every(cw, cc));                                // the classic rules: nothing
        Assert.Equal([elf], ForkFavoredEnemy.Raisable(cw, cc));

    }

    [DataFact]
    public void AVariantsCompanionListAndFixedRowGoThroughALevelUp()
    {
        const int Druid = 3;
        var (w, c) = Make(cls: Druid);
        c.Locals.Strings[ForkVariants.Local + Druid] = "Rider";                           // CompanionList 1;2 and CompanionRow 7 (the row wins)
        var plan = ProgressionRules.Plan(w, c, new LevelChoice { Class = Druid, Companion = 1 }, player: false, checkVariables: false);
        Assert.True(plan.PickCompanion);
        Assert.Contains(plan.Errors, e => e.Message == "Its variant fixes the animal companion.");
        c.Locals.Strings[ForkVariants.Local + Druid] = "Plain";
        Assert.Empty(ProgressionRules.Plan(w, c, new LevelChoice { Class = Druid, Companion = 1 }, player: false, checkVariables: false).CompanionList);
    }

    [DataFact]
    public void AVariantsCompanionListLimitsThePickInALevelUp()
    {
        const int Druid = 3;
        var (w, c) = Make(cls: Druid);
        c.Locals.Strings[ForkVariants.Local + Druid] = "Listed";
        var bad = ProgressionRules.Plan(w, c, new LevelChoice { Class = Druid, Companion = 0 }, player: false, checkVariables: false);
        Assert.True(bad.PickCompanion);
        Assert.Contains(bad.Errors, e => e.Message == "Its variant limits the animal companion to a few kinds.");
        Assert.All(bad.CompanionList, k => Assert.Contains(k, new[] { 1, 2 }));
        var ok = ProgressionRules.Plan(w, c, new LevelChoice { Class = Druid, Companion = 1 }, player: false, checkVariables: false);
        Assert.DoesNotContain(ok.Errors, e => e.Message == "Its variant limits the animal companion to a few kinds.");
        Assert.Empty(ok.CompanionHidden);
    }

    /// <summary>F8-74: the companions a variant lists (a druid's elementals) are not offered to, nor taken by, a druid without it.</summary>
    [DataFact]
    public void AVariantsOwnCompanionsAreNotForAMasterWithoutIt()
    {
        const int Druid = 3;
        const string Only = "That animal companion comes only with a class variant.";
        var (w, c) = Make(cls: Druid);
        Assert.Equal([1, 2, 3, 5], ForkVariantEffects.VariantOnlyCompanions(w).OrderBy(k => k));     // Listed 1;2, ElemLike 3;5, Rider's fixed row 2
        var bad = ProgressionRules.Plan(w, c, new LevelChoice { Class = Druid, Companion = 1 }, player: false, checkVariables: false);
        Assert.True(bad.PickCompanion);
        Assert.Equal([1, 2, 3, 5], bad.CompanionHidden);
        Assert.Contains(bad.Errors, e => e.Message == Only);
        var ok = ProgressionRules.Plan(w, c, new LevelChoice { Class = Druid, Companion = 0 }, player: false, checkVariables: false);
        Assert.DoesNotContain(ok.Errors, e => e.Message == Only);

        var (cw, cc) = Make(classic: true, cls: Druid);                                     // the classic rules: no variants, nothing hidden
        Assert.Empty(ForkVariantEffects.VariantOnlyCompanions(cw));
        Assert.DoesNotContain(ProgressionRules.Plan(cw, cc, new LevelChoice { Class = Druid, Companion = 1 }, player: false, checkVariables: false).Errors, e => e.Message == Only);
    }

    /// <summary>F8-74: a variant replacing the animal companion but naming its own companions keeps the companion feat; one naming none takes it away.</summary>
    [DataFact]
    public void AVariantNamingItsCompanionsKeepsTheCompanionFeat()
    {
        const int Druid = 3;
        var (w, c) = Make(cls: Druid);
        c.Locals.Strings[ForkVariants.Local + Druid] = "ElemLike";
        Assert.True(ForkVariantEffects.NamesCompanions(w, c, Druid));
        Assert.DoesNotContain(NwRules.FeatAnimalCompanion, ForkVariants.SuppressedFeats(w, c, Druid));
        c.Locals.Strings[ForkVariants.Local + Druid] = "NoPet";
        Assert.False(ForkVariantEffects.NamesCompanions(w, c, Druid));
        Assert.Contains(NwRules.FeatAnimalCompanion, ForkVariants.SuppressedFeats(w, c, Druid));
    }

    [DataFact]
    public void AVariantFindsTrapsLikeARogueSearchesWithAnotherSkillAndDisarmsFaster()
    {
        var (w, c) = Make();
        var skills = w.System<SkillSystem>();
        Assert.Equal("Spot", w.Resources.TwoDA("skills").Get(17, "Label"));
        c.Locals.Strings[ForkVariants.Local + Fighter] = "Plain";
        Assert.False(ForkVariantEffects.TrapFind(w, c));
        Assert.False(ForkVariantEffects.DisarmMagic(w, c));
        Assert.Empty(ForkVariantEffects.SearchSkills(w, c));
        Assert.Equal(0f, ForkVariantEffects.DisarmSeconds(w, c));
        Assert.Equal(4.5f, skills.TrapSkillDuration(SkillIds.DisableTrap, 0, c));

        c.Locals.Strings[ForkVariants.Local + Fighter] = "Rider";
        Assert.True(ForkVariantEffects.TrapFind(w, c));
        Assert.True(ForkVariantEffects.DisarmMagic(w, c));
        Assert.Equal(new[] { (17, -5) }, ForkVariantEffects.SearchSkills(w, c));
        Assert.Equal(2f, skills.TrapSkillDuration(SkillIds.DisableTrap, 0, c));         // quicker disarms
        Assert.Equal(4.5f, skills.TrapSkillDuration(SkillIds.SetTrap, 0, c));           // setting is not
        // Spot well above Search: at -5 it meets a DC of 1 + its modifier - 5 by taking a 1, and no DC above that.
        c.Skills[17] = 40;
        skills.Dice = _ => 1;
        c.DetectMode = true;
        int viaSpot = skills.Bonus(c, 17) - 5;
        Assert.True(viaSpot > skills.Bonus(c, 14));
        Assert.True(skills.SearchCheck(c, 1 + viaSpot));
        Assert.False(skills.SearchCheck(c, 2 + viaSpot));
        c.Locals.Strings[ForkVariants.Local + Fighter] = "Plain";
        Assert.False(skills.SearchCheck(c, 1 + viaSpot));
        // Past the rogue-only DC 35 the variant finds, a plain fighter never does.
        c.Skills[17] = 60;
        skills.Dice = _ => 20;
        Assert.False(skills.SearchCheck(c, 36));
        c.Locals.Strings[ForkVariants.Local + Fighter] = "Rider";
        Assert.True(skills.SearchCheck(c, 36));
    }

    [DataFact]
    public void AVariantPutsASchoolsSpellsInTheBookWhenANewSpellLevelOpens()
    {
        const int Wizard = 10;
        var (w, c) = Make(cls: Wizard);
        var cc = c.Classes.First(k => k.Class == Wizard);
        cc.Level = 2;                                                                    // the next level opens the second spell level
        var plain = ProgressionRules.Plan(w, c, new LevelChoice { Class = Wizard }, player: true, checkVariables: false);
        Assert.False(plain.Spells.SelectMany(p => p.Granted).Any(g => g.Key == 2));
        c.Locals.Strings[ForkVariants.Local + Wizard] = "Rider";                         // BookFree V:2
        var plan = ProgressionRules.Plan(w, c, new LevelChoice { Class = Wizard }, player: true, checkVariables: false);
        var free = plan.Spells.SelectMany(p => p.Granted).Where(g => g.Key == 2).SelectMany(g => g.Value).ToList();
        Assert.Equal(2, free.Count);
        Assert.All(free, sp => Assert.Equal("V", OpenWinter.Game.Spells.SpellTable.SchoolLetter(w, sp, c).ToUpperInvariant()));
        Assert.All(plan.Spells.SelectMany(p => p.Choices).Where(ch => ch.Key == 2), ch => Assert.DoesNotContain(ch.Value, sp => free.Contains(sp)));
        // Not at a level that opens nothing new.
        cc.Level = 3;
        Assert.Empty(ProgressionRules.Plan(w, c, new LevelChoice { Class = Wizard }, player: true, checkVariables: false).Spells.SelectMany(p => p.Granted).Where(g => g.Key == 2));
    }

    [DataFact]
    public void AVariantGivesADomainSlotAtEveryLevelAndAskForADomainAtTheFirstLevel()
    {
        const int Wizard = 10;
        var (w, c) = Make(cls: Wizard);
        int plain = CreatureRules.SpellSlots(w, c, Wizard, 1), cantrips = CreatureRules.SpellSlots(w, c, Wizard, 0);
        Assert.Equal(0, ForkVariantEffects.DomainSlot(w, c, Wizard));
        c.Locals.Strings[ForkVariants.Local + Wizard] = "Rider";
        Assert.Equal(1, ForkVariantEffects.DomainSlot(w, c, Wizard));
        Assert.Equal(plain + 1, CreatureRules.SpellSlots(w, c, Wizard, 1));              // the domain slot
        Assert.Equal(cantrips, CreatureRules.SpellSlots(w, c, Wizard, 0));               // none for cantrips
        c.Locals.Strings.Remove(ForkVariants.Local + Wizard);

        c.Classes.Clear();                                                                // a first wizard level that takes the variant
        var without = ProgressionRules.Plan(w, c, new LevelChoice { Class = Wizard }, player: false, checkVariables: false);
        Assert.False(without.PickDomains);
        var plan = ProgressionRules.Plan(w, c, new LevelChoice { Class = Wizard, Variants = ["Rider"], Domain1 = -1 }, player: false, checkVariables: false);
        Assert.True(plan.PickDomains);
        Assert.Equal(1, plan.DomainCount);
        Assert.Contains(plan.Errors, e => e.Message == "Choose a domain.");
        var ok = ProgressionRules.Plan(w, c, new LevelChoice { Class = Wizard, Variants = ["Rider"], Domain1 = 0 }, player: false, checkVariables: false);
        Assert.DoesNotContain(ok.Errors, e => e.Message == "Choose a domain.");
    }

    [DataFact]
    public void DungeonScapeTrapBreakerAndDungeonCrasherColumnsReadByLevel()
    {
        var (w, c) = Make();
        var fighter = c.Classes.First(k => k.Class == Fighter);
        Assert.False(ForkVariantEffects.TrapBreak(w, c));
        c.Locals.Strings[ForkVariants.Local + Fighter] = "Rider";
        Assert.True(ForkVariantEffects.TrapBreak(w, c));
        fighter.Level = 1;
        Assert.Equal(0, ForkVariantEffects.TrapGuard(w, c));
        Assert.Equal(0, ForkVariantEffects.BreakStr(w, c));
        Assert.Null(ForkVariantEffects.WallSlam(w, c));
        fighter.Level = 3;
        Assert.Equal(2, ForkVariantEffects.TrapGuard(w, c));
        Assert.Equal(5, ForkVariantEffects.BreakStr(w, c));
        Assert.Equal((4, 6, 2), ForkVariantEffects.WallSlam(w, c));
        fighter.Level = 6;
        Assert.Equal(4, ForkVariantEffects.TrapGuard(w, c));
        Assert.Equal(10, ForkVariantEffects.BreakStr(w, c));
        Assert.Equal((8, 6, 3), ForkVariantEffects.WallSlam(w, c));
        // every saving throw against a trap gets it, others do not
        int plain = CreatureRules.SavingThrow(w, c, NwRules.SaveFort, NwRules.SaveTypeAll);
        Assert.Equal(plain + 4, CreatureRules.SavingThrow(w, c, NwRules.SaveFort, NwRules.SaveTypeTrap));
        Assert.Equal(plain, CreatureRules.SavingThrow(w, c, NwRules.SaveFort, NwRules.SaveTypeFire));
        var (cw, cc) = Make(classic: true);
        cc.Locals.Strings[ForkVariants.Local + Fighter] = "Rider";
        Assert.False(ForkVariantEffects.TrapBreak(cw, cc));
        Assert.Equal(0, ForkVariantEffects.TrapGuard(cw, cc));
    }

    [DataFact]
    public void AVariantThatGaveUpAFeatStillCountsAsHavingItForOtherFeatsPrerequisites()
    {
        foreach (bool classic in new[] { false, true })
        {
            var (w, c) = Make(classic);
            var src = new MemorySource("counts");
            src.Set(ResKey.Of(ForkVariants.VariantTable, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    Label Name Desc Class Kind Replaces Gives Races Excludes System Counts\n0   Soul **** **** " + Fighter + " ALT PLAIN **** **** **** **** " + NwRules.FeatTurnUndead + "\n"));
            w.Resources.AddFirst(src); w.Resources.ClearCaches();
            int Errors() => ProgressionRules.FeatPrerequisiteErrors(w, c, NwRules.FeatExtraTurning, new HashSet<int>()).Count(e => e.Message.Contains("requires"));
            int without = Errors();
            Assert.True(without >= 1);                                                        // Extra Turning wants Turn Undead
            c.Locals.Strings[ForkVariants.Local + Fighter] = "Soul";
            Assert.Equal(classic ? without : without - 1, Errors());                           // the variant took it away but it still counts (tabletop rules only)
            Assert.Equal(classic ? 0 : 1, ForkVariantEffects.CountsAs(w, c).Count);
        }
    }

    [DataFact]
    public void AVariantCanGiveUpTheLevelPartOfTheMonksAcAndSetTheWildShapeSizeAndTheSpontaneousCureLimit()
    {
        foreach (bool classic in new[] { false, true })
        {
            var (w, c) = Make(classic);
            var src = new MemorySource("losses");
            src.Set(ResKey.Of(ForkVariants.VariantTable, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    Label Name Desc Class Kind Replaces Gives Races Excludes System MonkAcLoss WildSize SpontCureLevel" + "\n0   Kobold **** **** " + Fighter + " ALT PLAIN **** **** **** **** 1 -1 5" + "\n1   Plain **** **** " + Fighter + " ALT PLAIN **** **** **** **** **** **** ****" + "\n"));
            w.Resources.AddFirst(src); w.Resources.ClearCaches();
            c.Classes.Add(new CreatureClass { Class = NwRules.ClassMonk, Level = 10 });
            int Dodge() => CreatureRules.ArmorClass(w, c).Dodge;
            c.Locals.Strings[ForkVariants.Local + Fighter] = "Plain";
            int plain = Dodge();
            Assert.Equal(0, ForkVariantEffects.WildShapeSizeAdjust(w, c));
            Assert.Equal(0, ForkVariantEffects.SpontaneousCureLimit(w, c));
            c.Locals.Strings[ForkVariants.Local + Fighter] = "Kobold";
            Assert.Equal(classic ? plain : plain - 10 / 5, Dodge());                              // the level part (one per five monk levels) is gone, the Wisdom part stays
            Assert.Equal(classic ? 0 : -1, ForkVariantEffects.WildShapeSizeAdjust(w, c));
            Assert.Equal(classic ? 0 : 5, ForkVariantEffects.SpontaneousCureLimit(w, c));
        }
    }
}
