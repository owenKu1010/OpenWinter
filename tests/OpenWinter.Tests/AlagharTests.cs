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

/// <summary>The Alaghar: Silverbeard's natural armor and Clangeddin's Strike.</summary>
public class AlagharTests
{
    const int Longsword = 1, Alaghar = 517;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, CreatureCombatRules Rules) Setup(int level, bool classic = false)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Silverbeard");
        var w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("fork alaghar");
        string table = $"2DA V2.0\n\n   Feat Class\n0 {AlagharRules.FeatSilverbeard} {Alaghar}\n1 {AlagharRules.FeatStrike} {Alaghar}\n";
        source.Set(ResKey.Of("fork_classfeat", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(table.Replace("\n", "\r\n")));
        w.Resources.AddFirst(source);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Alaghar, Level = level });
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
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(1f, 0, 0), 0);
        return foe;
    }

    static AttackContext Attack(CreatureCombatRules rules, Creature c, GameObject target, Item? weapon, int feat = -1)
    {
        var a = rules.Context(c, target, weapon, false, new ScriptedDice(1, Enumerable.Repeat(1, 40).ToArray()));      // every die a 1
        a.SpecialFeat = feat;
        return a;
    }

    [DataTheory]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(5, 2)]
    [InlineData(8, 3)]
    [InlineData(11, 4)]
    [InlineData(14, 5)]
    public void SilverbeardGrowsTheNaturalArmorEveryThreeLevels(int level, int armor)
    {
        var (f, pc, w, _) = Setup(level); using var _f = f;
        int before = CreatureRules.ArmorClass(w, pc).Natural;
        pc.Feats.Add(AlagharRules.FeatSilverbeard);
        Assert.Equal(armor, AlagharRules.NaturalArmor(w, pc));
        Assert.Equal(before + armor, CreatureRules.ArmorClass(w, pc).Natural);
    }

    [DataTheory]
    [InlineData(false, 3, 5)]
    [InlineData(true, 3, 9)]
    public void ClangeddinsStrikeTriplesTheDamageOfABattleaxe(bool classic, int hit, int critical)
    {
        var (f, pc, w, rules) = Setup(3, classic); using var _f = f;
        pc.Feats.Add(AlagharRules.FeatStrike);
        var foe = Foe(w, pc);
        var axe = Wield(w, pc, AlagharRules.Battleaxe);
        int plain = rules.Damage(Attack(rules, pc, foe, axe), false).ByType.Values.Sum();
        Assert.True(plain > 0);
        Assert.Equal(plain * hit, rules.Damage(Attack(rules, pc, foe, axe, AlagharRules.FeatStrike), false).ByType.Values.Sum());
        Assert.Equal(plain * critical, rules.Damage(Attack(rules, pc, foe, axe, AlagharRules.FeatStrike), true).ByType.Values.Sum());
        // Another weapon: nothing more.
        var sword = Wield(w, pc, Longsword);
        int swordPlain = rules.Damage(Attack(rules, pc, foe, sword), false).ByType.Values.Sum();
        Assert.Equal(swordPlain, rules.Damage(Attack(rules, pc, foe, sword, AlagharRules.FeatStrike), false).ByType.Values.Sum());
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyTheOldScriptsGiveTheStrikeAnAttackBonus(bool classic)
    {
        var (f, pc, w, rules) = Setup(3, classic); using var _f = f;
        var foe = Foe(w, pc);
        var axe = Wield(w, pc, AlagharRules.Battleaxe);
        int str = CreatureRules.AbilityModifier(w, pc, NwRules.AbilityStr);
        Assert.Equal(classic ? str + 1 : 0, AlagharRules.StrikeAttack(Attack(rules, pc, foe, axe, AlagharRules.FeatStrike)));
        Assert.Equal(0, AlagharRules.StrikeAttack(Attack(rules, pc, foe, axe)));
    }

    [DataFact]
    public void TheStrikeWithoutABattleaxeGivesTheUseBack()
    {
        var (f, pc, w, _) = Setup(3); using var _f = f;
        pc.Feats.Add(AlagharRules.FeatStrike);
        Wield(w, pc, Longsword);
        Assert.True(AlagharRules.Refused(w, pc, AlagharRules.FeatStrike));
        Wield(w, pc, AlagharRules.Battleaxe);
        Assert.False(AlagharRules.Refused(w, pc, AlagharRules.FeatStrike));
        Assert.False(AlagharRules.Refused(w, pc, AlagharRules.FeatSilverbeard));
    }
}
