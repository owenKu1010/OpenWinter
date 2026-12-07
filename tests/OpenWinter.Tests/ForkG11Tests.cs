using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 416 (G11 class variants): rage-only grapple and Evasion, save kinds by effect, Frightful Presence, conditional skill bonuses, SPEED slots, SpellAlign, SkillPoints, DomainGive.</summary>
public class ForkG11Tests
{
    const int Barbarian = 0, Cleric = 2;

    static void Table(World w, string name, string text)
    {
        var source = new MemorySource("g11 " + name);
        source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
    }

    static void Rage(Creature c) => c.Effects.Add(new Effect { SpellId = CreatureRules.BarbarianRageSpell, DurationType = 1, ExpiresAt = 1e9 });

    [DataFact]
    public void AGrappleRowWithRageCountsOnlyWhileRaging()
    {
        using var s = ForkManeuversTests.Grapples();
        Table(s.W, "fork_grapplemod", "   Feat Race Check Escape Resist HoldOnly Rage\n0  9500 **** 4 0 0 **** 1\n1  9500 **** 1 0 0 **** ****\n");
        s.Pc.Feats.Add(9500);
        int plain = s.Combat.GrappleBonus(s.Pc);
        Rage(s.Pc);
        Assert.Equal(plain + 4, s.Combat.GrappleBonus(s.Pc));
    }

    [DataFact]
    public void ARageRowWithEvasionGivesItOnlyWhileRagingAndAtTheLevelItSays()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, "fork_rage", "   Feat Str Con Will AC Fatigue Duration Trigger Evasion\n0 9501 0 0 0 0 0 0 **** 1\n1 9502 0 0 0 0 0 0 **** 2\n");
        Assert.Equal(0, ForkRage.EvasionWhileRaging(s.W, s.Pc));
        s.Pc.Feats.Add(9501);
        Assert.Equal(0, ForkRage.EvasionWhileRaging(s.W, s.Pc));        // not raging
        Rage(s.Pc);
        Assert.Equal(1, ForkRage.EvasionWhileRaging(s.W, s.Pc));
        s.Pc.Feats.Add(9502);
        Assert.Equal(2, ForkRage.EvasionWhileRaging(s.W, s.Pc));
        s.Classic();
        Assert.Equal(0, ForkRage.EvasionWhileRaging(s.W, s.Pc));
    }

    [DataFact]
    public void ARageDurationRowCountsEachTimeTheFeatWasTaken()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, "fork_rage", "   Feat Str Con Will AC Fatigue Duration Trigger\n0 9503 0 0 0 0 0 5 ****\n");
        Assert.Equal(0, ForkRage.ExtraRounds(s.W, s.Pc));
        s.Pc.Feats.Add(9503);
        Assert.Equal(5, ForkRage.ExtraRounds(s.W, s.Pc));
        s.Pc.Feats.Add(9503);
        s.Pc.Feats.Add(9503);
        Assert.Equal(15, ForkRage.ExtraRounds(s.W, s.Pc));
    }

    [DataFact]
    public void ASaveRowNamingAnEffectKindCountsAgainstSpellsThatWorkIt()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, "fork_spell_effect", "   Spell Effect\n0 100 PARALYSIS\n1 101 SLEEP;STASIS\n2 102 PARALYSIS\n");
        Table(s.W, "fork_feat_save", "   Feat SaveType Bonus Pnp Effect\n0 9503 **** 2 **** PARALYSIS;SLEEP\n");
        Assert.True(CreatureRules.SpellEffects(s.W, 101).SetEquals(["SLEEP", "STASIS"]));
        Assert.Equal(0, CreatureRules.FeatSaveBonusFor(s.W, s.Pc, 0, 100));          // no feat
        s.Pc.Feats.Add(9503);
        Assert.Equal(2, CreatureRules.FeatSaveBonusFor(s.W, s.Pc, 0, 100));
        Assert.Equal(2, CreatureRules.FeatSaveBonusFor(s.W, s.Pc, 0, 101));
        Assert.Equal(0, CreatureRules.FeatSaveBonusFor(s.W, s.Pc, 0, 103));          // a spell that works neither
        Assert.Equal(0, CreatureRules.FeatSaveBonus(s.W, s.Pc, NwRules.SaveTypeAll + 4)); // not for a save of a plain type
        s.Classic();
        Assert.Equal(0, CreatureRules.FeatSaveBonusFor(s.W, s.Pc, 0, 100));
    }

    [DataFact]
    public void AFearRowWithFearBelowTakesOnlyThoseOfFewerHitDiceAndAHitRowRunsOnlyOnAHit()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, "fork_onattack", "   Feat Race Script When Cooldown Fear FearFeet FearClass FearRounds FearBelow\n0 9504 **** **** 7 **** 1 30 **** 3 5\n1 9505 **** **** 8 **** 1 30 **** 3 5\n");
        s.Pc.Classes.Add(new CreatureClass { Class = 12, Level = 10 });
        s.Pc.Feats.Add(9504);
        var weak = s.Foe(3f, 0);
        weak.Classes.Add(new CreatureClass { Class = 12, Level = 4 });
        var middling = s.Foe(-3f, 0);
        middling.Classes.Add(new CreatureClass { Class = 12, Level = 6 });                // fewer than its own 10, but not fewer than 5
        s.Roll(1, 1, 1, 1, 1, 1, 1, 1);
        var fear = s.W.System<ForkOnAttackSystem>();
        Assert.Equal(1, fear.Trigger(s.Pc, weak, ForkOnAttackSystem.WhenAttack));
        Assert.Contains(weak.Effects, e => e.Type == CombatK.EffectFrightened);
        Assert.DoesNotContain(middling.Effects, e => e.Type == CombatK.EffectFrightened || e.Tag == ForkClassRules.ShakenTag);
        s.Pc.Feats.Add(9505);                                                              // the hit row: not on a swing, only on a hit
        Assert.Equal(0, fear.Trigger(s.Pc, middling, ForkOnAttackSystem.WhenAttack));
        Assert.Equal(1, fear.Trigger(s.Pc, middling, ForkOnAttackSystem.WhenHit, 7));
    }

    [DataFact]
    public void FrightfulPresenceShakesOrPanicsWeakerFoesInRangeOncePerDay()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, "fork_onattack", "   Feat Race Script When Cooldown Fear FearFeet FearClass FearRounds\n0 9504 **** **** 7 **** 1 30 **** 3\n");
        s.Pc.Classes.Add(new CreatureClass { Class = 12, Level = 10 });
        s.Pc.Feats.Add(9504);
        var weak = s.Foe(3f, 0);
        weak.Classes.Add(new CreatureClass { Class = 12, Level = 2 });
        var strong = s.Foe(-3f, 0);
        strong.Classes.Add(new CreatureClass { Class = 12, Level = 6 });
        var equal = s.Foe(0f, 3f);
        equal.Classes.Add(new CreatureClass { Class = 12, Level = s.Pc.TotalLevel });
        var far = s.Foe(40f, 0);
        s.Roll(1, 1, 1, 1, 1, 1, 1, 1);                                              // every Will save is a natural 1
        var fear = s.W.System<ForkOnAttackSystem>();
        Assert.Equal(1, fear.Trigger(s.Pc, weak, ForkOnAttackSystem.WhenAttack));
        Assert.Contains(weak.Effects, e => e.Type == CombatK.EffectFrightened);       // 2 Hit Dice: panicked
        Assert.Contains(strong.Effects, e => e.Tag == ForkClassRules.ShakenTag);      // 6 Hit Dice: shaken
        Assert.DoesNotContain(equal.Effects, e => e.Type == CombatK.EffectFrightened || e.Tag == ForkClassRules.ShakenTag);
        Assert.Empty(far.Effects.Where(e => e.Type == CombatK.EffectFrightened || e.Tag == ForkClassRules.ShakenTag));
        int effects = weak.Effects.Count;
        Assert.Equal(0, fear.Trigger(s.Pc, weak, ForkOnAttackSystem.WhenAttack));      // a round's cooldown
        Assert.Equal(effects, weak.Effects.Count);
    }

    [DataFact]
    public void ARelicFearEffectScaresWeakerFoesWhenTheWearerAttacks()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, ForkDeity.Table, "   Deity Align Pantheon Name\n0 Moradin LG Core Moradin\n");
        s.Pc.Classes.Clear();
        s.Pc.Classes.Add(new CreatureClass { Class = 2, Level = 9 });
        s.Pc.Deity = "Moradin"; s.Pc.GoodEvil = 100; s.Pc.LawfulChaotic = 100; s.Pc.Abilities[4] = 20;
        var item = s.W.Inventory.CreateOn("nw_wswls001", s.Pc, 1, "")!;
        item.Locals.Strings[ForkRelic.RelicLocal] = "Gloves";
        item.Locals.Strings[ForkRelic.DeityLocal] = "Moradin";
        item.Locals.Ints["OW_RELIC_SLOT1"] = 3;
        item.Locals.Strings[ForkRelicEffects.EffectLocal + 1] = "Fear:30:25:3";
        s.Pc.Equipment[EquipSlot.Arms] = item;
        var weak = s.Foe(3f, 0);
        weak.Classes.Add(new CreatureClass { Class = 12, Level = 2 });
        s.Roll(1, 1, 1, 1);
        var fear = s.W.System<ForkOnAttackSystem>();
        Assert.Equal(0, fear.Trigger(s.Pc, weak, ForkOnAttackSystem.WhenAttack));                // the connection isn't made
        Assert.True(ForkRelic.OpenConnection(s.W, s.Pc, item, 1, 0));
        Assert.Equal(1, fear.Trigger(s.Pc, weak, ForkOnAttackSystem.WhenAttack));
        Assert.Contains(weak.Effects, e => e.Type == CombatK.EffectFrightened);
    }

    [DataFact]
    public void FrightfulPresenceCountsAPrestigeClassesLevelsPastTenHalf()
    {
        using var s = new ForkManeuversTests.Scene(false);
        const int Shadowdancer = 27;
        Assert.True(ProgressionRules.IsPrestige(s.W, Shadowdancer));
        Table(s.W, "fork_onattack", "   Feat Race Script When Cooldown Fear FearFeet FearClass FearRounds\n0 9504 **** **** 7 **** 1 30 " + Shadowdancer + " 3\n");
        s.Pc.Classes.Add(new CreatureClass { Class = Shadowdancer, Level = 10 });
        var fear = s.W.System<ForkOnAttackSystem>();
        int at10 = fear.FrightDc(s.Pc, 0);
        s.Pc.Classes.First(k => k.Class == Shadowdancer).Level = 14;
        Assert.Equal(at10 + 1, fear.FrightDc(s.Pc, 0));                               // 14th level counts 12: one more than at 10
        s.Classic();
        Assert.Equal(at10 + 2, fear.FrightDc(s.Pc, 0));                               // classic rules: every level
    }

    [DataFact]
    public void ASkillRowCanNeedAConditionOrAnOpponentOfAKind()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, "fork_feat_skill", "   Feat Skill Amount Cond Versus\n0 9505 0 2 **** Appearance:77\n1 9505 1 2 Mounted ****\n2 9505 14 3 Rage ****\n");
        const int handle = 0, ride = 1, search = 14;                                   // stand-ins: Animal Empathy, Appraise, Search
        s.Pc.Feats.Add(9505);
        var horse = s.Spawn(1f, 0);
        var cow = s.Spawn(-1f, 0);
        horse.AppearanceType = 77;
        Assert.Equal(0, ForkFeatTables.SkillBonus(s.W, s.Pc, handle));                // an opponent is needed
        Assert.Equal(2, ForkFeatTables.SkillVersus(s.W, s.Pc, handle, horse));
        Assert.Equal(0, ForkFeatTables.SkillVersus(s.W, s.Pc, handle, cow));
        Assert.Equal(0, ForkFeatTables.SkillVersus(s.W, s.Pc, handle, null));
        Assert.Equal(0, ForkFeatTables.SkillBonus(s.W, s.Pc, ride));                  // not mounted
        Assert.Equal(0, ForkFeatTables.SkillBonus(s.W, s.Pc, search));                // not raging
        Rage(s.Pc);
        Assert.Equal(3, ForkFeatTables.SkillBonus(s.W, s.Pc, search));
        CreatureRules.CreatureSize(s.W, s.Pc);
        CreatureRules.CreatureSize(s.W, horse);
        horse.Size = s.Pc.Size + 1;
        Assert.Equal(ForkMountSystem.Mounted, s.W.System<ForkMountSystem>().Mount(s.Pc, horse));
        Assert.Equal(2, ForkFeatTables.SkillBonus(s.W, s.Pc, ride));
    }

    static Creature Variant(ForkManeuversTests.Scene s, int cls, string label, string variantTable, string slotTable = "   Class Slot Name Kind Feats Levels\n0 0 FAST **** SPEED **** 1\n")
    {
        Table(s.W, ForkVariants.SlotTable, slotTable);
        Table(s.W, ForkVariants.VariantTable, variantTable);
        s.Pc.Locals.Strings[ForkVariants.Local + cls] = label;
        return s.Pc;
    }

    const string VariantHead = "   Label Name Desc Class Kind Replaces Gives Races Excludes System Level SkillPoints DomainGive SpellAlign\n";

    [DataFact]
    public void AVariantThatReplacesTheSpeedSlotTakesAwayTheClassSpeedBonus()
    {
        using var s = new ForkManeuversTests.Scene(false);
        var pc = s.Pc;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Barbarian, Level = 4 });
        pc.Feats.Add(194);
        int fast = CreatureRules.LandSpeedFeet(s.W, pc);
        Variant(s, Barbarian, "Totem", VariantHead + $"0 Totem **** **** {Barbarian} ALT FAST **** **** **** **** 0 **** **** ****\n");
        Assert.True(ForkVariants.ReplacesKind(s.W, pc, Barbarian, "SPEED"));
        int slow = CreatureRules.LandSpeedFeet(s.W, pc);
        Assert.True(slow <= fast);
        pc.Feats.Remove(194);
        Assert.Equal(CreatureRules.LandSpeedFeet(s.W, pc), slow);                    // the same as one without the feat
        s.Classic();
        Assert.False(ForkVariants.ReplacesKind(s.W, pc, Barbarian, "SPEED"));
    }

    [DataFact]
    public void AVariantGivesItsOwnSkillPointsFromItsLevelOn()
    {
        using var s = new ForkManeuversTests.Scene(false);
        var pc = Variant(s, Cleric, "Monastic", VariantHead + $"0 Monastic **** **** {Cleric} ALT **** **** **** **** **** 2 6 **** ****\n");
        Assert.Equal(0, ForkVariantEffects.SkillPointBase(s.W, pc, Cleric, 1));      // not yet
        Assert.Equal(6, ForkVariantEffects.SkillPointBase(s.W, pc, Cleric, 2));
        Assert.Equal(0, ForkVariantEffects.SkillPointBase(s.W, pc, Barbarian, 2));   // another class
        s.Classic();
        Assert.Equal(0, ForkVariantEffects.SkillPointBase(s.W, pc, Cleric, 2));
    }

    [DataFact]
    public void AVariantGivesExtraDomainsWhoseSpellsTheClassMayCast()
    {
        using var s = new ForkManeuversTests.Scene(false);
        var domains = s.W.Resources.TwoDA("domains");
        int domain = -1, spell = -1;
        for (int d = 0; d < domains.RowCount && spell < 0; d++)
            if (ForkDomainSpells.Spell(s.W, d, 1) is >= 0 and var sp) (domain, spell) = (d, sp);
        Assert.True(spell >= 0);
        var pc = s.Pc;
        pc.Classes.Clear();
        var cc = new CreatureClass { Class = Cleric, Level = 3, Domain1 = -1, Domain2 = -1 };
        pc.Classes.Add(cc);
        Assert.False(ForkDomainSpells.Grants(s.W, pc, cc, 1, spell));
        Variant(s, Cleric, "Monastic", VariantHead + $"0 Monastic **** **** {Cleric} ALT **** **** **** **** **** 0 **** {domain} ****\n");
        Assert.Equal([domain], ForkVariantEffects.ExtraDomains(s.W, pc, Cleric));
        Assert.True(ForkDomainSpells.Grants(s.W, pc, cc, 1, spell));
        Assert.False(ForkDomainSpells.Grants(s.W, pc, cc, 2, spell));
        // the domain slot may prepare it, and the domain counts as held for prerequisites (request 393)
        Assert.Contains(spell, OpenWinter.Game.Requests.SpellbookRequests.Preparable(s.W, pc, 0, 1, domainSlot: true));
    }

    static int ClericSpell(World w, int level)
    {
        var t = w.Resources.TwoDA("spells");
        for (int r = 0; r < t.RowCount; r++) if (t.Get(r, "Cleric").Trim() == level.ToString() && t.GetInt(r, "Bard", -1) < 0) return r;
        return -1;
    }

    const string PickHead = "   Label Name Desc Class Kind Replaces Gives Races Excludes System DomainGive Pick\n";

    [DataFact]
    public void AVariantsDomainIsThePlayersPickAndOnlyAtNewSpellLevelsAgain()
    {
        // request 463: DomainGive "*" with Pick DOMAIN
        using var s = new ForkManeuversTests.Scene(false);
        var domains = s.W.Resources.TwoDA("domains");
        int domain = -1;
        for (int d = 0; d < domains.RowCount && domain < 0; d++) if (ForkDomainSpells.Spell(s.W, d, 1) >= 0) domain = d;
        var pc = s.Pc;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Cleric, Level = 5, Domain1 = -1, Domain2 = -1 });
        Variant(s, Cleric, "Access", PickHead + $"0 Access **** **** {Cleric} ALT **** **** **** **** **** * DOMAIN\n");
        Assert.Empty(ForkVariantEffects.ExtraDomains(s.W, pc, Cleric));                              // nothing picked yet
        Assert.Equal(ForkVariantPick.BadValue, ForkVariantPick.Choose(s.W, pc, Cleric, "Access", 9999));
        Assert.Equal(ForkVariantPick.NotTaken, ForkVariantPick.Choose(s.W, pc, Cleric, "Other", domain));
        Assert.Equal(ForkVariantPick.Done, ForkVariantPick.Choose(s.W, pc, Cleric, "Access", domain));
        Assert.Equal([domain], ForkVariantEffects.ExtraDomains(s.W, pc, Cleric));
        Assert.Equal(ForkVariantPick.NotYet, ForkVariantPick.Choose(s.W, pc, Cleric, "Access", domain));   // a domain stays
    }

    [DataFact]
    public void APickedSpellBecomesAnAbilityAndCostsAKnownSpellAndTwoSlots()
    {
        // request 453: Pick SPELL:3 (the dragonblood sorcerer)
        using var s = new ForkManeuversTests.Scene(false);
        var pc = s.Pc;
        pc.Classes.Clear();
        var cc = new CreatureClass { Class = Cleric, Level = 7 };
        int CureLight = ClericSpell(s.W, 1), Bless2 = ClericSpell(s.W, 2), Bless3 = ClericSpell(s.W, 3);
        cc.KnownSpells[1].Add(CureLight); cc.KnownSpells[2].Add(Bless2); cc.KnownSpells[3].Add(Bless3);
        pc.Classes.Add(cc);
        Variant(s, Cleric, "Blood", PickHead + $"0 Blood **** **** {Cleric} ALT **** **** **** **** **** **** SPELL:3\n");
        Assert.Equal(0, ForkVariants.Loss(s.W, pc, Cleric, 7, 2, known: true));
        Assert.Equal(ForkVariantPick.BadValue, ForkVariantPick.Choose(s.W, pc, Cleric, "Blood", Bless3));  // the highest level is not allowed
        Assert.Equal(ForkVariantPick.Done, ForkVariantPick.Choose(s.W, pc, Cleric, "Blood", Bless2));
        int level = CreatureRules.SpellLevelForClass(s.W, Cleric, Bless2);
        Assert.True(level >= 1);
        Assert.Equal(1, ForkVariants.Loss(s.W, pc, Cleric, 7, level, known: true));                     // one known spell fewer
        Assert.Equal(1, ForkVariants.Loss(s.W, pc, Cleric, 7, level, known: false));                    // one slot fewer
        Assert.Equal(1, ForkVariants.Loss(s.W, pc, Cleric, 7, level + 1, known: false));                // and one of the next level up
        Assert.Equal(3, pc.SpellAbilities.Count(a => a.TableRow == ForkVariantPick.Marker - Cleric && a.Spell == Bless2));
        Assert.Equal(ForkVariantPick.NotYet, ForkVariantPick.Choose(s.W, pc, Cleric, "Blood", CureLight));
        cc.KnownSpells[4].Add(Bless3);                                                                    // a new spell level opens
        Assert.Equal(ForkVariantPick.Done, ForkVariantPick.Choose(s.W, pc, Cleric, "Blood", Bless3));
        Assert.Equal(0, pc.SpellAbilities.Count(a => a.TableRow == ForkVariantPick.Marker - Cleric && a.Spell == Bless2));
    }

    [DataFact]
    public void ASpellAlignVariantRefusesSpellsOpposedToTheCastersAlignment()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, "prc_spells", "   Label Descriptor\n0 None 0\n1 Law 4000\n2 Chaos 4\n3 Good 1000\n4 Evil 100\n");
        var pc = s.Pc;
        pc.LawfulChaotic = 90;
        pc.GoodEvil = 50;
        Variant(s, Cleric, "Strict", VariantHead
            + $"0 Strict **** **** {Cleric} ALT **** **** **** **** **** 0 **** **** 2\n1 Plain **** **** {Cleric} ALT **** **** **** **** **** 0 **** **** 1\n");
        // strict (2): refuses what it does not share
        Assert.False(ForkVariantEffects.SpellAlignRefuses(s.W, pc, Cleric, 0));
        Assert.False(ForkVariantEffects.SpellAlignRefuses(s.W, pc, Cleric, 1));      // lawful for a lawful caster
        Assert.True(ForkVariantEffects.SpellAlignRefuses(s.W, pc, Cleric, 2));       // chaotic
        Assert.True(ForkVariantEffects.SpellAlignRefuses(s.W, pc, Cleric, 3));       // good, and the caster is neutral on that axis
        pc.Locals.Strings[ForkVariants.Local + Cleric] = "Plain";
        Assert.True(ForkVariantEffects.SpellAlignRefuses(s.W, pc, Cleric, 2));       // opposed
        Assert.False(ForkVariantEffects.SpellAlignRefuses(s.W, pc, Cleric, 3));      // not opposed to a neutral
        pc.GoodEvil = 90;
        Assert.True(ForkVariantEffects.SpellAlignRefuses(s.W, pc, Cleric, 4));       // evil against a good caster
        Assert.False(ForkVariantEffects.SpellAlignRefuses(s.W, pc, Barbarian, 4));   // the variant is for another class
    }
}
