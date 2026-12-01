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

/// <summary>The Bowman and the Blood Archer: sneak attack dice, Sniper's Skill, Blood Bow and Regeneration.</summary>
public class Prc35Tests
{
    const int Longsword = 1, Longbow = 8, Shortbow = 11, Bowman = 4, BloodArcher = 5;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, CreatureCombatRules Rules) Setup(int bowman, int blood)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Archer");
        var w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("fork prc35");
        string table = $"2DA V2.0\n\n   Feat Class\n0 {Prc35Rules.FeatBowmanSneak} {Bowman}\n1 {Prc35Rules.FeatBloodBow} {BloodArcher}\n"
            + $"2 {Prc35Rules.FeatBloodRegen} {BloodArcher}\n3 {Prc35Rules.FeatBloodSneak} {BloodArcher}\n";
        source.Set(ResKey.Of("fork_classfeat", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(table.Replace("\n", "\r\n")));
        w.Resources.AddFirst(source);
        pc.Classes.Clear();
        if (bowman > 0) pc.Classes.Add(new CreatureClass { Class = Bowman, Level = bowman });
        if (blood > 0) pc.Classes.Add(new CreatureClass { Class = BloodArcher, Level = blood });
        pc.Equipment.Clear();
        var rules = (CreatureCombatRules)typeof(CombatSystem).GetProperty("Creature", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w.System<CombatSystem>())!;
        return (f, pc, w, rules);
    }

    static Item Wield(World w, Creature c, int baseItem)
    {
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", baseItem).SetInt("StackSize", 1));
        w.Register(item);
        c.Equipment[EquipSlot.RightHand] = item;
        item.Possessor = c.Id;
        return item;
    }

    static Creature Foe(World w, Creature pc)
    {
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(8, 0, 0), 0);
        return foe;
    }

    static AttackContext Attack(CreatureCombatRules rules, Creature c, GameObject target, Item? weapon) =>
        rules.Context(c, target, weapon, false, new ScriptedDice());

    [DataFact]
    public void TheBowmansSneakAttackGrowsEveryFourLevelsWithAnyWeapon()
    {
        var (f, pc, w, rules) = Setup(7, 0); using var _ = f;
        int before = rules.SneakDice(pc).Sneak;
        pc.Feats.Add(Prc35Rules.FeatBowmanSneak);
        Assert.Equal(before + 2, rules.SneakDice(pc).Sneak);                               // 1d6, and 1d6 more at level 4
        Assert.Equal(before + 2, rules.SneakDice(pc, Wield(w, pc, Longsword)).Sneak);
        pc.Classes[0].Level = 20;
        Assert.Equal(before + 6, rules.SneakDice(pc).Sneak);
        pc.Classes[0].Level = 3;
        Assert.Equal(before + 1, rules.SneakDice(pc).Sneak);
    }

    [DataFact]
    public void TheBloodArchersSneakAttackNeedsALongbow()
    {
        var (f, pc, w, rules) = Setup(0, 8); using var _ = f;
        int before = rules.SneakDice(pc).Sneak;
        pc.Feats.Add(Prc35Rules.FeatBloodSneak);
        Assert.Equal(before + 2, rules.SneakDice(pc, Wield(w, pc, Longbow)).Sneak);
        Assert.Equal(before, rules.SneakDice(pc, Wield(w, pc, Shortbow)).Sneak);
        Assert.Equal(before, rules.SneakDice(pc).Sneak);
        var bow = Wield(w, pc, Longbow);
        pc.Classes[0].Level = 10;
        Assert.Equal(before + 3, rules.SneakDice(pc, bow).Sneak);
        pc.Classes[0].Level = 5;
        Assert.Equal(before + 1, rules.SneakDice(pc, bow).Sneak);
        pc.Classes[0].Level = 4;
        Assert.Equal(before, rules.SneakDice(pc, bow).Sneak);
    }

    [DataFact]
    public void SnipersSkillAddsTheDexterityBonusWithBowsOnly()
    {
        var (f, pc, w, rules) = Setup(5, 0); using var _ = f;
        pc.Feats.Add(Prc35Rules.FeatSniper);
        var foe = Foe(w, pc);
        int dex = Math.Max(0, CreatureRules.AbilityModifier(w, pc, NwRules.AbilityDex));
        Assert.Equal(dex, Prc35Rules.SniperDamage(Attack(rules, pc, foe, Wield(w, pc, Longbow))));
        Assert.Equal(dex, Prc35Rules.SniperDamage(Attack(rules, pc, foe, Wield(w, pc, Shortbow))));
        Assert.Equal(0, Prc35Rules.SniperDamage(Attack(rules, pc, foe, Wield(w, pc, Longsword))));
        pc.Feats.Remove(Prc35Rules.FeatSniper);
        Assert.Equal(0, Prc35Rules.SniperDamage(Attack(rules, pc, foe, Wield(w, pc, Longbow))));
    }

    [DataFact]
    public void BloodBowAddsToAttackRollsWithALongbow()
    {
        var (f, pc, w, rules) = Setup(0, 6); using var _ = f;
        var foe = Foe(w, pc);
        var bow = Wield(w, pc, Longbow);
        int before = rules.SituationAttackModifier(Attack(rules, pc, foe, bow));
        pc.Feats.Add(Prc35Rules.FeatBloodBow);
        Assert.Equal(before + 2, rules.SituationAttackModifier(Attack(rules, pc, foe, bow)));
        pc.Classes[0].Level = 9;
        Assert.Equal(3, Prc35Rules.BloodBow(Attack(rules, pc, foe, bow)));
        pc.Classes[0].Level = 2;
        Assert.Equal(0, Prc35Rules.BloodBow(Attack(rules, pc, foe, bow)));
        pc.Classes[0].Level = 9;
        Assert.Equal(0, Prc35Rules.BloodBow(Attack(rules, pc, foe, Wield(w, pc, Shortbow))));
        Assert.Equal(0, Prc35Rules.BloodBow(Attack(rules, pc, foe, Wield(w, pc, Longsword))));
    }

    [DataFact]
    public void RegenerationHealsOnceARound()
    {
        var (f, pc, w, _) = Setup(0, 4); using var __ = f;
        pc.Feats.Add(Prc35Rules.FeatBloodRegen);
        Assert.Equal(1, Prc35Rules.Regeneration(w, pc));
        pc.MaxHitPoints = Math.Max(pc.MaxHitPoints, 40);
        pc.CurrentHitPoints = 10;
        int max = HitPoints.Maximum(pc);
        Assert.True(max > 15);
        double now = w.RuleTime + 100;
        Prc35Rules.Step(w, now);
        Assert.Equal(11, HitPoints.Current(pc));
        Prc35Rules.Step(w, now + 3);                                                       // the same round
        Assert.Equal(11, HitPoints.Current(pc));
        pc.Classes[0].Level = 7;
        Prc35Rules.Step(w, now + 6);
        Assert.Equal(13, HitPoints.Current(pc));
        pc.Feats.Remove(Prc35Rules.FeatBloodRegen);
        Prc35Rules.Step(w, now + 12);
        Assert.Equal(13, HitPoints.Current(pc));
    }
}
