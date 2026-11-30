using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// 神能（Divine Power，spells.2da 第 42 行）。
///
/// 原版无冬的 <c>NW_S0_DivPower</c> 只给命中加值、每施法者等级 1 点临时 HP，并把力量抬到 18，
/// **不增加攻击次数**（脚本作者自己留了注释：number of attacks was not increased）。
/// D&amp;D 3.5 的《神能》是「基本攻击加值变成等于人物等级（这也许可使你进行多次攻击）」，
/// 所以 3.5 下中等等级的牧师会多出攻击。开关是 <see cref="World.PnpDivinePower"/>，默认关（= 原版口径）。
///
/// 引擎自己算这个次数，并且不认 PRC8 脚本塞进来的那一份：
/// <c>prc_bab_caller</c> 走 <c>SetBaseAttackBonus</c>（→ BaseAttackOverride），
/// Bioware 版则走 <c>EffectModifyAttacks</c>。两者都不能把引擎的判断顶掉。
/// </summary>
public class DivinePowerTests
{
    const int Cleric = 2;
    const int DivinePower = 42;

    static World Make()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("divine power");
        src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    AttackBonusTable SpellCaster MemorizesSpells SpellGainTable SpellcastingAbil SpellTableColumn
0   **** **** **** **** **** ****
1   **** **** **** **** **** ****
2   cls_atk_clr 1 1 **** WIS Cleric
"""));
        // 牧师职业的 BAB 表：row n-1 = 第 n 级
        var attack = new StringBuilder("2DA V2.0\n\n    BAB\n");
        for (int level = 1; level <= 20; level++) attack.Append(level - 1).Append("   ").Append(level * 3 / 4).Append('\n');
        src.Set(ResKey.Of("cls_atk_clr", ResType.TwoDA), Encoding.UTF8.GetBytes(attack.ToString()));
        rm.Add(src);
        return new World(rm);
    }

    static Creature Caster(World w, int level = 11)
    {
        var c = new Creature();
        c.Classes.Add(new CreatureClass { Class = Cleric, Level = level });
        CreatureRules.EnsureInit(w, c);
        return c;
    }

    /// <summary>神能挂在身上的标记：脚本贴的效果都带法术 id（引擎在施法上下文里写进 Effect.SpellId）。</summary>
    static Effect DivinePowerEffect()
    {
        var e = new Effect { Type = CombatK.EffectAttackIncrease, SpellId = DivinePower };
        return e;
    }

    [Fact]
    public void ClassicModeKeepsTheVanillaAttackCount()
    {
        var w = Make();
        var c = Caster(w);
        Assert.Equal(8, CreatureRules.BaseAttackBonus(w, c));      // 11 级牧师 BAB 8
        Assert.Equal(2, CreatureRules.AttacksPerRound(w, c));      // 8 → 两次
        c.Effects.Add(DivinePowerEffect());
        // 原版神能不加攻击次数：命中 / 临时 HP 由脚本给，次数一点不动
        Assert.Equal(2, CreatureRules.AttacksPerRound(w, c));
    }

    [Fact]
    public void PnpModeCountsAttacksFromTheCharacterLevel()
    {
        var w = Make();
        w.PnpDivinePower = true;
        var c = Caster(w);
        Assert.Equal(2, CreatureRules.AttacksPerRound(w, c));
        c.Effects.Add(DivinePowerEffect());
        // BAB 变成 11 → 1 + (11-1)/5 = 3
        Assert.Equal(3, CreatureRules.AttacksPerRound(w, c));
        Assert.Equal(3, CreatureRules.AttacksPerRound(w, c, checkOverride: false));
        c.Effects.Clear();
        Assert.Equal(2, CreatureRules.AttacksPerRound(w, c));
    }

    [Fact]
    public void ClassicModeIgnoresTheAttackCountPrcWroteIntoTheBaseAttackBonus()
    {
        var w = Make();
        var c = Caster(w);
        // PRC8 的路线：NW_S0_DivPower → 记 AttackCount_DivinePower → prc_bab_caller → SetBaseAttackBonus(次数)
        c.Locals.Ints["AttackCount_DivinePower"] = 3;
        c.BaseAttackOverride = 3;
        c.Effects.Add(DivinePowerEffect());
        // 经典模式：这一份不认，回到本来的两次
        Assert.Equal(2, CreatureRules.AttacksPerRound(w, c));
        // 覆盖值是别的来源给的更大的数（例如同时生效的 Tenser's）时照用
        c.BaseAttackOverride = 4;
        Assert.Equal(4, CreatureRules.AttacksPerRound(w, c));
        // 神能结束（PRC 自己会清掉那两个标记）之后，覆盖值恢复生效
        c.Locals.Ints.Remove("AttackCount_DivinePower");
        c.Effects.Clear();
        c.BaseAttackOverride = 3;
        Assert.Equal(3, CreatureRules.AttacksPerRound(w, c));
    }

    [Fact]
    public void PnpModeDoesNotDoubleCountThePrcBonusAttacks()
    {
        var w = Make();
        w.PnpDivinePower = true;
        var c = Caster(w);
        var rules = new CreatureCombatRules(w);
        Assert.Equal(2, rules.PlanRound(c).Count);
        // PRC 的 Bioware 版：EffectModifyAttacks(+1)，带法术 id 42 → 引擎不重复计
        var prc = new Effect { Type = CombatK.EffectModifyAttacks, SpellId = DivinePower };
        prc.Ints[0] = 1;
        c.Effects.Add(prc);
        Assert.Equal(3, rules.PlanRound(c).Count);
        // 别的来源（没有法术 id）的额外攻击照常算
        var other = new Effect { Type = CombatK.EffectModifyAttacks };
        other.Ints[0] = 1;
        c.Effects.Add(other);
        Assert.Equal(4, rules.PlanRound(c).Count);
    }

    [Fact]
    public void ClassicModeDropsThePrcBonusAttacksAsWell()
    {
        var w = Make();
        var c = Caster(w);
        var rules = new CreatureCombatRules(w);
        var prc = new Effect { Type = CombatK.EffectModifyAttacks, SpellId = DivinePower };
        prc.Ints[0] = 1;
        c.Effects.Add(prc);
        Assert.Equal(2, rules.PlanRound(c).Count);   // 原版神能没有这一条
    }
}
