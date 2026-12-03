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

/// <summary>The Brawler: fists by class level, blocking, extra unarmed attacks and damage reduction.</summary>
public class BrawlerTests
{
    const int Longsword = 1, Brawler = 522;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, CreatureCombatRules Rules) Setup(int level)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Brawler");
        var w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("fork brawler");
        string table = $"2DA V2.0\n\n   Feat Class\n0 {BrawlerRules.FeatFists} {Brawler}\n";
        source.Set(ResKey.Of("fork_classfeat", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(table.Replace("\n", "\r\n")));
        w.Resources.AddFirst(source);
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Brawler, Level = level });
        pc.Equipment.Clear();
        pc.Feats.Add(BrawlerRules.FeatFists);
        var rules = (CreatureCombatRules)typeof(CombatSystem).GetProperty("Creature", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w.System<CombatSystem>())!;
        return (f, pc, w, rules);
    }

    static Creature Foe(World w, Creature pc)
    {
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(1f, 0, 0), 0);
        return foe;
    }

    static void Wield(World w, Creature c)
    {
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", Longsword).SetInt("StackSize", 1));
        w.Register(item);
        c.Equipment[EquipSlot.RightHand] = item;
        item.Possessor = c.Id;
    }

    [DataTheory]
    [InlineData(1, 1, 6, 0)]
    [InlineData(6, 1, 8, 1)]
    [InlineData(12, 1, 10, 2)]
    [InlineData(18, 2, 6, 3)]
    [InlineData(24, 2, 8, 4)]
    [InlineData(30, 2, 10, 5)]
    [InlineData(36, 3, 8, 6)]
    public void FistsGrowAndCountAsMagicEverySixLevels(int level, int count, int die, int power)
    {
        var (f, pc, w, rules) = Setup(level); using var _f = f;
        var a = rules.Context(pc, Foe(w, pc), null, false, w.System<CombatSystem>().Dice);
        Assert.Equal((count, die), rules.WeaponDiceOf(a, rules.Stats(null)));
        Assert.Equal(power, BrawlerRules.FistPower(w, pc));
        Assert.Equal(power >= 6 ? 7 : power, rules.DamagePower(a, rules.Stats(null)));
    }

    [DataFact]
    public void AWeaponInHandTurnsTheFistsOff()
    {
        var (f, pc, w, rules) = Setup(18); using var _f = f;
        pc.Feats.Add(BrawlerRules.FeatBlock1 + 2);
        pc.Feats.Add(BrawlerRules.FeatExtra1);
        Assert.NotNull(BrawlerRules.FistDice(w, pc));
        Assert.Equal(3, BrawlerRules.Block(w, pc));
        Assert.Equal(1, BrawlerRules.ExtraAttacks(w, pc, 0));
        Assert.Equal(0, BrawlerRules.ExtraAttacks(w, pc, 2));
        Wield(w, pc);
        Assert.Null(BrawlerRules.FistDice(w, pc));
        Assert.Equal(0, BrawlerRules.Block(w, pc));
        Assert.Equal(0, BrawlerRules.ExtraAttacks(w, pc, 0));
    }

    [DataFact]
    public void BlockingIsAShieldBonusAndExtraAttacksJoinTheRound()
    {
        var (f, pc, w, rules) = Setup(24); using var _f = f;
        var foe = Foe(w, pc);
        int ac = CreatureRules.ArmorClass(w, pc, foe).Total, attacks = rules.PlanRound(pc).Count;
        pc.Feats.Add(BrawlerRules.FeatBlock1 + 4);
        pc.Feats.Add(BrawlerRules.FeatExtra1 + 2);
        Assert.Equal(ac + 5, CreatureRules.ArmorClass(w, pc, foe).Total);
        Assert.Equal(attacks + 3, rules.PlanRound(pc).Count);
        pc.Classes.Add(new CreatureClass { Class = NwRules.ClassMonk, Level = 1 });
        Assert.Equal(0, BrawlerRules.ExtraAttacks(w, pc, 0));
    }

    [DataFact]
    public void DamageReductionTakesTheBetterOfItAndTheEpicFeat()
    {
        var (f, pc, w, _) = Setup(26); using var _f = f;
        int before = ForkFeatGifts.Reduction(w, pc, 0);
        pc.Feats.Add(BrawlerRules.FeatReduction3 + 1);
        Assert.Equal(before + 6, ForkFeatGifts.Reduction(w, pc, 0));
        pc.Feats.Add(492);                      // epic Damage Reduction 3
        Assert.Equal(before + 6, ForkFeatGifts.Reduction(w, pc, 0));
    }
}
