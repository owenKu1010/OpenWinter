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

/// <summary>Class variants (fork_vslot, fork_variant): slots replaced, stacking by disjoint slots, when a choice can still be made.</summary>
public class ForkVariantsTests
{
    const int Human = 6, Elf = 1, Fighter = 4, Barbarian = 0;

    static (World, Creature) Make(bool classic = false, int level = 1)
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var src = new MemorySource("variants");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Set(ForkVariants.SlotTable,
            $"    Class Slot Name Kind Feats Levels\n" +
            $"0   {Fighter} TRAP_SENSE **** FEAT 100;101 3;6\n" +
            $"1   {Fighter} FAST_MOVE **** FEAT 102 1\n" +
            $"2   {Fighter} UNCANNY **** FEAT 103 2\n");
        Set(ForkVariants.VariantTable,
            "    Label Name Desc Class Kind Replaces Gives Races Excludes System Level Align Max Domain SetLocal Restore\n" +
            $"0   Sense **** **** {Fighter} ALT TRAP_SENSE 200@3 **** **** **** 0 **** 0 **** ****\n" +
            $"1   Swift **** **** {Fighter} ALT FAST_MOVE 201@1;202@5 **** **** **** 0 **** 0 **** ****\n" +
            $"2   Sense2 **** **** {Fighter} ALT TRAP_SENSE 203@3 **** **** **** 0 **** 0 **** ****\n" +
            $"3   ElfOnly **** **** {Fighter} ALT UNCANNY 204@2 {Elf} **** **** 0 **** 0 **** ****\n" +
            $"4   Rival **** **** {Fighter} ALT **** **** **** Swift **** 0 **** 0 **** ****\n" +
            $"5   Inc **** **** {Fighter} ALT **** **** **** **** INCARNUM 0 **** 0 **** ****\n" +
            $"6   Other **** **** {Barbarian} ALT TRAP_SENSE **** **** **** **** 0 **** 0 **** ****\n" +
            $"7   LawfulOnly **** **** {Fighter} ALT **** **** **** **** **** 0 LG;LN;LE 0 **** ****\n" +
            $"8   Scholar1 **** **** {Fighter} SUBLEVEL **** **** **** **** **** 2 **** 1 **** ****\n" +
            $"9   Scholar2 **** **** {Fighter} SUBLEVEL **** **** **** **** **** 4 **** 1 **** ****\n" +
            $"10  DomainOnly **** **** {Fighter} ALT **** **** **** **** **** 0 **** 0 5 **** ****\n" +
            $"11  Mount **** **** {Fighter} ALT **** **** **** **** **** 0 **** 0 **** string:X3_MOUNT=zh_dk_summon;int:OW_TEST_FLAG=3 PART\n" +
            $"12  Scholar3 **** **** {Fighter} SUBLEVEL **** **** **** **** **** 3 **** 1 **** string:OW_SCHOLAR=yes ****\n");
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, Human, Fighter));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        return (w, c);
    }

    [DataFact]
    public void VariantsThatReplaceDifferentSlotsStackAndTheSameSlotExcludes()
    {
        var (w, c) = Make(level: 0);
        c.Classes.Clear();                                                    // before the first level
        Assert.Equal(ForkVariants.Done, ForkVariants.Choose(w, c, Fighter, "Sense"));
        Assert.Equal(ForkVariants.Done, ForkVariants.Choose(w, c, Fighter, "Swift"));       // another slot: stacks
        Assert.Equal(["Sense", "Swift"], ForkVariants.Taken(c, Fighter));
        var (r, on) = ForkVariants.Check(w, c, Fighter, "Sense2");                           // the same slot: no
        Assert.Equal(ForkVariants.Conflict, r); Assert.Equal("TRAP_SENSE", on);
        Assert.Equal(ForkVariants.AlreadyHas, ForkVariants.Check(w, c, Fighter, "Sense").Result);
        Assert.Equal(ForkVariants.Conflict, ForkVariants.Check(w, c, Fighter, "Rival").Result);   // named in Excludes
        Assert.Equal([100, 101, 102], ForkVariants.SuppressedFeats(w, c, Fighter).OrderBy(x => x));
        Assert.Equal([200], ForkVariants.GrantedFeats(w, c, Fighter, 3));
        Assert.Equal([201], ForkVariants.GrantedFeats(w, c, Fighter, 1));
        Assert.Equal([202], ForkVariants.GrantedFeats(w, c, Fighter, 5));
        Assert.Empty(ForkVariants.GrantedFeats(w, c, Fighter, 2));
    }

    [DataFact]
    public void AChoiceHasToComeBeforeTheFirstReplacedSlotAndNeedsTheRightClassRaceAndSystem()
    {
        var (w, c) = Make();
        c.Classes.Clear(); c.Classes.Add(new CreatureClass { Class = Fighter, Level = 2 });
        Assert.Equal(ForkVariants.Done, ForkVariants.Check(w, c, Fighter, "Sense").Result);   // slot first at level 3
        Assert.Equal(ForkVariants.TooLate, ForkVariants.Check(w, c, Fighter, "Swift").Result); // level 1 already passed
        Assert.Equal(ForkVariants.WrongClass, ForkVariants.Check(w, c, Barbarian, "Sense").Result);
        Assert.Equal(ForkVariants.NoSuchVariant, ForkVariants.Check(w, c, Fighter, "Nothing").Result);
        Assert.Equal(ForkVariants.WrongRace, ForkVariants.Check(w, c, Fighter, "ElfOnly").Result);
        Assert.Equal(ForkVariants.Off, ForkVariants.Check(w, c, Fighter, "Inc").Result);       // new incarnum not played (off by default)
        Assert.Contains(ForkVariants.Offered(w, c, Fighter), o => o.Variant.Label == "Sense" && o.Result == ForkVariants.Done);
    }

    [DataFact]
    public void AlignmentAndTheLimitOnSubstitutionLevelsAreChecked()
    {
        var (w, c) = Make();
        c.Classes.Clear(); c.Classes.Add(new CreatureClass { Class = Fighter, Level = 0 });
        c.LawfulChaotic = 50; c.GoodEvil = 50;                                       // true neutral
        Assert.Equal(ForkVariants.WrongAlign, ForkVariants.Check(w, c, Fighter, "LawfulOnly").Result);
        c.LawfulChaotic = 90; c.GoodEvil = 10;                                       // lawful evil
        Assert.Equal(ForkVariants.Done, ForkVariants.Check(w, c, Fighter, "LawfulOnly").Result);
        c.Classes[0].Level = 1;
        Assert.Equal(ForkVariants.Done, ForkVariants.Check(w, c, Fighter, "Scholar1").Result);   // taken as level 2 is
        Assert.Equal(ForkVariants.Done, ForkVariants.Choose(w, c, Fighter, "Scholar1"));
        c.Classes[0].Level = 3;
        Assert.Equal(ForkVariants.TooMany, ForkVariants.Check(w, c, Fighter, "Scholar2").Result); // Max 1 in all
    }

    [DataFact]
    public void ADomainIsReadFromTheClassOrFromTheFirstLevelBeingTaken()
    {
        var (w, c) = Make();
        c.Classes.Clear(); c.Classes.Add(new CreatureClass { Class = Fighter, Level = 0 });
        Assert.Equal(ForkVariants.WrongDomain, ForkVariants.Check(w, c, Fighter, "DomainOnly").Result);
        Assert.Equal(ForkVariants.WrongDomain, ForkVariants.Check(w, c, Fighter, "DomainOnly", 3, 4).Result);
        Assert.Equal(ForkVariants.Done, ForkVariants.Check(w, c, Fighter, "DomainOnly", 3, 5).Result);   // being taken with the domain
        Assert.DoesNotContain(ForkVariants.Offered(w, c, Fighter), o => o.Variant.Label == "DomainOnly" && o.Result == ForkVariants.Done);
    }

    [DataFact]
    public void SetLocalIsWrittenWhenTheVariantTakesEffectAndClearedWhenItIsLost()
    {
        var (w, c) = Make();
        c.Classes.Clear(); c.Classes.Add(new CreatureClass { Class = Fighter, Level = 0 });
        Assert.Equal(ForkVariants.Done, ForkVariants.Choose(w, c, Fighter, "Mount"));
        Assert.Equal("zh_dk_summon", c.Locals.Strings["X3_MOUNT"]);                          // at once, on the choice
        Assert.Equal(3, c.Locals.Ints["OW_TEST_FLAG"]);
        c.Locals.Strings.Remove(ForkVariants.Local + Fighter);                               // the variant is no longer taken
        ForkVariantEffects.SetLocals(w, c);
        Assert.False(c.Locals.Strings.ContainsKey("X3_MOUNT"));
        Assert.False(c.Locals.Ints.ContainsKey("OW_TEST_FLAG"));
        Assert.False(c.Locals.Strings.ContainsKey(ForkVariantEffects.SetLocalList));
    }

    [DataFact]
    public void ASubstitutionLevelSetsItsVariableFromItsLevelOnAndLosingTheLevelClearsIt()
    {
        var (w, c) = Make();
        c.Classes.Clear(); c.Classes.Add(new CreatureClass { Class = Fighter, Level = 2 });
        Assert.Equal(ForkVariants.Done, ForkVariants.Choose(w, c, Fighter, "Scholar3"));
        Assert.False(c.Locals.Strings.ContainsKey("OW_SCHOLAR"));                            // level 3 not reached
        c.Classes[0].Level = 3;
        ForkVariantEffects.SetLocals(w, c);
        Assert.Equal("yes", c.Locals.Strings["OW_SCHOLAR"]);
        c.Classes[0].Level = 2;                                                              // a level taken back
        ForkVariantEffects.SetLocals(w, c);
        Assert.False(c.Locals.Strings.ContainsKey("OW_SCHOLAR"));
    }

    [DataFact]
    public void SetLocalIsOnlyForTheTabletopRulesAndTheOfferCarriesRestore()
    {
        var (w, c) = Make(classic: true);
        c.Classes.Clear(); c.Classes.Add(new CreatureClass { Class = Fighter, Level = 1 });
        c.Locals.Strings[ForkVariants.Local + Fighter] = "Mount";
        ForkVariantEffects.SetLocals(w, c);
        Assert.False(c.Locals.Strings.ContainsKey("X3_MOUNT"));
        var (w2, c2) = Make();
        c2.Classes.Clear(); c2.Classes.Add(new CreatureClass { Class = Fighter, Level = 0 });
        var offer = ForkVariants.Offer(w2, c2, Fighter);
        Assert.Equal("PART", offer.Single(o => o.Label == "Mount").Restore);
        Assert.Equal("", offer.Single(o => o.Label == "Sense").Restore);
    }

    /// <summary>The picks have to survive the client's JSON (the screen only changed the object, and the server never saw them).</summary>
    [Fact]
    public void TheVariantsPickedTravelInTheLevelChoiceJson()
    {
        var ch = new LevelChoice { Class = 10, SubLevel = "Elven_Scholar" };
        ch.Variants.Add("Tomekeeper"); ch.Variants.Add("Spellbinder");
        using var doc = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(ch.ToJson()));
        var back = LevelChoice.FromJson(doc.RootElement);
        Assert.Equal("Elven_Scholar", back.SubLevel);
        Assert.Equal(["Tomekeeper", "Spellbinder"], back.Variants);
        var copy = ch.Copy(); copy.Variants.Clear();
        Assert.Equal(2, ch.Variants.Count);                                             // a copy has its own list
    }

    [DataFact]
    public void TheClassicRulesAndAnOffSwitchGiveJustTheStandardClass()
    {
        var (w, c) = Make(classic: true);
        c.Classes.Clear();
        Assert.Equal(ForkVariants.Off, ForkVariants.Choose(w, c, Fighter, "Sense"));
        c.Locals.Strings[ForkVariants.Local + Fighter] = "Sense";                 // a leftover choice does nothing
        Assert.Empty(ForkVariants.SuppressedFeats(w, c, Fighter));
        Assert.Empty(ForkVariants.GrantedFeats(w, c, Fighter, 3));
    }

    [DataFact]
    public void ALevelGivesWhatTheVariantGivesInsteadOfWhatItReplacesAndLosesAReplacedBonusFeat()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var classes = rm.TwoDA("classes");
        string feats = classes.Get(Fighter, "FeatsTable").ToLowerInvariant(), bonus = classes.Get(Fighter, "BonusFeatsTable").ToLowerInvariant();
        var src = new MemorySource("variants level");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n" + "\n" + text));
        const int Dodge = 10, Alertness = 0;
        Set(feats, $"    FeatIndex List GrantedOnLevel\n0   {Dodge} 3 2\n");              // Dodge is a level 2 feature
        Set(bonus, "    Bonus\n0   0\n1   1\n");                                           // and so is a bonus feat
        Set(ForkVariants.SlotTable, $"    Class Slot Name Kind Feats Levels\n0   {Fighter} DODGE **** FEAT {Dodge} 2\n1   {Fighter} BFEAT **** BONUSFEAT **** 2\n");
        Set(ForkVariants.VariantTable, "    Label Name Desc Class Kind Replaces Gives Races Excludes System\n" +
            $"0   Alert **** **** {Fighter} ALT DODGE {Alertness}@2 **** **** ****\n1   NoBonus **** **** {Fighter} ALT BFEAT **** **** **** ****\n");
        rm.AddFirst(src); rm.ClearCaches();
        var w = new World(rm);
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, Human, Fighter));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        c.Experience = CreatureRules.XPForLevel(w, 10);
        LevelPlan Plan() => ProgressionRules.Plan(w, c, new LevelChoice { Class = Fighter }, player: false);

        var standard = Plan();
        Assert.Contains(Dodge, standard.AllGrantedFeats);
        Assert.Equal(1, standard.BonusFeatSlots);

        Assert.Equal(ForkVariants.Done, ForkVariants.Choose(w, c, Fighter, "Alert"));
        Assert.Equal(ForkVariants.Done, ForkVariants.Choose(w, c, Fighter, "NoBonus"));        // different slots: both
        var varied = Plan();
        Assert.DoesNotContain(Dodge, varied.AllGrantedFeats);
        Assert.Contains(Alertness, varied.AllGrantedFeats);
        Assert.Equal(0, varied.BonusFeatSlots);

        c.Locals.Ints["OW_VARIANT_OFF"] = 1;                                           // a level taken before the variants
        Assert.Contains(Dodge, Plan().AllGrantedFeats);
    }

    [DataFact]
    public void ASubstitutionLevelReplacesTheStandardLevelWithItsOwnHitDieFeatsAndBonuses()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        string feats = rm.TwoDA("classes").Get(Fighter, "FeatsTable").ToLowerInvariant();
        var src = new MemorySource("sublevel");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        const int Dodge = 10, Alertness = 0;
        Set(feats, $"    FeatIndex List GrantedOnLevel\n0   {Dodge} 3 2\n");
        Set(ForkVariants.SlotTable, $"    Class Slot Name Kind Feats Levels\n0   {Fighter} DODGE **** FEAT {Dodge} 2\n");
        Set(ForkVariants.VariantTable, "    Label Name Desc Class Kind Replaces Gives Races Excludes System Level Hd Bab Fort Ref Will\n" +
            $"0   Sub **** **** {Fighter} SUBLEVEL DODGE {Alertness}@2 {Human} **** **** 2 12 1 2 0 0\n" +
            $"1   Elf **** **** {Fighter} SUBLEVEL **** **** {Elf} **** **** 2 0 0 0 0 0\n");
        rm.AddFirst(src); rm.ClearCaches();
        var w = new World(rm);
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, Human, Fighter));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        c.Experience = CreatureRules.XPForLevel(w, 10);

        var standard = ProgressionRules.Plan(w, c, new LevelChoice { Class = Fighter }, player: false);
        var sub = ProgressionRules.Plan(w, c, new LevelChoice { Class = Fighter, SubLevel = "Sub" }, player: false);
        Assert.Equal(10, standard.HitDie);
        Assert.Equal(12, sub.HitDie);
        Assert.Contains(Dodge, standard.AllGrantedFeats);
        Assert.DoesNotContain(Dodge, sub.AllGrantedFeats);
        Assert.Contains(Alertness, sub.AllGrantedFeats);
        Assert.DoesNotContain(sub.Errors, e => e.Code == "sublevel");
        // not for another race, not a level it doesn't replace; the plan of the creature itself is unchanged
        Assert.Contains(ProgressionRules.Plan(w, c, new LevelChoice { Class = Fighter, SubLevel = "Elf" }, player: false).Errors, e => e.Code == "sublevel");
        Assert.Empty(ForkVariants.Taken(c, Fighter));

        // taken: its bonuses count from its level on
        int bab = CreatureRules.BaseAttackBonus(w, c), fort = CreatureRules.BaseSave(w, c, 1);
        c.Classes.First(k => k.Class == Fighter).Level = 2;
        int bab2 = CreatureRules.BaseAttackBonus(w, c), fort2 = CreatureRules.BaseSave(w, c, 1);
        c.Locals.Strings[ForkVariants.Local + Fighter] = "Sub";
        Assert.Equal(bab2 + 1, CreatureRules.BaseAttackBonus(w, c));
        Assert.Equal(fort2 + 2, CreatureRules.BaseSave(w, c, 1));
        Assert.Equal(12, ForkVariants.HitDieAt(w, c, Fighter, 2));
        Assert.Equal(0, ForkVariants.HitDieAt(w, c, Fighter, 3));
        _ = bab; _ = fort;
    }

    [DataFact]
    public void ThePlanOffersTheVariantsAndTakesTheOnesTheChoiceNames()
    {
        var (w, c) = Make();
        c.Classes.Clear(); c.Classes.Add(new CreatureClass { Class = Fighter, Level = 2 });
        c.Experience = CreatureRules.XPForLevel(w, 10);
        var plan = ProgressionRules.Plan(w, c, new LevelChoice { Class = Fighter }, player: false);
        // "Sense" (slot first gained at level 3) can still be taken at the third level; "Swift" (level 1) can't
        Assert.Contains(plan.Variants, v => v.Label == "Sense" && v.Result == ForkVariants.Done && v.Replaces.Any(r => r.Slot == "TRAP_SENSE"));
        Assert.DoesNotContain(plan.Variants, v => v.Label == "Swift");
        var picked = ProgressionRules.Plan(w, c, new LevelChoice { Class = Fighter, Variants = ["Sense"] }, player: false);
        Assert.DoesNotContain(picked.Errors, e => e.Code == "sublevel");
        var both = ProgressionRules.Plan(w, c, new LevelChoice { Class = Fighter, Variants = ["Sense", "Sense2"] }, player: false);   // the same slot
        Assert.Contains(both.Errors, e => e.Code == "sublevel");
        Assert.Empty(ForkVariants.Taken(c, Fighter));                                                                              // planning takes nothing
    }
}
