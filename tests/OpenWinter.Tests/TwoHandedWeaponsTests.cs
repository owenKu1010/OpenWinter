using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// PRC8 的 baseitems.2da 为了绕开握剑动画的 bug，把巨剑 / 巨斧 / 重连枷 / 三叉戟的 WeaponSize 拍平成 3、
/// WeaponWield 留空。TwoHandedWeapons 按原版清单兜底（表里明确写了 WeaponWield 的以表为准）；
/// 猴爪（Monkey Grip）只把这类「太大才双手」的武器改成单手握持，长杆 / 双头 / 弓弩不受影响。
/// </summary>
public class TwoHandedWeaponsTests
{
    const int Greatsword = 13, Greataxe = 18, HeavyFlail = 35, Trident = 95;
    const int Longsword = 1, Halberd = 10, TwoBladed = 12;

    /// <summary>PRC8 那张被拍平的表（greatswordOneHanded 用来模拟模块明确改成单手的情况）。</summary>
    static ResMan Make(bool greatswordOneHanded = false)
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("two-handed");
        src.Set(ResKey.Of("baseitems", ResType.TwoDA), Encoding.UTF8.GetBytes($"""
2DA V2.0

    label EquipableSlots WeaponWield WeaponType WeaponSize RangedWeapon
0   **** 0x0 **** 0 0 ****
1   longsword 0x10 **** 3 3 ****
10  halberd 0x10 4 4 3 ****
12  twobladedsword 0x10 8 3 4 ****
13  greatsword 0x10 {(greatswordOneHanded ? "1" : "****")} 3 3 ****
18  greataxe 0x10 **** 3 3 ****
35  heavyflail 0x10 **** 2 3 ****
95  trident 0x10 **** 1 3 ****
213 zh_hookedhammer 0x10 8 5 3 ****
"""));
        SparseRows.Densify(src);
        rm.Add(src);
        return rm;
    }

    static TwoDA Items(ResMan rm) => rm.TwoDA("baseitems");

    [Fact]
    public void PrcFlattenedTwoHandersKeepTheirOriginalRule()
    {
        var items = Items(Make());
        foreach (int id in new[] { Greatsword, Greataxe, HeavyFlail, Trident })
            Assert.True(TwoHandedWeapons.NeedsBothHands(items, id, 3));
        Assert.False(TwoHandedWeapons.NeedsBothHands(items, Longsword, 3));
        Assert.True(TwoHandedWeapons.NeedsBothHands(items, Halberd, 3));
        Assert.True(TwoHandedWeapons.NeedsBothHands(items, TwoBladed, 3));
    }

    /// <summary>勾式战锤的 WeaponSize 是 3：小型侏儒装得上；双头武器（WeaponWield 8）不论体型都要两只手。</summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    [InlineData(5, true)]
    public void ASizeThreeDoubleWeaponFitsSmallWieldersAndAlwaysNeedsBothHands(int size, bool fits)
    {
        const int HookedHammer = 213;
        var rm = Make();
        Assert.Equal(fits, new ItemRules(new World(rm)).FitsWielder(HookedHammer, size));
        Assert.Equal(size >= 3, new ItemRules(new World(rm)).FitsWielder(TwoBladed, size));   // size 4, as the hammer had
        Assert.True(TwoHandedWeapons.NeedsBothHands(Items(rm), HookedHammer, size));
        Assert.True(TwoHandedWeapons.NeedsBothHands(Items(rm), HookedHammer, size, monkeyGrip: true));
    }

    [Fact]
    public void FlattenedTwoHandersAreOneHandedForALargeCreature()
    {
        // 3.5：巨剑是中型的双手武器，大型生物拿是单手；小型照样双手（原版 WeaponSize 4 的结果）。
        var items = Items(Make());
        foreach (int id in new[] { Greatsword, Greataxe, HeavyFlail, Trident })
        {
            Assert.False(TwoHandedWeapons.NeedsBothHands(items, id, 4));
            Assert.True(TwoHandedWeapons.NeedsBothHands(items, id, 2));
        }
        Assert.True(TwoHandedWeapons.NeedsBothHands(items, Halberd, 4));
    }

    [Fact]
    public void ExplicitWeaponWieldWinsOverTheStockFallback()
    {
        var items = Items(Make(greatswordOneHanded: true));
        Assert.False(TwoHandedWeapons.NeedsBothHands(items, Greatsword, 3));
    }

    [Fact]
    public void MonkeyGripTurnsOnlyTheOversizedKindOneHanded()
    {
        var items = Items(Make());
        Assert.True(TwoHandedWeapons.MonkeyGripMakesItOneHanded(items, Greatsword, 3));
        Assert.True(TwoHandedWeapons.MonkeyGripMakesItOneHanded(items, Greataxe, 3));
        Assert.False(TwoHandedWeapons.MonkeyGripMakesItOneHanded(items, Halberd, 3));
        Assert.False(TwoHandedWeapons.MonkeyGripMakesItOneHanded(items, TwoBladed, 3));
        Assert.False(TwoHandedWeapons.MonkeyGripMakesItOneHanded(items, Longsword, 3));
    }

    [Fact]
    public void StanceShowsTheGripAndMonkeyGripChangesIt()
    {
        var items = Items(Make());
        Assert.Equal("2h", WeaponStances.For(items, 3, Greatsword, -1).Prefix);
        Assert.Equal("2hreadyr", WeaponStances.For(items, 3, Greatsword, -1).Ready);
        var grip = WeaponStances.For(items, 3, Greatsword, -1, monkeyGrip: true);
        Assert.Equal("1h", grip.Prefix);
        Assert.Equal("1hreadyr", grip.Ready);
        Assert.Equal("pl", WeaponStances.For(items, 3, Halberd, -1, monkeyGrip: true).Prefix);
        Assert.Equal("1h", WeaponStances.For(items, 3, Longsword, -1).Prefix);
    }

    [Fact]
    public void PowerAttackHudAndEquipRulesCountTheFlattenedGreatswordAsTwoHanded()
    {
        var w = new World(Make());
        var c = new Creature { Overrides = new CreatureOverrides { BaseAttackBonus = 30 }, Size = 3 };
        c.Abilities[0] = 18;
        w.Register(c);
        c.Equipment[EquipSlot.RightHand] = new Item { BaseItem = Greatsword };
        RulesToggles.SetPowerAttackStep(c, 5);
        Assert.Equal((5, 10, true), RulesToggles.Info(w, c));
        Assert.True(new ItemRules(w).IsTwoHanded(Greatsword, c));
        Assert.False(new ItemRules(w).IsTwoHanded(Longsword, c));
    }

    [Fact]
    public void MonkeyGripIsOneHandedOnlyWithSomethingInTheOffHand()
    {
        var rm = Make();
        var feats = new MemorySource("feats");
        feats.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    LABEL FEAT SUCCESSOR USESPERDAY
0   **** **** **** ****
5197 MonkeyGrip 16836433 **** ****
"""));
        SparseRows.Densify(feats);
        rm.Add(feats);
        var w = new World(rm);
        var c = new Creature { Overrides = new CreatureOverrides { BaseAttackBonus = 30 }, Size = 3 };
        c.Abilities[0] = 18;
        w.Register(c);
        c.Equipment[EquipSlot.RightHand] = new Item { BaseItem = Greatsword };
        var items = w.Resources.TwoDA("baseitems");
        RulesToggles.SetPowerAttackStep(c, 5);
        var rules = new CreatureCombatRules(w);
        var target = new Creature();
        var ctx = new AttackContext { World = w, Attacker = c, Target = target, Dice = new FixedDice(), Weapon = c.Equipment[EquipSlot.RightHand] };

        Assert.False(TwoHandedWeapons.HasMonkeyGrip(w, c));
        Assert.True(TwoHandedWeapons.NeedsBothHands(items, Greatsword, 3));
        Assert.Equal((5, 10, true), RulesToggles.Info(w, c));
        Assert.True(new ItemRules(w).IsTwoHanded(Greatsword, c));
        int withoutFeat = rules.FeatAttackBonus(ctx, rules.Stats(ctx.Weapon));

        c.Feats.Add(5197);
        Assert.True(TwoHandedWeapons.HasMonkeyGrip(w, c));
        // 副手空着：照常双手（猛力 +2N），没有 -2；装备规则上不占副手
        Assert.False(TwoHandedWeapons.UsesMonkeyGrip(w, c));
        Assert.Equal((5, 10, true), RulesToggles.Info(w, c));
        Assert.Equal(withoutFeat, rules.FeatAttackBonus(ctx, rules.Stats(ctx.Weapon)));
        Assert.False(new ItemRules(w).IsTwoHanded(Greatsword, c));

        // 副手拿着东西：单手，猛力 +N
        c.Equipment[EquipSlot.LeftHand] = new Item { BaseItem = Longsword };
        Assert.True(TwoHandedWeapons.UsesMonkeyGrip(w, c));
        Assert.False(TwoHandedWeapons.NeedsBothHands(items, Greatsword, 3, monkeyGrip: true));
        Assert.Equal((5, 5, false), RulesToggles.Info(w, c));
        Assert.False(new ItemRules(w).IsTwoHanded(Greatsword, c));
        // 攻击 -2
        Assert.Equal(withoutFeat - 2, rules.FeatAttackBonus(ctx, rules.Stats(ctx.Weapon)));
        // 长杆仍双手，不受猴爪影响
        c.Equipment[EquipSlot.RightHand] = new Item { BaseItem = Halberd };
        Assert.True(new ItemRules(w).IsTwoHanded(Halberd, c));
    }

    [Fact]
    public void MonkeyGripFeatIsFoundByLabel()
    {
        var rm = Make();
        var src = new MemorySource("feats");
        src.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    LABEL FEAT SUCCESSOR USESPERDAY
0   **** **** **** ****
5197 MonkeyGrip 16836433 **** ****
"""));
        SparseRows.Densify(src);
        rm.Add(src);
        Assert.Equal(5197, TwoHandedWeapons.MonkeyGripFeat(new World(rm)));
        Assert.Equal(-1, TwoHandedWeapons.MonkeyGripFeat(new World(Make())));
    }

    sealed class FixedDice : IDice
    {
        public int Roll(int sides) => sides <= 1 ? 1 : sides;
    }
}
