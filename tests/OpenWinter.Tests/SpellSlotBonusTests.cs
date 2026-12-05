using System.Text;
using System.Text.Json;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// 法术位上「多出来的位是从哪个属性来的」：<c>SpellSlotBreakdown</c> 必须与 <c>SpellSlots</c> 求和一致，
/// payload 的 <c>slotBonus</c> 逐环对上（高施法属性给的那部分单独一栏）。
/// </summary>
public class SpellSlotBonusTests
{
    const int Wizard = 10;

    static World Make()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("spell slot bonus");
        src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Name Label AttackBonusTable SpellCaster Arcane MemorizesSpells SpellGainTable SpellcastingAbil SpellTableColumn SpellKnownTable CanCastSpontaneously ArcCastProg
0   -1 0 **** **** **** **** **** **** **** **** **** ****
10  -1 Wizard cls_atk_wiz 1 1 1 cls_spgn_wiz INT Wiz_Sorc **** 0 1111
"""));
        var bab = new StringBuilder("2DA V2.0\n\n    BAB\n");
        for (int level = 1; level <= 20; level++) bab.Append(level - 1).Append("   ").Append(level).Append('\n');
        src.Set(ResKey.Of("cls_atk_wiz", ResType.TwoDA), Encoding.UTF8.GetBytes(bab.ToString()));
        // 3 级法师：0 环 3 个、1 环 2 个、2 环 1 个
        src.Set(ResKey.Of("cls_spgn_wiz", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    SpellLevel0 SpellLevel1 SpellLevel2 SpellLevel3\n0   3 1 0 0\n1   3 2 0 0\n2   3 2 1 0\n"));
        src.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    Label Name Innate School Wiz_Sorc\n0   **** **** 0 **** ****\n"));
        SparseRows.Densify(src);
        rm.Add(src);
        return new World(rm);
    }

    static Creature Make(World w, int intScore)
    {
        var c = new Creature();
        c.Abilities[NwRules.AbilityInt] = intScore;
        c.Classes.Add(new CreatureClass { Class = Wizard, Level = 3 });
        CreatureRules.EnsureInit(w, c);
        return c;
    }

    [Fact]
    public void BreakdownAddsUpToSpellSlots()
    {
        var w = Make();
        var c = Make(w, 18);
        for (int level = 0; level <= 9; level++)
        {
            var b = CreatureRules.SpellSlotBreakdown(w, c, Wizard, level);
            Assert.Equal(CreatureRules.SpellSlots(w, c, Wizard, level), b.Total);
        }
    }

    [Fact]
    public void HighIntelligenceGivesExtraSlots()
    {
        var w = Make();
        var c = Make(w, 18);   // +4
        // 1 环：表 2 + 属性 1；2 环：表 1 + 属性 1
        var one = CreatureRules.SpellSlotBreakdown(w, c, Wizard, 1);
        Assert.Equal(2, one.Table);
        Assert.Equal(1, one.Ability);
        var two = CreatureRules.SpellSlotBreakdown(w, c, Wizard, 2);
        Assert.Equal(1, two.Table);
        Assert.Equal(1, two.Ability);
    }

    [Fact]
    public void PayloadCarriesTheAbilityAndItsExtraSlots()
    {
        var w = Make();
        var c = Make(w, 18);
        var book = JsonSerializer.SerializeToElement(SpellbookRequests.Describe(w, c));
        var cls = book.GetProperty("classes").EnumerateArray().First();
        var bonus = cls.GetProperty("slotBonus");
        Assert.Equal("INT", bonus.GetProperty("ability").GetString());
        Assert.Equal(18, bonus.GetProperty("score").GetInt32());
        Assert.Equal(4, bonus.GetProperty("mod").GetInt32());
        var levels = bonus.GetProperty("levels").EnumerateArray().ToList();
        // 引擎的口径：高属性给的额外位会把「表里写着 0」的环也顶起来（INT 18 的 3 级法师因而有 1 个 3 环位），
        // 所以这里只钉「有 1 环、2 环，且每一行的属性那部分大于 0」。
        Assert.Contains(levels, l => l.GetProperty("level").GetInt32() == 1);
        Assert.Contains(levels, l => l.GetProperty("level").GetInt32() == 2);
        Assert.All(levels, l => Assert.True(l.GetProperty("ability").GetInt32() > 0));
    }
}
