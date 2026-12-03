using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 272: fork_twoweapon.2da — more off-hand attacks, a shield bonus with two weapons, and a rend.</summary>
public class ForkTwoWeaponTests
{
    const int Greater = 30001, Perfect = 30002, Defense = 30003, GreaterDefense = 30004, Rend = 30005;
    const int Shortsword = 0, Longsword = 1;

    static ForkManeuversTests.Scene Setup(out Item main, out Item off)
    {
        var s = new ForkManeuversTests.Scene();
        var source = new MemorySource("fork twoweapon");
        source.Set(ResKey.Of(ForkTwoWeapon.Table, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Feat OffAttacks Shield ShieldDefend RendDice RendWeapon RendStr\r\n" +
            $"0  {Greater} 3 **** **** **** **** ****\r\n" +
            $"1  {Perfect} -1 **** **** **** **** ****\r\n" +
            $"2  {Defense} **** 1 2 **** **** ****\r\n" +
            $"3  {GreaterDefense} **** 3 5 **** **** ****\r\n" +
            $"4  {Rend} **** **** **** 1d6 1 150\r\n"));
        s.W.Resources.AddFirst(source);
        main = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        off = s.Give(s.Pc, EquipSlot.LeftHand, s.Make(Shortsword));
        return s;
    }

    static List<int> OffPenalties(ForkManeuversTests.Scene s) => s.Combat.Rules.PlanRound(s.Pc).Where(p => p.OffHand).Select(p => p.Penalty).ToList();

    [DataFact]
    public void FeatsInTheTableGiveTheOffHandMoreAttacks()
    {
        using var s = Setup(out _, out _);
        s.Pc.Feats.Clear();
        s.Pc.Classes.Clear();
        s.Pc.Classes.Add(new CreatureClass { Class = 4, Level = 16 });          // fighter: attacks at -0, -5, -10, -15
        Assert.Equal(new[] { 0 }, OffPenalties(s));
        s.Pc.Feats.Add(CombatK.FeatImprovedTwoWeaponFighting);
        Assert.Equal(new[] { 0, 5 }, OffPenalties(s));
        s.Pc.Feats.Add(Greater);
        Assert.Equal(new[] { 0, 5, 10 }, OffPenalties(s));
        s.Pc.Feats.Add(Perfect);
        int mainAttacks = s.Combat.Rules.PlanRound(s.Pc).Count(p => !p.OffHand && !p.Extra);
        Assert.Equal(4, mainAttacks);
        Assert.Equal(new[] { 0, 5, 10, 15 }, OffPenalties(s));
        s.Pc.Equipment.Remove(EquipSlot.LeftHand);
        Assert.Empty(OffPenalties(s));
    }

    [DataFact]
    public void TwoWeaponsGiveTheListedShieldBonusAndMoreOnTheDefensive()
    {
        using var s = Setup(out _, out var off);
        s.Pc.Feats.Clear();
        var foe = s.Foe(1.2f, 0);
        s.Fight(s.Pc, foe);
        int armor = s.Armor(foe, s.Pc);
        s.Pc.Feats.Add(Defense);
        Assert.Equal(armor + 1, s.Armor(foe, s.Pc));
        s.Pc.Feats.Add(GreaterDefense);
        Assert.Equal(armor + 3, s.Armor(foe, s.Pc));                            // the best, not the sum
        s.Pc.Equipment.Remove(EquipSlot.LeftHand);
        Assert.Equal(0, ForkTwoWeapon.ShieldBonus(s.W, s.Pc));
        s.Give(s.Pc, EquipSlot.LeftHand, off);
        s.Combat.TotalDefense(s.Pc);
        Assert.Equal(5, ForkTwoWeapon.ShieldBonus(s.W, s.Pc));
    }

    [DataFact]
    public void BothHandsOnOneFoeRendOnceARound()
    {
        using var s = Setup(out var main, out var off);
        s.Pc.Feats.Clear();
        s.Pc.Feats.Add(Rend);
        var foe = s.Foe(1.2f, 0);
        var hands = new HandHits();
        AttackOutcome Hit(bool offHand, Creature target, HandHits? round)
        {
            var a = s.Combat.Rules.Context(s.Pc, target, offHand ? off : main, offHand, s.Combat.Dice);
            a.Hands = round;
            var o = new AttackOutcome { Context = a, Hit = true };
            ForkTwoWeapon.Landed(s.W, o);
            return o;
        }
        int str = CreatureRules.AbilityModifier(s.W, s.Pc, NwRules.AbilityStr);
        int hp = foe.CurrentHitPoints;
        s.Roll(4, 3);                                                            // 1d6 and the short sword's die
        Assert.DoesNotContain("Two-Weapon Rend", Hit(false, foe, hands).Feedback);
        Assert.Equal(hp, foe.CurrentHitPoints);
        var other = s.Foe(-1.2f, 0);
        Assert.Empty(Hit(true, other, hands).Feedback);                         // the other hand on another foe
        s.Roll(4, 3);
        var rend = s.Combat.Rules.Context(s.Pc, foe, off, true, s.Combat.Dice);
        rend.Hands = hands;
        var outcome = new AttackOutcome { Context = rend, Hit = true };
        ForkTwoWeapon.Landed(s.W, outcome);
        Assert.Contains("Two-Weapon Rend", outcome.Feedback);
        Assert.Equal(hp - (4 + 3 + (str > 0 ? str * 3 / 2 : str)), foe.CurrentHitPoints);
        hp = foe.CurrentHitPoints;
        Assert.Empty(Hit(false, foe, hands).Feedback);                          // once a round
        Assert.Empty(Hit(false, foe, null).Feedback);                           // not a round attack
        Assert.Equal(hp, foe.CurrentHitPoints);
    }

    [DataFact]
    public void ARoundOfAttacksRends()
    {
        using var s = Setup(out _, out _);
        s.Pc.Feats.Clear();
        s.Pc.Feats.Add(Rend);
        var foe = s.Foe(1.2f, 0);
        bool rent = false;
        s.Combat.AttackResolved += o => rent |= o.Feedback.Contains("Two-Weapon Rend");
        s.Combat.Dice = new ScriptedDice(1, Enumerable.Repeat(20, 200).ToArray());
        s.Fight(s.Pc, foe);
        for (int i = 0; i < 80 && !rent; i++) s.F.Server.Tick(.1f);
        Assert.True(rent);
    }
}
