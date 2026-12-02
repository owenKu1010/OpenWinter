using System.Numerics;
using System.Reflection;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Mind Blade Enhancement (Expanded Psionics Handbook 27): the abilities a soulknife puts on the blade, from fork_weaponability.2da's Soulknife column.</summary>
public class SoulknifeEnhancementTests
{
    const int ShortSword = 0, Rogue = 8, Keen = 43;
    // Bits in the Soulknife column.
    const int Defending = 1 << 0, KeenBit = 1 << 1, Lucky = 1 << 2, MightyCleaving = 1 << 3, Psychokinetic = 1 << 4, Sundering = 1 << 5,
        Vicious = 1 << 6, Collision = 1 << 7, Mindcrusher = 1 << 8, PsychokineticBurst = 1 << 9, Suppression = 1 << 10,
        Bodyfeeder = 1 << 11, Mindfeeder = 1 << 12, Soulbreaker = 1 << 13;

    const string AbilityTable = "2DA V2.0\n\n   Label Cost Kind Align Group Type SubType CostValue Param Flag OnHit Soulbow Soulknife\n"
        + "0 Defending 1 0 0 0 **** **** **** **** 16 **** **** 0\n"
        + "1 Keen 1 2 0 0 43 **** **** **** 0 **** **** 1\n"
        + "2 Lucky 1 0 0 0 **** **** **** **** 10 **** 7 2\n"
        + "3 MightyCleaving 1 1 0 0 **** **** **** **** 17 **** **** 3\n"
        + "4 Psychokinetic 1 0 0 4 16 5 6 **** 0 **** 4 4\n"
        + "5 Sundering 1 1 0 0 **** **** **** **** 18 **** **** 5\n"
        + "6 Vicious 2 1 0 0 16 5 10 **** 15 **** **** 6\n"
        + "7 Collision 2 0 0 0 16 5 5 **** 0 **** 8 7\n"
        + "8 Mindcrusher 2 0 0 0 **** **** **** **** 19 **** **** 8\n"
        + "9 PsychokineticBurst 2 0 0 4 16 5 6 **** 8 **** 11 9\n"
        + "10 Suppression 2 0 0 0 **** **** **** **** 13 **** 18 10\n"
        + "11 Bodyfeeder 3 0 0 0 **** **** **** **** 20 **** **** 11\n"
        + "12 Mindfeeder 3 0 0 0 **** **** **** **** 21 **** **** 12\n"
        + "13 Soulbreaker 3 0 0 0 **** **** **** **** 22 **** **** 13\n";

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, CreatureCombatRules Rules) Setup(int level, bool feat = true)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("SoulknifeEnh");
        var w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("fork soulknife enhancement");
        source.Set(ResKey.Of("fork_classfeat", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            $"2DA V2.0\r\n\r\n   Feat Class\r\n0 {SoulknifeRules.FeatMindBlade} {Rogue}\r\n"));
        source.Set(ResKey.Of(WeaponAbilities.Table, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(AbilityTable));
        w.Resources.AddFirst(source);
        pc.Feats.Add(SoulknifeRules.FeatMindBlade);
        if (feat) pc.Feats.Add(SoulknifeRules.FeatEnhancement);
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Rogue, Level = level });
        pc.Equipment.Clear();
        var rules = (CreatureCombatRules)typeof(CombatSystem).GetProperty("Creature", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w.System<CombatSystem>())!;
        return (f, pc, w, rules);
    }

    static Item Blade(World w, Creature c)
    {
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", ShortSword).SetInt("StackSize", 1));
        item.Tag = SoulknifeRules.BladeTag;
        w.Register(item);
        c.Equipment[EquipSlot.RightHand] = item;
        item.Possessor = c.Id;
        return item;
    }

    static Creature Foe(World w, Creature pc)
    {
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(2, 0, 0), 0);
        CreatureRules.EnsureInit(w, foe);                                     // or its first wound sets its hit points back
        foe.BaseHitPoints = foe.MaxHitPoints = foe.CurrentHitPoints = 500;
        return foe;
    }

    static AttackContext Hit(CreatureCombatRules rules, Creature c, GameObject target, Item? weapon) =>
        rules.Context(c, target, weapon, false, new ScriptedDice(1, 10));

    static void Choose(Creature c, int mask) => c.Locals.Ints[SoulknifeRules.AbilLocal] = mask;

    static AttackOutcome Strike(World w, AttackContext a, params int[] rolls)
    {
        var combat = w.System<CombatSystem>();
        combat.Dice = new ScriptedDice(1, rolls);
        return combat.Resolve(a);
    }

    [DataFact]
    public void TheBudgetGrowsEveryFourLevelsFromSixthAndPaysTheFirstChoicesFirst()
    {
        var (f, pc, w, _) = Setup(6, feat: false); using var _f = f;
        Choose(pc, KeenBit | Vicious);
        Assert.Equal(0, SoulknifeRules.Budget(w, pc));                       // no feat, no abilities
        Assert.Equal(0, SoulknifeRules.Chosen(w, pc));
        pc.Feats.Add(SoulknifeRules.FeatEnhancement);
        Assert.Equal(1, SoulknifeRules.Budget(w, pc));
        Assert.Equal(KeenBit, SoulknifeRules.Chosen(w, pc));                 // vicious (+2) waits for the level that pays it
        pc.Classes[0].Level = 10;
        Assert.Equal(2, SoulknifeRules.Budget(w, pc));
        Assert.Equal(KeenBit, SoulknifeRules.Chosen(w, pc));                 // keen first, one point left
        pc.Classes[0].Level = 14;
        Assert.Equal(KeenBit | Vicious, SoulknifeRules.Chosen(w, pc));
        pc.Classes[0].Level = 18;
        Assert.Equal(4, SoulknifeRules.Budget(w, pc));
        pc.Classes[0].Level = 21;
        Assert.Equal(4, SoulknifeRules.Budget(w, pc));
        pc.Classes[0].Level = 22;                                            // epic: +1 at 22nd and each four levels after
        Assert.Equal(5, SoulknifeRules.Budget(w, pc));
        pc.Classes[0].Level = 30;
        Assert.Equal(7, SoulknifeRules.Budget(w, pc));
    }

    [Fact]
    public void TheEnhancementAndTheBudgetFollowTheBookPastTwentieth()
    {
        int[] levels = [1, 3, 4, 8, 19, 20, 21, 24, 25, 29, 30, 40];
        Assert.Equal([0, 0, 1, 2, 4, 5, 5, 5, 6, 6, 7, 9], levels.Select(SoulknifeRules.BonusAt));
        Assert.Equal([0, 0, 0, 1, 4, 4, 4, 5, 5, 6, 7, 9], levels.Select(SoulknifeRules.BudgetAt));
    }

    [DataFact]
    public void TheChosenAbilitiesAreOnTheBladeAndAThrownOneLacksTheMeleeOnes()
    {
        var (f, pc, w, rules) = Setup(10); using var _f = f;
        var blade = Blade(w, pc);
        var foe = Foe(w, pc);
        Choose(pc, KeenBit | MightyCleaving);
        var props = SoulknifeRules.Properties(Hit(rules, pc, foe, blade), blade).ToList();
        Assert.Contains(props, p => p.Type == Keen);
        Assert.Equal(1, SoulknifeRules.ExtraCleaves(w, pc));
        Assert.False(SoulknifeRules.Sundering(w, pc));
        Choose(pc, Sundering);
        Assert.True(SoulknifeRules.Sundering(w, pc));
        Assert.Equal(0, SoulknifeRules.ExtraCleaves(w, pc));
        Choose(pc, Vicious);
        Assert.True(SoulknifeRules.Flagged(Hit(rules, pc, foe, blade), SoulknifeRules.FlagVicious));
        var thrown = Hit(rules, pc, foe, blade);
        thrown.Ranged = true;
        Assert.False(SoulknifeRules.Flagged(thrown, SoulknifeRules.FlagVicious));
    }

    [DataFact]
    public void InANullPsionicsFieldTheBladeIsAPlainWeapon()
    {
        var (f, pc, w, rules) = Setup(10); using var _f = f;
        var blade = Blade(w, pc);
        var foe = Foe(w, pc);
        Choose(pc, KeenBit);
        Assert.Equal(2, rules.Enhancement(Hit(rules, pc, foe, blade)));
        Assert.Equal(2, rules.DamagePower(Hit(rules, pc, foe, blade), rules.Stats(blade)));   // the +2 blade overcomes +2 reduction
        pc.Area!.Locals.Ints[NullField.Local] = NullField.KindPsionic;
        Assert.Equal(0, rules.Enhancement(Hit(rules, pc, foe, blade)));
        Assert.Empty(SoulknifeRules.Properties(Hit(rules, pc, foe, blade), blade));
        Assert.Equal(0, SoulknifeRules.DamagePower(Hit(rules, pc, foe, blade), 0));
    }

    [DataFact]
    public void ADefendingBladeMovesItsBonusOntoArmourClass()
    {
        var (f, pc, w, rules) = Setup(8); using var _f = f;
        var blade = Blade(w, pc);
        var foe = Foe(w, pc);
        int ac = rules.ArmorClass(Hit(rules, foe, pc, null));
        pc.Locals.Ints[SoulknifeRules.DefendLocal] = 1;
        Assert.Equal(0, SoulknifeRules.Defending(w, pc));                    // not chosen
        Choose(pc, Defending);
        Assert.Equal(1, SoulknifeRules.Defending(w, pc));
        Assert.Equal(1, rules.Enhancement(Hit(rules, pc, foe, blade)));      // +2 blade, one point on armour class
        Assert.Equal(ac + 1, rules.ArmorClass(Hit(rules, foe, pc, null)));
        pc.Locals.Ints[SoulknifeRules.DefendLocal] = 9;
        Assert.Equal(2, SoulknifeRules.Defending(w, pc));                    // no more than the blade has
        Assert.Equal(0, rules.Enhancement(Hit(rules, pc, foe, blade)));
        // In combat (tabletop) the choice is the one standing when the round began; a change waits for the next round.
        pc.Locals.Ints[SoulknifeRules.DefendLocal] = 1;
        pc.InCombat = true;
        SoulknifeRules.RoundBegins(pc);
        pc.Locals.Ints[SoulknifeRules.DefendLocal] = 2;
        Assert.Equal(1, SoulknifeRules.Defending(w, pc));
        TurnEconomy.NewRound(pc);
        Assert.Equal(2, SoulknifeRules.Defending(w, pc));
        pc.Locals.Ints[SoulknifeRules.DefendLocal] = 0;
        pc.InCombat = false;
        Assert.Equal(0, SoulknifeRules.Defending(w, pc));                    // out of combat at once
    }

    [DataFact]
    public void ALuckyBladeRollsAgainOnceADay()
    {
        var (f, pc, w, rules) = Setup(6); using var _f = f;
        var blade = Blade(w, pc);
        var foe = Foe(w, pc);
        Assert.False(SoulknifeRules.TakeLucky(Hit(rules, pc, foe, blade)));
        Choose(pc, Lucky);
        var o = Strike(w, Hit(rules, pc, foe, blade), 1, 18);
        Assert.True(o.Hit);
        Assert.Contains("Lucky Blade", o.Feedback);
        Assert.False(SoulknifeRules.TakeLucky(Hit(rules, pc, foe, blade)));
        CreatureRules.Rest(w, pc);
        Assert.True(SoulknifeRules.TakeLucky(Hit(rules, pc, foe, blade)));
    }

    [DataFact]
    public void ViciousHurtsTheWielderAndTheFeedersFeedOnACritical()
    {
        var (f, pc, w, rules) = Setup(20); using var _f = f;
        var blade = Blade(w, pc);
        var foe = Foe(w, pc);
        pc.MaxHitPoints = pc.CurrentHitPoints = 200;
        Choose(pc, Vicious);
        var o = Strike(w, Hit(rules, pc, foe, blade), 15);
        Assert.True(o.Hit);
        Assert.InRange(pc.CurrentHitPoints, 194, 199);
        Choose(pc, Bodyfeeder);
        o = Strike(w, Hit(rules, pc, foe, blade), 20, 20);
        Assert.True(o.Critical);
        Assert.Contains("Bodyfeeder", o.Feedback);
        Assert.Contains(pc.Effects, e => e.Tag == SoulknifeRules.BodyfeederTag && e.Ints[0] == o.Dealt);
        Choose(pc, Soulbreaker);
        o = Strike(w, Hit(rules, pc, foe, blade), 20, 20);
        Assert.True(o.Critical);
        Assert.Contains(foe.Effects, e => e.Tag?.StartsWith(ForkNegativeLevelSystem.Tag + ":", StringComparison.Ordinal) == true && e.Tag.EndsWith(":18", StringComparison.Ordinal));
    }

    [DataFact]
    public void MindfeederGivesTemporaryPowerPointsThatDoNotStack()
    {
        var (f, pc, w, rules) = Setup(20); using var _f = f;
        var blade = Blade(w, pc);
        var foe = Foe(w, pc);
        Choose(pc, Mindfeeder);
        var o = Strike(w, Hit(rules, pc, foe, blade), 20, 20);
        Assert.True(o.Critical);
        Assert.Contains("Mindfeeder", o.Feedback);
        Assert.Equal(o.Dealt, ForkPsiTemp.Left(w, pc));
        Assert.False(ForkPsiTemp.Give(w, pc, o.Dealt - 1, SoulknifeRules.FeedSeconds, SoulknifeRules.FeedTag));   // the higher stands
        Assert.True(ForkPsiTemp.Give(w, pc, o.Dealt + 5, SoulknifeRules.FeedSeconds, SoulknifeRules.FeedTag));
        Assert.Equal(o.Dealt + 5, ForkPsiTemp.Left(w, pc));
    }
}
