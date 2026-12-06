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

/// <summary>Request 480: an item with xWeaponType fights with the figures of its fork_weapons.2da row (tabletop rules only).</summary>
public class ForkWeaponCombatTests
{
    const int Longsword = 1, TwoBladed = 12, Dart = 31;

    // Longsword is 1d8, 19-20 x2, slashing in baseitems; the rows below say otherwise.
    const string Weapons = """
2DA V2.0

   Label Name Borrow Prof Hands DmgS DmgM CritRange CritMult RangeFt WeightTenths Cost Type Special Source Note
0 hammer_like 錘 1 Martial OneHanded 1d6 2d4 18 3 0 40 10 B **** t ****
1 blank 空白 1 **** **** **** **** **** **** **** **** **** **** **** **** ****
2 thrower 擲具 31 Simple Ranged 1d3 1d4 20 2 30 10 1 P **** t ****
3 double_blade 雙刃 12 Martial Double 1d4/1d4 1d6/1d4 19 2/3 0 100 10 S/P **** t ****
4 either_edge 刃或尖 1 Martial OneHanded 1d4 1d6 20 2 0 30 10 P/S **** t ****
5 flat 一點 1 Simple OneHanded 1 1 20 2 0 30 10 B **** t ****
6 spade 鏟 12 Martial TwoHanded 1d6/1d6 1d8/1d8 20 2/3 0 100 10 B/S **** t ****
7 club_blade 棍刃 1 Martial OneHanded 1d4 1d6 20 2 0 30 10 B/S **** t ****
8 hook_like 鉤劍 1 Exotic OneHanded 1d4或1d6 1d6或1d8 20 2 0 40 10 P/S或S **** t ****
9 pole_like 戟 1 Exotic TwoHanded 1d10 2d6 20 3 0 150 10 P或S **** t ****
""";

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, CreatureCombatRules Rules) Setup(bool classic = false)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Smith");
        var w = f.Server.World;
        var source = new MemorySource("fork weapons 480");
        source.Set(ResKey.Of(ForkWeaponKind.Table, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(Weapons));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        if (classic) w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        var rules = (CreatureCombatRules)typeof(CombatSystem).GetProperty("Creature", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w.System<CombatSystem>())!;
        return (f, session.Creature!, w, rules);
    }

    sealed class Mid : IDice { public int Roll(int sides) => (sides + 1) / 2; }

    static AttackContext Ctx(World w, Creature pc, Item? weapon, bool off = false) =>
        new() { World = w, Attacker = pc, Target = pc, Dice = new Mid(), Weapon = weapon, OffHand = off };

    static Item Weapon(World w, int baseItem, string? kind)
    {
        var template = new GffStruct().SetInt("BaseItem", baseItem);
        if (kind != null) template.SetString(ForkWeaponKind.KindField, kind);
        var item = w.Items.FromTemplate(template);
        w.Register(item);
        return item;
    }

    static (int, int) Dice(World w, CreatureCombatRules rules, Creature pc, Item weapon, bool off = false)
    {
        var a = Ctx(w, pc, weapon, off);
        return rules.WeaponDiceOf(a, ForkWeaponEnds.Of(a, rules.Stats(weapon)));
    }

    [DataFact]
    public void TheDamageDiceAreTheTablesAndSmallerWieldersGetTheSmallColumn()
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        var weapon = Weapon(w, Longsword, "hammer_like");
        pc.Size = 3;
        Assert.Equal((2, 4), Dice(w, rules, pc, weapon));
        pc.Size = 2;
        Assert.Equal((1, 6), Dice(w, rules, pc, weapon));
        Assert.Equal((1, 1), Dice(w, rules, pc, Weapon(w, Longsword, "flat")));          // a flat 1
    }

    [DataFact]
    public void TheCriticalRangeAndMultiplierAreTheTablesAndImprovedCriticalDoublesTheTablesRange()
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        var weapon = Weapon(w, Longsword, "hammer_like");
        pc.Equipment[EquipSlot.RightHand] = weapon;
        Assert.Equal((18, 3), rules.Critical(Ctx(w, pc, weapon)));                        // 18-20, x3
        int improved = w.Resources.TwoDA("baseitems").GetInt(Longsword, "WeaponImprovedCriticalFeat");
        pc.Feats.Add(improved);                                                         // the feat of the borrowed base item
        Assert.Equal((15, 3), rules.Critical(Ctx(w, pc, weapon)));                        // a three-number range doubles to six
    }

    [DataFact]
    public void TheRangeIncrementIsTheTablesAndTheTypeIsTheTables()
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        var dart = Weapon(w, Dart, "thrower");
        Assert.Equal(30 * 0.3048f, ForkWeaponRange.Increment(w, pc, dart), 3);
        Assert.Equal(CombatK.DamageBludgeoning, CreatureCombatRules.WeaponDamageBits(rules.Stats(Weapon(w, Longsword, "hammer_like"))));
        Assert.Equal(CombatK.DamagePiercing, CreatureCombatRules.WeaponDamageBits(rules.Stats(dart)));
        Assert.Equal(CombatK.DamagePiercing | CombatK.DamageSlashing, CreatureCombatRules.WeaponDamageBits(rules.Stats(Weapon(w, Longsword, "either_edge"))));
        Assert.Equal(CombatK.DamageBludgeoning | CombatK.DamageSlashing, CreatureCombatRules.WeaponDamageBits(rules.Stats(Weapon(w, Longsword, "club_blade"))));
    }

    [DataFact]
    public void ACellThatIsAsterisksLeavesTheBorrowedBaseItemToAnswer()
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        var plain = Weapon(w, Longsword, null);
        var blank = Weapon(w, Longsword, "blank");
        pc.Equipment[EquipSlot.RightHand] = blank;
        Assert.Equal(Dice(w, rules, pc, plain), Dice(w, rules, pc, blank));
        Assert.Equal(rules.Critical(Ctx(w, pc, plain)), rules.Critical(Ctx(w, pc, blank)));
        Assert.Equal(CreatureCombatRules.WeaponDamageBits(rules.Stats(plain)), CreatureCombatRules.WeaponDamageBits(rules.Stats(blank)));
        Assert.Equal(ForkWeaponRange.Increment(w, pc, plain), ForkWeaponRange.Increment(w, pc, blank));
    }

    [DataFact]
    public void TheClassicRulesAndAnItemWithoutAKindAreAsBaseItems()
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        var plain = Weapon(w, Longsword, null);
        pc.Equipment[EquipSlot.RightHand] = plain;
        Assert.Equal((1, 8), Dice(w, rules, pc, plain));
        Assert.Equal((19, 2), rules.Critical(Ctx(w, pc, plain)));
        Assert.Equal(CombatK.DamageSlashing, CreatureCombatRules.WeaponDamageBits(rules.Stats(plain)));

        var (f2, pc2, w2, rules2) = Setup(classic: true); using var _2 = f2;
        var hammer = Weapon(w2, Longsword, "hammer_like");
        pc2.Equipment[EquipSlot.RightHand] = hammer;
        Assert.Equal((1, 8), Dice(w2, rules2, pc2, hammer));
        Assert.Equal((19, 2), rules2.Critical(Ctx(w2, pc2, hammer)));
        Assert.Equal(CombatK.DamageSlashing, CreatureCombatRules.WeaponDamageBits(rules2.Stats(hammer)));
        Assert.Equal(0f, ForkWeaponRange.Increment(w2, pc2, Weapon(w2, Dart, "thrower")));
    }

    [DataFact]
    public void ADoubleWeaponWithTwoFiguresUsesOneForEachEndAndOneFigureServesBoth()
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        var blade = Weapon(w, TwoBladed, "double_blade");
        pc.Size = 3;
        pc.Equipment[EquipSlot.RightHand] = blade;
        Assert.Equal((1, 6), Dice(w, rules, pc, blade));
        Assert.Equal((1, 4), Dice(w, rules, pc, blade, off: true));
        Assert.Equal((19, 2), rules.Critical(Ctx(w, pc, blade)));
        Assert.Equal((19, 3), rules.Critical(Ctx(w, pc, blade, off: true)));
        Assert.Equal(CombatK.DamageSlashing, CreatureCombatRules.WeaponDamageBits(ForkWeaponEnds.Of(Ctx(w, pc, blade), rules.Stats(blade))));
        Assert.Equal(CombatK.DamagePiercing, CreatureCombatRules.WeaponDamageBits(ForkWeaponEnds.Of(Ctx(w, pc, blade, off: true), rules.Stats(blade))));
        // Both ends as 1d8/1d8 and x2/x3: each end its own multiplier and its own damage type (B, S).
        var spade = Weapon(w, TwoBladed, "spade");
        Assert.Equal((1, 8), Dice(w, rules, pc, spade));
        Assert.Equal((1, 8), Dice(w, rules, pc, spade, off: true));
        Assert.Equal((20, 2), rules.Critical(Ctx(w, pc, spade)));
        Assert.Equal((20, 3), rules.Critical(Ctx(w, pc, spade, off: true)));
        Assert.Equal(CombatK.DamageBludgeoning, CreatureCombatRules.WeaponDamageBits(ForkWeaponEnds.Of(Ctx(w, pc, spade), rules.Stats(spade))));
        Assert.Equal(CombatK.DamageSlashing, CreatureCombatRules.WeaponDamageBits(ForkWeaponEnds.Of(Ctx(w, pc, spade, off: true), rules.Stats(spade))));
    }

    [DataFact]
    public void ALethalWeaponMadeToDealNonlethalDamageTakesMinusFourToHitAndOnlyUnderTheTabletopRules()
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        var sword = Weapon(w, Longsword, null);
        pc.Equipment[EquipSlot.RightHand] = sword;
        int plain = rules.SituationAttackModifier(Ctx(w, pc, sword));
        sword.Locals.Ints[CombatSystem.NonlethalWeaponLocal] = 1;
        Assert.Equal(plain - 4, rules.SituationAttackModifier(Ctx(w, pc, sword)));
        sword.Locals.Ints[CombatSystem.NonlethalWeaponLocal] = 0;
        Assert.Equal(plain, rules.SituationAttackModifier(Ctx(w, pc, sword)));

        var (f2, pc2, w2, rules2) = Setup(classic: true); using var _2 = f2;
        var sword2 = Weapon(w2, Longsword, null);
        pc2.Equipment[EquipSlot.RightHand] = sword2;
        int classicPlain = rules2.SituationAttackModifier(Ctx(w2, pc2, sword2));
        sword2.Locals.Ints[CombatSystem.NonlethalWeaponLocal] = 1;
        Assert.Equal(classicPlain, rules2.SituationAttackModifier(Ctx(w2, pc2, sword2)));          // classic: no penalty
    }

    [DataFact]
    public void AWeaponWithNonlethalInTheUseTableIsNonlethalByNatureAndOnlyUnderTheTabletopRules()
    {
        const string Use = """
2DA V2.0

   Label BaseItem Trip Disarm Drop TwoHand Nonlethal
0 sap 1 0 0 0 0 1
""";
        foreach (bool classic in new[] { false, true })
        {
            var (f, pc, w, _) = Setup(classic); using var _f = f;
            var source = new MemorySource("fork weaponuse nonlethal");
            source.Set(ResKey.Of("fork_weaponuse", ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(Use));
            w.Resources.AddFirst(source);
            w.Resources.ClearCaches();
            Assert.Equal(!classic, ForkWeapons.Nonlethal(w, Weapon(w, 1, null)));
            Assert.False(ForkWeapons.Nonlethal(w, Weapon(w, Dart, null)));   // no row
            Assert.False(ForkWeapons.Nonlethal(w, null));
        }
    }

    [DataFact]
    public void AnOrCellIsTheWieldersChoiceAndTheItemIntPicksItAndTheLastIsTheDefault()
    {
        var (f, pc, w, rules) = Setup(); using var _ = f;
        pc.Size = 3;
        var hook = Weapon(w, Longsword, "hook_like");
        Assert.Equal((1, 8), Dice(w, rules, pc, hook));                                              // unset: the last, the blade
        Assert.Equal(CombatK.DamageSlashing, CreatureCombatRules.WeaponDamageBits(rules.Stats(hook)));
        hook.Locals.Ints[ForkWeaponStats.ModeLocal] = 0;                                              // the hook tip: the lower figure, piercing and slashing
        Assert.Equal((1, 6), Dice(w, rules, pc, hook));
        Assert.Equal(CombatK.DamagePiercing | CombatK.DamageSlashing, CreatureCombatRules.WeaponDamageBits(rules.Stats(hook)));
        pc.Size = 2;
        Assert.Equal((1, 4), Dice(w, rules, pc, hook));
        var pole = Weapon(w, Longsword, "pole_like");
        Assert.Equal(CombatK.DamageSlashing, CreatureCombatRules.WeaponDamageBits(rules.Stats(pole)));   // P or S: one, not both
        pole.Locals.Ints[ForkWeaponStats.ModeLocal] = 0;
        Assert.Equal(CombatK.DamagePiercing, CreatureCombatRules.WeaponDamageBits(rules.Stats(pole)));
    }
}
