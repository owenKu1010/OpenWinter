using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The loremaster: what a class asks for by number, secrets by level and Intelligence, and what the secrets give.</summary>
public class ForkLoremasterTests
{
    const int Fighter = 4, Cleric = 2, Wizard = 10, Sorcerer = 9, Shadowdancer = 27, Lore = 7, Divination = 3;

    static (World W, Creature C) Make(string prereqs = "")
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        var source = new MemorySource("loremaster");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n" + text));
        Table("fork_featbonus", " Feat Kind Amount\n0 40 HP 3\n1 14 WILL 2\n2 14 FORT 2\n3 14 REF 2\n4 14 ATTACK 1\n5 14 DODGE 1\n");
        Table("fork_slotfeat", " Feat Level\n0 22 1\n1 24 2\n");
        Table("fork_extrafeat", " Feat\n0 22\n");
        Table("fork_skillfeat", " Feat Skill Class\n0 10 7 4\n");
        // At fighter 2 and 4 one of three; the second needs level + Intelligence modifier 4, the third 20.
        Table("fork_pickone", " Class Level Feat School Min\n0 4 2 22 **** 1\n1 4 2 24 **** 4\n2 4 2 14 **** 20\n3 4 4 24 **** 4\n");
        Table("cls_feat_fight", " FeatLabel FeatIndex List GrantedOnLevel OnMenu\n0 A 22 2 -1 0\n1 B 24 2 -1 0\n2 C 14 2 -1 0\n");
        if (prereqs.Length > 0)
            source.Set(ResKey.Of(w.Resources.TwoDA("classes").Get(Shadowdancer, "PreReqTable").ToLowerInvariant(), ResType.TwoDA),
                Encoding.ASCII.GetBytes("2DA V2.0\n\n LABEL ReqType ReqParam1 ReqParam2 ReqParam3\n" + prereqs));
        rm.AddFirst(source);
        var c = new Creature { Race = 6, RulesInitialised = true };
        return (w, c);
    }

    static List<string> Missing(World w, Creature c) => ProgressionRules.PrerequisiteErrors(w, c, Shadowdancer).Select(e => e.Message).ToList();

    [DataFact]
    public void AClassMayAskForSomeOfSeveralSkillsAndFeats()
    {
        var (w, c) = Make("0 a SKILLOF 7 10 2\n1 b SKILLOF 16 10 2\n2 c SKILLOF 1 10 2\n3 d FEATOF 11 3 ****\n4 e FEATOF 12 3 ****\n5 f FEATOF 25 3 ****\n6 g FEATOF 29 3 ****\n");
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 8 });
        c.Skills[7] = 10; c.Skills[16] = 9;
        c.Feats.AddRange([11, 12]);
        Assert.Equal(2, Missing(w, c).Count);
        Assert.Contains(Missing(w, c), m => m.StartsWith("Requires 10 ranks in 2 of these skills: "));
        Assert.Contains(Missing(w, c), m => m.StartsWith("Requires 3 of these feats: "));
        c.Skills[1] = 10;
        c.Feats.Add(29);
        Assert.Empty(Missing(w, c));
    }

    [DataFact]
    public void WhatAClassAsksForListsTheSameWords()
    {
        var (w, c) = Make("0 a SKILLOF 7 10 2\n1 b SKILLOF 16 10 2\n2 d FEATOF 11 2 ****\n3 e FEATOF 12 2 ****\n4 f SCHOOLSPELLS 3 7 3\n");
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 8 });
        Assert.Equal(Missing(w, c).Order(), ProgressionRules.Requirements(w, Shadowdancer).Select(r => r.Text).Order());
        Assert.Equal(3, Missing(w, c).Count);
    }

    [DataFact]
    public void AClassMayAskForDifferentSpellsOfASchool()
    {
        var (w, c) = Make("0 a SCHOOLSPELLS 3 4 3\n");
        var wizard = new CreatureClass { Class = Wizard, Level = 5, School = 0 };
        c.Classes.Add(wizard);
        c.Abilities[NwRules.AbilityInt] = 16;
        var spells = Enumerable.Range(0, 4).SelectMany(l => ProgressionRules.ClassSpells(w, Wizard, l).Where(s => SpellTable.School(w, s) == Divination).Select(s => (l, s))).ToList();
        var third = spells.First(x => x.l == 3);
        foreach (var (l, s) in spells.Where(x => x.l < 3).Take(4)) wizard.KnownSpells[l].Add(s);
        var (count, highest) = ForkFeatTables.SchoolSpells(w, c, Divination);
        Assert.True(count >= 3 && highest < 3);
        Assert.Single(Missing(w, c));                                                         // none of them third level
        wizard.KnownSpells[3].Add(third.s);
        Assert.Equal((count + 1, 3), ForkFeatTables.SchoolSpells(w, c, Divination));
        if (count + 1 >= 4) Assert.Empty(Missing(w, c));
        wizard.Level = 4;                                                                     // no third level slots: can't cast it
        Assert.Equal(count, ForkFeatTables.SchoolSpells(w, c, Divination).Count);
    }

    [DataFact]
    public void AClericCountsTheWholeListItCanPrepare()
    {
        var (w, c) = Make();
        c.Classes.Add(new CreatureClass { Class = Cleric, Level = 1 });
        c.Abilities[NwRules.AbilityWis] = 18;
        int low = ForkFeatTables.SchoolSpells(w, c, Divination).Count;
        c.Classes[0].Level = 9;
        var (high, top) = ForkFeatTables.SchoolSpells(w, c, Divination);
        Assert.True(high > low && top >= 2);
    }

    [DataFact]
    public void SecretsOpenByClassLevelPlusIntelligence()
    {
        var (w, c) = Make();
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 1 });
        c.Abilities[NwRules.AbilityInt] = 10;
        Assert.True(ForkIncantatrix.PickAllowed(w, c, Fighter, 2, 22));
        Assert.False(ForkIncantatrix.PickAllowed(w, c, Fighter, 2, 24));                      // 2 + 0 < 4
        Assert.True(ForkIncantatrix.PickAllowed(w, c, Fighter, 4, 24));
        c.Abilities[NwRules.AbilityInt] = 14;
        Assert.True(ForkIncantatrix.PickAllowed(w, c, Fighter, 2, 24));
        Assert.False(ForkIncantatrix.PickAllowed(w, c, Fighter, 2, 14));
        Assert.False(ForkIncantatrix.PickAllowed(w, c, Fighter, 3, 22));                      // not at that level
        Assert.False(ForkIncantatrix.PickIsSchool(w, Fighter, 2));
    }

    [DataFact]
    public void ASecretMayGiveAnotherFeatToChoose()
    {
        var (w, c) = Make();
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 1 });
        c.Abilities[NwRules.AbilityInt] = 14;
        c.Abilities[NwRules.AbilityDex] = 14;
        LevelPlan Plan(params int[] feats)
        {
            var ch = new LevelChoice { Class = Fighter };
            ch.Feats.AddRange(feats);
            return ProgressionRules.Plan(w, c, ch, player: false);
        }
        Assert.Equal((0, 1), (Plan().GeneralFeatSlots, Plan().BonusFeatSlots));
        Assert.Contains(24, Plan().BonusFeatChoices);
        Assert.DoesNotContain(14, Plan().BonusFeatChoices);
        Assert.Equal(0, Plan(24).GeneralFeatSlots);
        var extra = Plan(22);
        Assert.Equal(1, extra.GeneralFeatSlots);
        Assert.Contains(10, extra.GeneralFeatChoices);
        Assert.Contains(extra.Errors, e => e.Code == "feats-unspent");
        Assert.DoesNotContain(Plan(22, 10).Errors, e => e.Code.StartsWith("feat"));
        Assert.Contains(Plan(22, 10, 8).Errors, e => e.Code.StartsWith("feat"));               // only the one
        Assert.Contains(Plan(22, 24).Errors, e => e.Message == "Choose one of this level's class feats.");
        Assert.Contains(Plan(10).Errors, e => e.Code == "feats");                             // the extra slot only comes with the secret
    }

    [DataFact]
    public void SecretsAddTheirBonuses()
    {
        var (w, c) = Make();
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 4 });
        int hp = CreatureRules.HitPointBonus(w, c), ac = CreatureRules.ArmorClass(w, c).Dodge;
        int will = CreatureRules.SavingThrow(w, c, NwRules.SaveWill), fort = CreatureRules.SavingThrow(w, c, NwRules.SaveFort), reflex = CreatureRules.SavingThrow(w, c, NwRules.SaveReflex);
        c.Feats.Add(40);                                                                      // Toughness itself is a point per level
        Assert.Equal(hp + 4 + 3, CreatureRules.HitPointBonus(w, c));
        c.Feats.Add(14);                                                                      // Great Fortitude itself is +2
        Assert.Equal(will + 2, CreatureRules.SavingThrow(w, c, NwRules.SaveWill));
        Assert.Equal(reflex + 2, CreatureRules.SavingThrow(w, c, NwRules.SaveReflex));
        Assert.Equal(fort + 4, CreatureRules.SavingThrow(w, c, NwRules.SaveFort));
        Assert.Equal(ac + 1, CreatureRules.ArmorClass(w, c).Dodge);
        Assert.Equal(1, ForkFeatTables.Bonus(w, c, ForkFeatTables.Attack));
        Assert.Equal(0, ForkFeatTables.Bonus(w, new Creature { RulesInitialised = true }, ForkFeatTables.Attack));
    }

    [DataFact]
    public void TheWeaponTrickCountsForTouchAttacksByTheBook()
    {
        var (w, c) = Make();
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 4 });
        var foe = new Creature { Race = 6, RulesInitialised = true };
        var rules = new CreatureCombatRules(w);
        var touch = rules.Context(c, foe, null, false, new ScriptedDice());
        touch.Touch = true;
        int without = rules.AttackBonus(touch);
        c.Feats.Add(14);
        Assert.Equal(without + 1, rules.AttackBonus(touch));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(without, rules.AttackBonus(touch));
    }

    [DataFact]
    public void InstantMasteryIsLawful()
    {
        var (_, c) = Make();
        c.Locals.Ints["ZH_LM_SKILL"] = 6;
        Assert.Equal(0, ForkFeatTables.InstantMastery(c, 5));
        c.Feats.Add(27220);
        Assert.Equal(4, ForkFeatTables.InstantMastery(c, 5));
        Assert.Equal(0, ForkFeatTables.InstantMastery(c, 4));
    }

    [DataFact]
    public void AnExtraSlotGoesToTheBestCasterThatHasTheSpellLevel()
    {
        var (w, c) = Make();
        c.Classes.Add(new CreatureClass { Class = Wizard, Level = 3 });
        c.Classes.Add(new CreatureClass { Class = Sorcerer, Level = 2 });
        c.Abilities[NwRules.AbilityInt] = c.Abilities[NwRules.AbilityCha] = 14;
        int wizard1 = CreatureRules.SpellSlots(w, c, Wizard, 1), sorcerer1 = CreatureRules.SpellSlots(w, c, Sorcerer, 1), wizard2 = CreatureRules.SpellSlots(w, c, Wizard, 2);
        c.Feats.Add(22);
        Assert.Equal(wizard1 + 1, CreatureRules.SpellSlots(w, c, Wizard, 1));
        Assert.Equal((1, wizard1 + 1), (CreatureRules.SpellSlotBreakdown(w, c, Wizard, 1).Feats, CreatureRules.SpellSlotBreakdown(w, c, Wizard, 1).Total));
        Assert.Equal(sorcerer1, CreatureRules.SpellSlots(w, c, Sorcerer, 1));                 // the book's one slot
        c.Feats.Add(24);
        Assert.Equal(wizard2 + 1, CreatureRules.SpellSlots(w, c, Wizard, 2));
        c.Abilities[NwRules.AbilityInt] = 11;                                                 // too low for second level spells
        Assert.Equal(0, CreatureRules.SpellSlots(w, c, Wizard, 2));
        c.Classes[0].Level = 2;                                                               // no second level spells yet
        c.Abilities[NwRules.AbilityInt] = 14;
        Assert.Equal(0, CreatureRules.SpellSlots(w, c, Wizard, 2));
    }

    [DataFact]
    public void LoreAddsTheClassLevels()
    {
        var (w, c) = Make();
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 6 });
        int before = CreatureRules.SkillRank(w, c, Lore);
        c.Feats.Add(10);
        Assert.Equal(before + 6, CreatureRules.SkillRank(w, c, Lore));
    }
}
