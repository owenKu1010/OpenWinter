using System.Numerics;
using System.Reflection;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Inventory;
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
    const int Thundering = 9, Vicious = 10, Merciful = 11, Distance = 12, Seeking = 13, Bane = 14, Anarchic = 15;
    const int Defending = 16, Brilliant = 17, MightyCleaving = 18, KiFocus = 19, SpellStoring = 20;
    const int GhostTouch = 21, Throwing = 22, Returning = 23;
    const int Claw = 69, Fire = 256, Sonic = 2048;
    const int FocusUnarmed = 100;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, CreatureCombatRules Rules) Setup(int level, bool shared = false, string sharedName = WeaponAbilities.Table)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kensai");
        var w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("fork kensai");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(text.Replace("\r", "").Replace("\n", "\r\n")));
        Table("fork_classfeat", $"2DA V2.0\n\n   Feat Class\n0 {KensaiRules.FeatSignature} {Fighter}\n1 {KensaiRules.FeatProjection} {Fighter}\n");
        Table("fork_exotic", $"2DA V2.0\n\n   BaseItem Light Double Reach Trip\n0 {DoubleAxe} 0 1 0 0\n");
        Table("fork_kensai", "2DA V2.0\n\n   Label Cost Kind Align Group Type SubType CostValue Param Flag Element Die\n"
            + "0 Keen 1 2 0 0 43 **** **** **** 0 **** ****\n"
            + "1 Flaming 1 0 0 1 16 10 7 **** 0 **** ****\n"
            + "2 Holy 2 0 1 4 17 5 10 4 0 **** ****\n"
            + "3 FlamingBurst 2 0 0 1 16 10 7 **** 5 256 10\n"
            + "4 Speed 3 0 0 0 **** **** **** **** 1 **** ****\n"
            + "5 Vorpal 5 3 0 0 **** **** **** **** 2 **** ****\n"
            + "6 Wounding 2 1 0 0 **** **** **** **** 3 **** ****\n"
            + "7 Disruption 2 4 0 0 **** **** **** **** 4 **** ****\n"
            + "8 Thundering 1 0 0 0 **** **** **** **** 6 2048 8\n"
            + "9 Vicious 1 1 0 0 **** **** **** **** 7 **** ****\n"
            + "10 Merciful 1 0 0 0 **** **** **** **** 8 **** ****\n"
            + "11 Distance 1 5 0 0 **** **** **** **** 9 **** ****\n"
            + "12 Seeking 1 5 0 0 **** **** **** **** 10 **** ****\n"
            + "13 Bane 1 0 0 0 **** **** **** **** 11 **** ****\n"
            + "14 Anarchic 2 0 4 5 17 2 10 4 0 **** ****\n"
            + "15 Defending 1 1 0 0 **** **** **** **** 12 **** ****\n"
            + "16 Brilliant 4 0 0 0 **** **** **** **** 13 **** ****\n"
            + "17 MightyCleaving 1 1 0 0 **** **** **** **** 14 **** ****\n"
            + "18 KiFocus 1 1 0 0 **** **** **** **** 15 **** ****\n"
            + "19 SpellStoring 1 1 0 0 **** **** **** **** 16 **** ****\n"
            + "20 GhostTouch 1 0 0 0 **** **** **** **** 17 **** ****\n"
            + "21 Throwing 1 1 0 0 **** **** **** **** 18 **** ****\n"
            + "22 Returning 1 1 0 0 **** **** **** **** 19 **** ****\n");
        if (shared)                                                     // the same abilities in the shared table, rows moved, bits kept
            Table(sharedName, "2DA V2.0\n\n   Label Cost Kind Align Group Type SubType CostValue Param Flag OnHit Kensai Soulbow Element Die\n"
                + "0 Seeking 1 5 0 0 **** **** **** **** 6 **** **** 0 **** ****\n"
                + "1 Disruption 2 4 0 0 **** **** **** **** 4 **** 7 **** **** ****\n"
                + "2 Wounding 2 1 0 0 **** **** **** **** 3 **** 6 **** **** ****\n"
                + "3 Vorpal 5 3 0 0 **** **** **** **** 2 **** 5 **** **** ****\n"
                + "4 Speed 3 0 0 0 **** **** **** **** 1 ks_speedhit 4 **** **** ****\n"
                + "5 FlamingBurst 2 0 0 1 16 10 7 **** 5 **** 3 2 256 10\n"
                + "6 Holy 2 0 1 2 17 5 10 8 0 **** 2 **** **** ****\n"
                + "7 Flaming 1 0 0 1 16 10 7 **** 0 **** 1 1 **** ****\n"
                + "8 Keen 1 2 0 0 43 **** **** **** 0 **** 0 **** **** ****\n");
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

    /// <summary>A weapon in the main hand, its Weapon Focus known, masterwork unless asked not to be (the book wants that at least).</summary>
    static Item Wield(World w, Creature c, CreatureCombatRules rules, int baseItem, bool focus = true, bool masterwork = true)
    {
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", baseItem).SetInt("StackSize", 1));
        w.Register(item);
        if (masterwork) item.Properties.Add(new ItemProperty { Type = 86, CostTableValue = Row(w, "iprp_qualcost", "masterwork"), DurationType = ItemRules.DurationPermanent });
        c.Equipment[EquipSlot.RightHand] = item;
        item.Possessor = c.Id;
        if (focus) c.Feats.Add(rules.Stats(baseItem).Focus);
        return item;
    }

    static int Row(World w, string table, string word)
    {
        var t = w.Resources.TwoDA(table);
        for (int i = 0; i < t.RowCount; i++) if (t.Get(i, "Label").Contains(word, StringComparison.OrdinalIgnoreCase)) return i;
        throw new InvalidOperationException(table + " has no " + word);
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
        Assert.DoesNotContain(sword.Properties, p => p.Type == CombatK.IpMassiveCriticals);
        Assert.Equal(KensaiRules.HasIt, KensaiRules.Quote(w, pc, Flaming));
        pc.GoodEvil = 0;
        Assert.True(KensaiRules.Quote(w, pc, Holy) > 0);                // an evil Kensai may; it costs a negative level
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
        Assert.Equal([4], rules.ItemDamageBonuses(sword, Attack(rules, pc, foe, sword), 4).Keys);      // like the weapon's own damage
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

    /// <summary>Request 278: a creature that saw through a projecting Kensai's bluff has +10 against its social checks.</summary>
    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhoSawThroughTheKensaiIsHarderToSwayUnderTabletopRulesOnly(bool classic)
    {
        var (f, pc, w, _) = Setup(8); using var __ = f;
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var doubter = Foe(w, pc, new(2, 0, 0));
        var other = Foe(w, pc, new(-2, 0, 0));
        int lost = classic ? 0 : -KensaiRules.Doubted;
        ForkLies.SawThrough(pc, doubter);
        Assert.Equal(0, KensaiRules.DoubtPenalty(w, pc, doubter, SkillIds.Bluff));       // no Ki Projection yet
        pc.Feats.Add(KensaiRules.FeatProjection);
        Assert.Equal(lost, KensaiRules.DoubtPenalty(w, pc, doubter, SkillIds.Bluff));
        Assert.Equal(0, KensaiRules.DoubtPenalty(w, pc, other, SkillIds.Bluff));
        Assert.Equal(0, KensaiRules.DoubtPenalty(w, pc, null, SkillIds.Bluff));
        Assert.Equal(0, KensaiRules.DoubtPenalty(w, pc, doubter, SkillIds.Lore));
        Assert.Equal(ForkFavoredQueries.SkillRank(w, pc, SkillIds.Bluff, other) + lost, ForkFavoredQueries.SkillRank(w, pc, SkillIds.Bluff, doubter));
        ForkLies.Trust(pc, doubter);
        Assert.Equal(0, KensaiRules.DoubtPenalty(w, pc, doubter, SkillIds.Bluff));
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
        Assert.DoesNotContain(sword.Properties, p => p.Type == CombatK.IpMassiveCriticals);   // the burst dice are the engine's (Element/Die)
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

    [DataFact]
    public void TheSharedTableIsStillFoundUnderItsLongNameOrThatNameCutTo16()
    {
        Assert.True(WeaponAbilities.Table.Length <= 16);                    // a V1.0 HAK keeps 16 characters
        foreach (var name in new[] { WeaponAbilities.LongTable, "fork_weaponabili" })
        {
            var (f, _, w, _) = Setup(10, shared: true, sharedName: name); using var __ = f;
            var set = WeaponAbilities.Of(w, KensaiRules.Column, KensaiRules.Table);
            Assert.Equal(new[] { 7, 5 }, new[] { set.Row(Flaming - 1), set.Row(FlamingBurst - 1) });
        }
    }

    [DataFact]
    public void ByTheBookTheWeaponMustBeMasterworkAtLeast()
    {
        var (f, pc, w, rules) = Setup(3); using var _ = f;
        Wield(w, pc, rules, Longsword, masterwork: false);
        Assert.Equal(KensaiRules.NotMasterwork, KensaiRules.Quote(w, pc, 0));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(40, KensaiRules.Imbue(w, pc, 0));
        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        Assert.Equal(160 - 40, KensaiRules.Quote(w, pc, 0));             // its own power makes it magic now
    }

    [DataFact]
    public void BurstAndThunderingAddTheirDiceToACriticalOnly()
    {
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        var sword = Wield(w, pc, rules, Longsword);
        KensaiRules.Imbue(w, pc, 0);
        KensaiRules.Imbue(w, pc, FlamingBurst);
        KensaiRules.Imbue(w, pc, Thundering);
        var foe = Foe(w, pc, new(2, 0, 0));
        var plain = new DamageRoll();
        KensaiRules.ExtraDamage(Attack(rules, pc, foe, sword), plain, 4, critical: false, multiplier: 2);
        Assert.Empty(plain.ByType);
        var x3 = new DamageRoll();
        KensaiRules.ExtraDamage(rules.Context(pc, foe, sword, false, new ScriptedDice(1, 10, 10, 8, 8)), x3, 4, critical: true, multiplier: 3);
        Assert.Equal(20, x3.ByType[Fire]);                              // two d10 for a x3 weapon
        Assert.Equal(16, x3.ByType[Sonic]);                             // two d8
        Assert.True(KensaiRules.Thunders(Attack(rules, pc, foe, sword)));
    }

    [DataFact]
    public void ViciousAndMercifulAddADieAndMercyCanBeSuppressed()
    {
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        var sword = Wield(w, pc, rules, Longsword);
        KensaiRules.Imbue(w, pc, 0);
        KensaiRules.Imbue(w, pc, Vicious);
        KensaiRules.Imbue(w, pc, Merciful);
        var foe = Foe(w, pc, new(2, 0, 0));
        var d = new DamageRoll();
        KensaiRules.ExtraDamage(rules.Context(pc, foe, sword, false, new ScriptedDice(1, 6, 6, 6)), d, 4, critical: false, multiplier: 1);
        Assert.Equal(18, d.ByType[4]);                                  // merciful 1d6 and vicious 2d6, as the weapon's damage
        Assert.True(KensaiRules.Vicious(Attack(rules, pc, foe, sword)));
        Assert.True(KensaiRules.Merciful(Attack(rules, pc, foe, sword)));
        pc.Locals.Ints[KensaiRules.MercyOffLocal] = 1;
        Assert.False(KensaiRules.Merciful(Attack(rules, pc, foe, sword)));
        var off = new DamageRoll();
        KensaiRules.ExtraDamage(rules.Context(pc, foe, sword, false, new ScriptedDice(1, 6, 6)), off, 4, critical: false, multiplier: 1);
        Assert.Equal(12, off.ByType[4]);
    }

    [DataFact]
    public void DistanceAndSeekingAreForRangedWeapons()
    {
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        Wield(w, pc, rules, Longsword);
        KensaiRules.Imbue(w, pc, 0);
        Assert.Equal(KensaiRules.WrongWeapon, KensaiRules.Quote(w, pc, Distance));
        var bow = Wield(w, pc, rules, Longbow);
        KensaiRules.Imbue(w, pc, 0);
        KensaiRules.Imbue(w, pc, Distance);
        KensaiRules.Imbue(w, pc, Seeking);
        var foe = Foe(w, pc, new(8, 0, 0));
        var shot = Attack(rules, pc, foe, bow);
        Assert.True(KensaiRules.Distant(shot));
        foe.Effects.Add(new Effect { Type = CombatK.EffectConcealment, Ints = { [0] = 50, [1] = CombatK.MissNormal } });
        Assert.Equal(0, rules.Concealment(shot));
        pc.LawfulChaotic = 50;
        Assert.Equal(50, rules.Concealment(Attack(rules, pc, foe, bow)));
    }

    [DataFact]
    public void BaneIsTwoMoreAgainstTheChosenType()
    {
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        var sword = Wield(w, pc, rules, Longsword);
        KensaiRules.Imbue(w, pc, 0);
        Assert.Equal(KensaiRules.NoBaneType, KensaiRules.Quote(w, pc, Bane));
        var foe = Foe(w, pc, new(2, 0, 0));
        pc.Locals.Ints[KensaiRules.BanePickLocal] = foe.Race + 1;
        Assert.True(KensaiRules.Imbue(w, pc, Bane) > 0);
        Assert.Equal(3, rules.Enhancement(Attack(rules, pc, foe, sword)));
        Assert.Contains(sword.Properties, p => p.Type == CombatK.IpDamageVsRace && p.SubType == foe.Race);
        foe.Race = (ushort)(foe.Race == NwRules.RacialTypeUndead ? 0 : NwRules.RacialTypeUndead);
        Assert.Equal(1, rules.Enhancement(Attack(rules, pc, foe, sword)));
    }

    [DataFact]
    public void AWeaponOfTheOtherAlignmentGivesItsWielderANegativeLevel()
    {
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        var sword = Wield(w, pc, rules, Longsword);
        KensaiRules.Imbue(w, pc, 0);
        KensaiRules.Imbue(w, pc, Holy);
        KensaiRules.Imbue(w, pc, Anarchic);
        int Levels() => pc.Effects.Where(e => e.Tag == KensaiRules.MisalignedTag).Sum(e => e.Ints[0]);
        Assert.Equal(1, Levels());                                      // anarchic, held by a lawful Kensai
        CreatureRules.AdjustAlignment(w, pc, NwRules.AlignEvil, 100, false);
        Assert.Equal(1, Levels());                                      // one a weapon, however many it opposes
        pc.Equipment.Remove(EquipSlot.RightHand);
        KensaiRules.Wielded(w, pc);
        Assert.Equal(0, Levels());
    }

    [DataFact]
    public void ANaturalWeaponKindCanBeTheSignatureWeapon()
    {
        var (f, pc, w, rules) = Setup(4); using var _ = f;
        Assert.True(rules.Stats(Claw).Creature);
        Item Claw_(int slot)
        {
            var claw = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", Claw).SetInt("StackSize", 1));
            w.Register(claw);
            pc.Equipment[slot] = claw;
            claw.Possessor = pc.Id;
            return claw;
        }
        var left = Claw_(EquipSlot.CreatureLeft);
        var right = Claw_(EquipSlot.CreatureRight);
        pc.Feats.Add(rules.Stats(Claw).Focus);
        pc.Locals.Ints[KensaiRules.TargetLocal] = Claw;
        Assert.Equal(40 * 12 / 10, KensaiRules.Imbue(w, pc, 0));        // two claws, a tenth more each; no masterwork asked
        var foe = Foe(w, pc, new(2, 0, 0));
        Assert.Equal(1, rules.Enhancement(Attack(rules, pc, foe, left)));
        Assert.Equal(1, rules.Enhancement(Attack(rules, pc, foe, right)));
        Assert.DoesNotContain(left.Properties, KensaiRules.IsPower);    // the powers are the creature's
        Assert.Equal(0, rules.Enhancement(Attack(rules, pc, foe, null)));
    }

    [DataFact]
    public void ThePlayerChoosesHowWithstandIsUsed()
    {
        const int Fireball = 58;
        var (f, pc, w, _) = Setup(10); using var __ = f;
        pc.Feats.Add(KensaiRules.FeatWithstand);
        int reflex = CreatureRules.SavingThrow(w, pc, NwRules.SaveReflex, NwRules.SaveTypeFire);
        pc.Effects.Add(new Effect { Type = NwRules.EffectSkillDecrease, Ints = { [0] = SkillIds.Concentration, [1] = 40 } });
        int? Try() => KensaiRules.Withstand(w, pc, NwRules.SaveReflex, 21 + reflex, NwRules.SaveTypeFire, null, Fireball, 0);
        Assert.Null(Try());                                             // by itself it keeps the save, the better chance
        pc.Locals.Ints[KensaiRules.WithstandLocal] = 1;
        Assert.NotNull(Try());                                          // always Concentration
        pc.Effects.Clear();
        pc.Effects.Add(new Effect { Type = NwRules.EffectSkillIncrease, Ints = { [0] = SkillIds.Concentration, [1] = 40 } });
        pc.Locals.Ints[KensaiRules.WithstandLocal] = 2;
        Assert.Null(Try());                                             // never
    }

    [DataFact]
    public void DefendingMovesEnhancementToArmourClass()
    {
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        var sword = Wield(w, pc, rules, Longsword);
        KensaiRules.Imbue(w, pc, 0);
        KensaiRules.Imbue(w, pc, 0);
        KensaiRules.Imbue(w, pc, Defending);
        var foe = Foe(w, pc, new(2, 0, 0));
        int before = rules.ArmorClass(Attack(rules, foe, pc, null));
        pc.Locals.Ints[KensaiRules.DefendLocal] = 1;
        Assert.Equal(1, rules.Enhancement(Attack(rules, pc, foe, sword)));
        Assert.Equal(before + 1, rules.ArmorClass(Attack(rules, foe, pc, null)));
        pc.Locals.Ints[KensaiRules.DefendLocal] = 5;                       // no more than it has
        Assert.Equal(0, rules.Enhancement(Attack(rules, pc, foe, sword)));
        Assert.Equal(before + 2, rules.ArmorClass(Attack(rules, foe, pc, null)));
        pc.Equipment.Remove(EquipSlot.RightHand);
        Assert.Equal(before, rules.ArmorClass(Attack(rules, foe, pc, null)));
    }

    [DataFact]
    public void BrilliantEnergyPassesArmourAndHarmsNoUndead()
    {
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        var sword = Wield(w, pc, rules, Longsword);
        KensaiRules.Imbue(w, pc, 0);
        var foe = Foe(w, pc, new(2, 0, 0));
        foe.Effects.Add(new Effect { Type = NwRules.EffectAcIncrease, Ints = { [0] = 5, [1] = NwRules.AcArmour, [2] = 0 } });
        int armoured = rules.ArmorClass(Attack(rules, pc, foe, sword));
        Assert.True(KensaiRules.Imbue(w, pc, Brilliant) > 0);
        Assert.Equal(armoured - 5, rules.ArmorClass(Attack(rules, pc, foe, sword)));
        Assert.NotEmpty(rules.Damage(Attack(rules, pc, foe, sword), false).ByType);
        foe.Race = NwRules.RacialTypeUndead;
        Assert.Empty(rules.Damage(Attack(rules, pc, foe, sword), false).ByType);
    }

    [DataFact]
    public void MightyCleavingAndKiFocus()
    {
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        var sword = Wield(w, pc, rules, Longsword);
        KensaiRules.Imbue(w, pc, 0);
        var foe = Foe(w, pc, new(2, 0, 0));
        Assert.Equal(0, KensaiRules.ExtraCleaves(w, pc));
        Assert.False(KensaiRules.KiFocused(Attack(rules, pc, foe, sword)));
        KensaiRules.Imbue(w, pc, MightyCleaving);
        KensaiRules.Imbue(w, pc, KiFocus);
        Assert.Equal(1, KensaiRules.ExtraCleaves(w, pc));
        Assert.True(KensaiRules.KiFocused(Attack(rules, pc, foe, sword)));
        pc.Feats.Add(CombatK.FeatKiStrike2);
        Assert.Equal(2, rules.DamagePower(Attack(rules, pc, foe, sword), rules.Stats(sword)));   // ki strike +2 beats its own +1
    }

    [DataFact]
    public void SpellStoringCatchesASpellAndLetsItGoOnAHit()
    {
        const int MagicMissile = 107;
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        var sword = Wield(w, pc, rules, Longsword);
        KensaiRules.Imbue(w, pc, 0);
        KensaiRules.Imbue(w, pc, SpellStoring);
        var foe = Foe(w, pc, new(2, 0, 0));
        var spells = w.System<OpenWinter.Game.Spells.SpellSystem>();
        SpellCastInfo Cast() => new() { SpellId = MagicMissile, CasterLevel = 7, SpellLevel = 1, ClassType = 10, Target = pc.Id, TargetLocation = pc.Location };
        Assert.False(KensaiRules.Stores(w, pc, Cast()));                    // not asked to
        pc.Locals.Ints[KensaiRules.StoringLocal] = 1;
        spells.RunImpact(pc, Cast());
        Assert.Equal(MagicMissile + 1, sword.Locals.Ints[KensaiRules.StoredLocal]);
        Assert.False(pc.Locals.Ints.ContainsKey(KensaiRules.StoringLocal));
        pc.Locals.Ints[KensaiRules.HoldLocal] = 1;
        Assert.Null(KensaiRules.Release(Attack(rules, pc, foe, sword)));
        pc.Locals.Ints.Remove(KensaiRules.HoldLocal);
        var let = KensaiRules.Release(Attack(rules, pc, foe, sword));
        Assert.NotNull(let);
        Assert.Equal(MagicMissile, let!.SpellId);
        Assert.Equal(7, let.CasterLevel);
        Assert.Equal(foe.Id, let.Target);
        Assert.Equal(0, sword.Locals.Ints[KensaiRules.StoredLocal]);
        Assert.Null(KensaiRules.Release(Attack(rules, pc, foe, sword)));
    }

    [DataFact]
    public void GhostTouchThrowingAndReturningWorkOnlyInTheOwnersHands()
    {
        var (f, pc, w, rules) = Setup(12); using var _ = f;
        var sword = Wield(w, pc, rules, Longsword);
        foreach (int choice in new[] { 0, GhostTouch, Throwing, Returning }) Assert.True(KensaiRules.Imbue(w, pc, choice) > 0);
        var combat = w.System<CombatSystem>();
        combat.Dice = new ScriptedDice();
        var foe = Foe(w, pc, new(2, 0, 0));
        foe.Locals.Ints[ForkIncorporeal.Local] = 1;
        Assert.Null(ForkIncorporeal.Misses(w, Attack(rules, pc, foe, sword), new ScriptedDice(1, 1)));
        int penalty = -1;
        combat.AttackResolved += o => penalty = o.Context.Penalty;
        Assert.NotEqual(CombatSystem.ThrowNoWeapon, combat.ThrowMelee(pc, foe));
        Assert.Equal(0, penalty);
        Assert.True(OpenWinter.Game.Inventory.ForkItemLock.InFlight(sword));          // on its way back (request 143)
        combat.ComeBack(pc, sword);
        Assert.Equal(sword, pc.Equipment.GetValueOrDefault(EquipSlot.RightHand));      // came back

        sword.Locals.Strings["ZH_KS_OWNER"] = "someone else";
        foe = Foe(w, pc, new(-2, 0, 0));                                             // the first may be dead of it
        foe.Locals.Ints[ForkIncorporeal.Local] = 1;
        penalty = -1;
        Assert.NotNull(ForkIncorporeal.Misses(w, Attack(rules, pc, foe, sword), new ScriptedDice(1, 1)));
        Assert.NotEqual(CombatSystem.ThrowNoWeapon, combat.ThrowMelee(pc, foe));
        Assert.Equal(4, penalty);
        Assert.NotEqual(sword, pc.Equipment.GetValueOrDefault(EquipSlot.RightHand));
    }
}
