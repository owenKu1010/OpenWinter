using System.Numerics;
using System.Reflection;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The Kensai: imbuing a signature weapon, who it works for, and the class's other abilities.</summary>
public class KensaiTests
{
    const int Longsword = 1, Longbow = 8, Arrow = 20, DoubleAxe = 33, Club = 28, Fighter = 4;
    const int Keen = 1, Flaming = 2, Holy = 3, FlamingBurst = 4, Speed = 5, Vorpal = 6, Wounding = 7, Disruption = 8;   // choices (row + 1)
    const int FocusUnarmed = 100;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, CreatureCombatRules Rules) Setup(int level, bool shared = false)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kensai");
        var w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("fork kensai");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(text.Replace("\r", "").Replace("\n", "\r\n")));
        Table("fork_classfeat", $"2DA V2.0\n\n   Feat Class\n0 {KensaiRules.FeatSignature} {Fighter}\n1 {KensaiRules.FeatProjection} {Fighter}\n");
        Table("fork_exotic", $"2DA V2.0\n\n   BaseItem Light Double Reach Trip\n0 {DoubleAxe} 0 1 0 0\n");
        Table("fork_kensai", "2DA V2.0\n\n   Label Cost Kind Align Group Type SubType CostValue Param Flag\n"
            + "0 Keen 1 2 0 0 43 **** **** **** 0\n"
            + "1 Flaming 1 0 0 1 16 10 7 **** 0\n"
            + "2 Holy 2 0 1 2 17 5 10 8 0\n"
            + "3 FlamingBurst 2 0 0 1 16 10 7 **** 5\n"
            + "4 Speed 3 0 0 0 **** **** **** **** 1\n"
            + "5 Vorpal 5 3 0 0 **** **** **** **** 2\n"
            + "6 Wounding 2 1 0 0 **** **** **** **** 3\n"
            + "7 Disruption 2 4 0 0 **** **** **** **** 4\n");
        if (shared)                                                     // the same abilities in the shared table, rows moved, bits kept
            Table(WeaponAbilities.Table, "2DA V2.0\n\n   Label Cost Kind Align Group Type SubType CostValue Param Flag OnHit Kensai Soulbow\n"
                + "0 Seeking 1 5 0 0 **** **** **** **** 6 **** **** 0\n"
                + "1 Disruption 2 4 0 0 **** **** **** **** 4 **** 7 ****\n"
                + "2 Wounding 2 1 0 0 **** **** **** **** 3 **** 6 ****\n"
                + "3 Vorpal 5 3 0 0 **** **** **** **** 2 **** 5 ****\n"
                + "4 Speed 3 0 0 0 **** **** **** **** 1 ks_speedhit 4 ****\n"
                + "5 FlamingBurst 2 0 0 1 16 10 7 **** 5 **** 3 2\n"
                + "6 Holy 2 0 1 2 17 5 10 8 0 **** 2 ****\n"
                + "7 Flaming 1 0 0 1 16 10 7 **** 0 **** 1 1\n"
                + "8 Keen 1 2 0 0 43 **** **** **** 0 **** 0 ****\n");
        w.Resources.AddFirst(source);
        pc.Feats.Add(KensaiRules.FeatSignature);
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Fighter, Level = level });
        pc.Equipment.Clear();
        pc.LawfulChaotic = 100;
        pc.GoodEvil = 50;
        pc.Experience = CreatureRules.XPForLevel(w, level) + 100000;
        var rules = (CreatureCombatRules)typeof(CombatSystem).GetProperty("Creature", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w.System<CombatSystem>())!;
        return (f, pc, w, rules);
    }

    /// <summary>A weapon in the main hand, its Weapon Focus known.</summary>
    static Item Wield(World w, Creature c, CreatureCombatRules rules, int baseItem, bool focus = true)
    {
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", baseItem).SetInt("StackSize", 1));
        w.Register(item);
        c.Equipment[EquipSlot.RightHand] = item;
        item.Possessor = c.Id;
        if (focus) c.Feats.Add(rules.Stats(baseItem).Focus);
        return item;
    }

    static Creature Foe(World w, Creature pc, Vector3 offset)
    {
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + offset, 0);
        return foe;
    }

    static AttackContext Attack(CreatureCombatRules rules, Creature c, GameObject target, Item? weapon, bool offHand = false) =>
        rules.Context(c, target, weapon, offHand, new ScriptedDice());

    [DataFact]
    public void EachStepCostsTheDifferenceBetweenTheTablesRowsAndTheLevelLimitsTheTotal()
    {
        var (f, pc, w, rules) = Setup(3); using var _ = f;
        Wield(w, pc, rules, Longsword);
        int before = pc.Experience;
        Assert.Equal(40, KensaiRules.Imbue(w, pc, 0));
        Assert.Equal(before - 40, pc.Experience);
        Assert.Equal(160 - 40, KensaiRules.Imbue(w, pc, 0));
        Assert.Equal(360 - 160, KensaiRules.Imbue(w, pc, Keen));
        Assert.Equal(before - 360, pc.Experience);                      // in all, the table's price for +3
        Assert.Equal(KensaiRules.LevelLimit, KensaiRules.Imbue(w, pc, 0));
        Assert.Equal(KensaiRules.HasIt, KensaiRules.Quote(w, pc, Keen));
    }

    [DataFact]
    public void AWeaponsOwnEnhancementLowersThePriceAndCountsTowardTheLimit()
    {
        var (f, pc, w, rules) = Setup(3); using var _ = f;
        var sword = Wield(w, pc, rules, Longsword);
        sword.Properties.Add(new ItemProperty { Type = CombatK.IpEnhancement, CostTable = 2, CostTableValue = 1, DurationType = 2 });
        int paid = KensaiRules.Imbue(w, pc, 0) + KensaiRules.Imbue(w, pc, 0);
        Assert.Equal(360 - 40, paid);                                   // the book's example: a +1 longsword made +3
        Assert.Equal(3, rules.Enhancement(Attack(rules, pc, Foe(w, pc, new(2, 0, 0)), sword)));
        Assert.Equal(KensaiRules.LevelLimit, KensaiRules.Quote(w, pc, Flaming));
    }

    [DataFact]
    public void TheEnhancementBonusStopsAtFiveAndAbilitiesNeedAtLeastOne()
    {
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        Wield(w, pc, rules, Longsword);
        Assert.Equal(KensaiRules.NeedsEnhancement, KensaiRules.Quote(w, pc, Keen));
        for (int i = 0; i < 5; i++) Assert.True(KensaiRules.Imbue(w, pc, 0) > 0);
        Assert.Equal(KensaiRules.EnhancementLimit, KensaiRules.Quote(w, pc, 0));
        Assert.Equal(1440 - 1000, KensaiRules.Imbue(w, pc, Keen));      // the book's example: +5 keen at 6th level costs 1440 in all
    }

    [DataFact]
    public void NobodyPaysALevelAndTheWeaponMustBeAFocusedOne()
    {
        var (f, pc, w, rules) = Setup(3); using var _ = f;
        var sword = Wield(w, pc, rules, Longsword, focus: false);
        Assert.Equal(KensaiRules.NoFocus, KensaiRules.Quote(w, pc, 0));
        pc.Feats.Add(rules.Stats(Longsword).Focus);
        pc.Experience = CreatureRules.XPForLevel(w, pc.TotalLevel) + 39;
        Assert.Equal(KensaiRules.NoExperience, KensaiRules.Imbue(w, pc, 0));
        Assert.DoesNotContain(sword.Properties, KensaiRules.IsPower);
        pc.Experience++;
        Assert.Equal(40, KensaiRules.Imbue(w, pc, 0));
        Assert.Equal(3, pc.TotalLevel);
        Assert.Equal(KensaiRules.WrongWeapon, KensaiRules.Quote(w, pc, Disruption));        // a longsword doesn't bludgeon
    }

    [DataFact]
    public void ThePowersWorkForTheOwnerAloneAndOnlyWhileLawful()
    {
        var (f, pc, w, rules) = Setup(5); using var _ = f;
        var sword = Wield(w, pc, rules, Longsword);
        int worth = w.Inventory.Rules.GoldValue(sword);
        for (int i = 0; i < 3; i++) KensaiRules.Imbue(w, pc, 0);
        KensaiRules.Imbue(w, pc, Keen);
        var foe = Foe(w, pc, new(2, 0, 0));
        Assert.Equal(3, rules.Enhancement(Attack(rules, pc, foe, sword)));
        Assert.Equal(17, rules.Critical(Attack(rules, pc, foe, sword)).Threat);
        Assert.Equal(0, rules.Enhancement(Attack(rules, foe, pc, sword)));
        Assert.Equal(worth, w.Inventory.Rules.GoldValue(sword));       // nothing a merchant would pay for
        pc.LawfulChaotic = 50;
        Assert.Equal(0, rules.Enhancement(Attack(rules, pc, foe, sword)));
        Assert.Equal(KensaiRules.NotKensai, KensaiRules.Quote(w, pc, 0));
        pc.LawfulChaotic = 80;
        Assert.Equal(3, rules.Enhancement(Attack(rules, pc, foe, sword)));
    }

    [DataFact]
    public void ANewSignatureWeaponEndsTheOldOne()
    {
        var (f, pc, w, rules) = Setup(5); using var _ = f;
        var sword = Wield(w, pc, rules, Longsword);
        KensaiRules.Imbue(w, pc, 0);
        KensaiRules.Imbue(w, pc, 0);
        var club = Wield(w, pc, rules, Club);
        Assert.Equal(40, KensaiRules.Imbue(w, pc, 0));                  // from the beginning
        Assert.DoesNotContain(sword.Properties, KensaiRules.IsPower);
        var foe = Foe(w, pc, new(2, 0, 0));
        Assert.Equal(1, rules.Enhancement(Attack(rules, pc, foe, club)));
        Assert.Equal(0, rules.Enhancement(Attack(rules, pc, foe, sword)));
    }

    [DataFact]
    public void AGreaterAbilityOfAGroupReplacesTheLesser()
    {
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        var sword = Wield(w, pc, rules, Longsword);
        KensaiRules.Imbue(w, pc, 0);
        Assert.Equal(160 - 40, KensaiRules.Imbue(w, pc, Flaming));
        Assert.Equal(360 - 160, KensaiRules.Imbue(w, pc, FlamingBurst));
        Assert.Single(sword.Properties, p => p.Type == CombatK.IpDamageBonus);
        Assert.Equal(9, Assert.Single(sword.Properties, p => p.Type == CombatK.IpMassiveCriticals).CostTableValue);
        Assert.Equal(KensaiRules.HasIt, KensaiRules.Quote(w, pc, Flaming));
        pc.GoodEvil = 0;
        Assert.Equal(KensaiRules.WrongAlignment, KensaiRules.Quote(w, pc, Holy));
    }

    [DataFact]
    public void HolyHurtsEvilFoesOnly()
    {
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        var sword = Wield(w, pc, rules, Longsword);
        KensaiRules.Imbue(w, pc, 0);
        Assert.Equal(360 - 40, KensaiRules.Imbue(w, pc, Holy));
        var foe = Foe(w, pc, new(2, 0, 0));
        foe.GoodEvil = 0;
        Assert.Contains(8 << 3, rules.ItemDamageBonuses(sword, Attack(rules, pc, foe, sword), 4).Keys);   // divine
        foe.GoodEvil = 100;
        Assert.Empty(rules.ItemDamageBonuses(sword, Attack(rules, pc, foe, sword), 4));
    }

    [DataFact]
    public void FistsCostTwoTenthsMoreAndWorkUnarmed()
    {
        var (f, pc, w, rules) = Setup(4); using var _ = f;
        pc.Feats.Add(FocusUnarmed);
        Assert.Equal(48, KensaiRules.Imbue(w, pc, 0));
        Assert.Equal((160 - 40) * 12 / 10, KensaiRules.Imbue(w, pc, 0));
        Assert.Equal((360 - 160) * 12 / 10, KensaiRules.Imbue(w, pc, Flaming));
        var foe = Foe(w, pc, new(2, 0, 0));
        Assert.Equal(2, rules.Enhancement(Attack(rules, pc, foe, null)));
        Assert.Contains(256, rules.ItemDamageBonuses(null, Attack(rules, pc, foe, null), 1).Keys);
        var sword = Wield(w, pc, rules, Longsword);
        Assert.Equal(0, rules.Enhancement(Attack(rules, pc, foe, sword)));
        KensaiRules.Imbue(w, pc, 0);
        Assert.Equal(0, rules.Enhancement(Attack(rules, pc, foe, null)));                  // the sword took their place
    }

    [DataFact]
    public void ALaunchersPowersReachTheDamage()
    {
        var (f, pc, w, rules) = Setup(5); using var _ = f;
        var bow = Wield(w, pc, rules, Longbow);
        var arrows = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", Arrow).SetInt("StackSize", 20));
        w.Register(arrows);
        pc.Equipment[EquipSlot.Arrows] = arrows;
        for (int i = 0; i < 3; i++) KensaiRules.Imbue(w, pc, 0);
        KensaiRules.Imbue(w, pc, Flaming);
        var foe = Foe(w, pc, new(8, 0, 0));
        var shot = Attack(rules, pc, foe, bow);
        Assert.Equal(3, KensaiRules.LauncherDamage(shot, rules.Enhancement(shot)));
        Assert.Contains(256, rules.Damage(shot, critical: false).ByType.Keys);
        pc.LawfulChaotic = 50;
        Assert.DoesNotContain(256, rules.Damage(Attack(rules, pc, foe, bow), critical: false).ByType.Keys);
    }

    [DataFact]
    public void TheEndsOfADoubleWeaponArePaidForApart()
    {
        var (f, pc, w, rules) = Setup(5); using var _ = f;
        var axe = Wield(w, pc, rules, DoubleAxe);
        KensaiRules.Imbue(w, pc, 0);
        KensaiRules.Imbue(w, pc, 0);
        var foe = Foe(w, pc, new(2, 0, 0));
        Assert.Equal(2, rules.Enhancement(Attack(rules, pc, foe, axe)));
        Assert.Equal(0, rules.Enhancement(Attack(rules, pc, foe, axe, offHand: true)));
        ForkClassRules.SwapEnds(w, axe);
        Assert.Equal(0, rules.Enhancement(Attack(rules, pc, foe, axe)));
        Assert.Equal(40, KensaiRules.Imbue(w, pc, 0));
        Assert.Equal(1, rules.Enhancement(Attack(rules, pc, foe, axe)));
        Assert.Equal(2, rules.Enhancement(Attack(rules, pc, foe, axe, offHand: true)));
    }

    [DataFact]
    public void SpeedGivesOneMoreAttackButNotToTheHasted()
    {
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        Wield(w, pc, rules, Longsword);
        KensaiRules.Imbue(w, pc, 0);
        int plain = rules.PlanRound(pc).Count;
        Assert.Equal(640 - 40, KensaiRules.Imbue(w, pc, Speed));
        Assert.Equal(plain + 1, rules.PlanRound(pc).Count);
        pc.Effects.Add(new Effect { Type = CombatK.EffectHaste });
        Assert.Equal(plain + 1, rules.PlanRound(pc).Count);
    }

    [DataFact]
    public void VorpalNeedsANaturalTwentyThatIsConfirmed()
    {
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        var sword = Wield(w, pc, rules, Longsword);
        KensaiRules.Imbue(w, pc, 0);
        Assert.Equal(1440 - 40, KensaiRules.Imbue(w, pc, Vorpal));
        var foe = Foe(w, pc, new(2, 0, 0));
        AttackOutcome Outcome(int roll, bool critical, bool immune) =>
            new() { Context = Attack(rules, pc, foe, sword), Roll = roll, Critical = critical, CriticalImmune = immune };
        Assert.True(KensaiRules.Vorpal(Outcome(20, true, false)));
        Assert.False(KensaiRules.Vorpal(Outcome(19, true, false)));
        Assert.False(KensaiRules.Vorpal(Outcome(20, false, false)));
        Assert.False(KensaiRules.Vorpal(Outcome(20, true, true)));
    }

    [DataFact]
    public void WoundingAndDisruptionGoWithTheirWeapons()
    {
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        var club = Wield(w, pc, rules, Club);
        KensaiRules.Imbue(w, pc, 0);
        KensaiRules.Imbue(w, pc, Wounding);
        KensaiRules.Imbue(w, pc, Disruption);
        var foe = Foe(w, pc, new(2, 0, 0));
        Assert.True(KensaiRules.Wounds(Attack(rules, pc, foe, club)));
        Assert.False(KensaiRules.Disrupts(Attack(rules, pc, foe, club)));
        foe.Race = NwRules.RacialTypeUndead;
        Assert.True(KensaiRules.Disrupts(Attack(rules, pc, foe, club)));
    }

    [DataFact]
    public void KiProjectionIsHalfTheLevelAndAllOfItFromEighth()
    {
        foreach (var (level, bonus) in new[] { (4, 2), (5, 2), (7, 3), (8, 8), (10, 10) })
        {
            var (f, pc, w, _) = Setup(level); using var __ = f;
            int before = CreatureRules.SkillRank(w, pc, SkillIds.Bluff);
            pc.Feats.Add(KensaiRules.FeatProjection);
            Assert.Equal(before + bonus, CreatureRules.SkillRank(w, pc, SkillIds.Bluff));
            Assert.Equal(0, KensaiRules.SkillBonus(w, pc, SkillIds.Lore));
            pc.LawfulChaotic = 50;
            Assert.Equal(before, CreatureRules.SkillRank(w, pc, SkillIds.Bluff));
        }
    }

    [DataFact]
    public void AWarlordInspiresTheAlliesAroundButNotItself()
    {
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        var ally = Foe(w, pc, new(3, 0, 0));
        ally.Feats.Add(KensaiRules.FeatWarlord);
        ally.LawfulChaotic = 100;
        ally.Faction = pc.Faction;
        ally.InCombat = true;
        Assert.True(w.Factions.IsFriendOf(ally, pc));
        int will = CreatureRules.SavingThrow(w, pc, NwRules.SaveWill);
        Assert.Equal(2, KensaiRules.WarlordBonus(w, pc));
        Assert.Equal(0, KensaiRules.WarlordBonus(w, ally));
        pc.LawfulChaotic = 50;
        Assert.Equal(1, KensaiRules.WarlordBonus(w, pc));
        Assert.Equal(will - 1, CreatureRules.SavingThrow(w, pc, NwRules.SaveWill));
        ally.InCombat = false;
        Assert.Equal(0, KensaiRules.WarlordBonus(w, pc));               // no fighting, no inspiration
        ally.InCombat = true;
        ally.Position = pc.Position + new Vector3(10, 0, 0);
        Assert.Equal(0, KensaiRules.WarlordBonus(w, pc));               // past 30 feet
    }

    [DataFact]
    public void InstillMovesTheBaseAttackBonusAndBaseSaves()
    {
        var (f, pc, w, _) = Setup(10); using var __ = f;
        int bab = CreatureRules.BaseAttackBonus(w, pc), fort = CreatureRules.BaseSave(w, pc, NwRules.SaveFort), attacks = CreatureRules.AttacksPerRound(w, pc);
        Assert.Equal(2, attacks);
        pc.Effects.Add(new Effect { Type = 1, Tag = KensaiRules.InstillTag + "-5:-2:0:-1" });
        Assert.Equal(bab - 5, CreatureRules.BaseAttackBonus(w, pc));
        Assert.Equal(fort - 2, CreatureRules.BaseSave(w, pc, NwRules.SaveFort));
        Assert.Equal(1, CreatureRules.AttacksPerRound(w, pc));
        pc.Effects.Add(new Effect { Type = 1, Tag = KensaiRules.InstillTag + "11:0:0:0" });
        Assert.Equal(4, CreatureRules.AttacksPerRound(w, pc));                   // 10 - 5 + 11 = 16
    }

    [DataFact]
    public void WithstandIsForAreaSpellsAndTheBetterChance()
    {
        const int Fireball = 58, MagicMissile = 107;
        var (f, pc, w, _) = Setup(10); using var __ = f;
        pc.Feats.Add(KensaiRules.FeatWithstand);
        int? Try(int spell, int dc, int save = NwRules.SaveReflex) => KensaiRules.Withstand(w, pc, save, dc, NwRules.SaveTypeFire, null, spell, 0);
        int reflex = CreatureRules.SavingThrow(w, pc, NwRules.SaveReflex, NwRules.SaveTypeFire);
        pc.Effects.Add(new Effect { Type = NwRules.EffectSkillIncrease, Ints = { [0] = SkillIds.Concentration, [1] = 40 } });
        Assert.Equal(CreatureRules.SaveSucceeded, Try(Fireball, 21 + reflex));
        Assert.Null(Try(MagicMissile, 21 + reflex));
        Assert.Null(Try(Fireball, 21 + reflex, NwRules.SaveWill));
        pc.LawfulChaotic = 50;
        Assert.Null(Try(Fireball, 21 + reflex));
        pc.LawfulChaotic = 100;
        pc.Effects.Clear();
        pc.Effects.Add(new Effect { Type = NwRules.EffectSkillDecrease, Ints = { [0] = SkillIds.Concentration, [1] = 40 } });
        Assert.Null(Try(Fireball, 21 + reflex));                        // the save is the better chance
    }

    [DataFact]
    public void TheWeaponKeepsItsPowersThroughASave()
    {
        var (f, pc, w, rules) = Setup(5); using var _ = f;
        var sword = Wield(w, pc, rules, Longsword);
        KensaiRules.Imbue(w, pc, 0);
        KensaiRules.Imbue(w, pc, 0);
        var gff = ObjectSerializer.CreatureGff(w, pc, 0xFFFFFFFF, asCharacter: true);
        gff.SetList("VarTable", []);                                    // as a module transfer does
        w.Destroy(pc);
        var back = w.Creatures.FromTemplate(gff);
        w.Register(back);
        var again = back.Equipment[EquipSlot.RightHand];
        Assert.Contains(again.Properties, KensaiRules.IsPower);
        Assert.True(KensaiRules.IsSignature(w, back, again));
    }

    [DataFact]
    public void TheSharedTableReadsTheOldBitsTheSameWay()
    {
        var (f, pc, w, rules) = Setup(10, shared: true); using var _ = f;
        var sword = Wield(w, pc, rules, Longsword);
        KensaiRules.Imbue(w, pc, 0);
        Assert.Equal(160 - 40, KensaiRules.Imbue(w, pc, Flaming));
        Assert.Equal(360 - 160, KensaiRules.Imbue(w, pc, FlamingBurst));      // the group still replaces the lesser
        Assert.Single(sword.Properties, p => p.Type == CombatK.IpDamageBonus);
        Assert.Equal(9, Assert.Single(sword.Properties, p => p.Type == CombatK.IpMassiveCriticals).CostTableValue);
        int plain = rules.PlanRound(pc).Count;
        KensaiRules.Imbue(w, pc, 0);
        KensaiRules.Imbue(w, pc, Speed);
        Assert.Equal(plain + 1, rules.PlanRound(pc).Count);
        var set = WeaponAbilities.Of(w, KensaiRules.Column, KensaiRules.Table);
        int mask = (1 << (FlamingBurst - 1)) | (1 << (Speed - 1));          // as the old table numbered them
        Assert.Equal(mask, sword.Locals.Ints[KensaiRules.MaskLocal]);
        Assert.True(set.HasFlag(mask, WeaponAbilities.FlagSpeed));
        Assert.Equal(new[] { "ks_speedhit" }, set.HitScripts(mask));
        Assert.Equal(WeaponAbilities.NoSuchAbility, set.Plan(1 << 9, 10));    // a Soulbow row is not the Kensai's
        Assert.Equal(new[] { 7, 5 }, new[] { set.Row(Flaming - 1), set.Row(FlamingBurst - 1) });
        var bow = WeaponAbilities.Of(w, "Soulbow");
        Assert.Equal(new[] { 0, 7, 5 }, new[] { bow.Row(0), bow.Row(1), bow.Row(2) });
    }
}
