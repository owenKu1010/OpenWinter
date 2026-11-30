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
/// 法术书里「施法属性」标签的悬浮提示列出法术豁免 DC 的公式（payload 的 <c>spellDc</c>）。
/// 钉住：基础 10、施法属性调整值、学派专攻逐学派、全局修正。
/// </summary>
public class SpellDcFormulaTests
{
    const int Wizard = 10;
    const int FeatSpellFocusEvocation = 168, FeatGreaterSpellFocusEvocation = 396;

    static World Make()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("spell dc formula");
        src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Name Label AttackBonusTable SpellCaster Arcane MemorizesSpells SpellGainTable SpellcastingAbil SpellTableColumn SpellKnownTable CanCastSpontaneously ArcCastProg
0   -1 0 **** **** **** **** **** **** **** **** **** ****
10  -1 Wizard cls_atk_wiz 1 1 1 cls_spgn_wiz INT Wiz_Sorc **** 0 1111
"""));
        var bab = new StringBuilder("2DA V2.0\n\n    BAB\n");
        for (int level = 1; level <= 20; level++) bab.Append(level - 1).Append("   ").Append(level).Append('\n');
        src.Set(ResKey.Of("cls_atk_wiz", ResType.TwoDA), Encoding.UTF8.GetBytes(bab.ToString()));
        src.Set(ResKey.Of("cls_spgn_wiz", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    SpellLevel0 SpellLevel1 SpellLevel2 SpellLevel3\n0   3 1 0 0\n1   3 2 0 0\n2   3 2 1 0\n3   3 3 2 1\n"));
        src.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    Label Name Innate School Wiz_Sorc\n0   **** **** 0 **** ****\n1   Magic Missile 魔法飞弹 0 V 1\n"));
        src.Set(ResKey.Of("schools", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    Label Name\n0   General 0\n1   Abjuration 1\n2   Conjuration 2\n3   Divination 3\n4   Enchantment 4\n5   Evocation 5\n6   Illusion 6\n7   Necromancy 7\n8   Transmutation 8\n"));
        src.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    Label FEAT\n168 SpellFocusEvocation 24\n396 GreaterSpellFocusEvocation 25\n"));
        rm.Add(src);
        return new World(rm);
    }

    static Creature Make(World w, params int[] feats)
    {
        var c = new Creature();
        c.Abilities[NwRules.AbilityInt] = 16;
        c.Classes.Add(new CreatureClass { Class = Wizard, Level = 3 });
        foreach (int f in feats) c.Feats.Add(f);
        CreatureRules.EnsureInit(w, c);
        return c;
    }

    static JsonElement SpellDc(World w, Creature c)
    {
        var book = JsonSerializer.SerializeToElement(SpellbookRequests.Describe(w, c));
        return book.GetProperty("classes").EnumerateArray().First().GetProperty("spellDc");
    }

    [Fact]
    public void BaseAndAbilityModifier()
    {
        var w = Make();
        var dc = SpellDc(w, Make(w));
        Assert.Equal(10, dc.GetProperty("baseDc").GetInt32());
        Assert.Equal("INT", dc.GetProperty("ability").GetString());
        Assert.Equal(3, dc.GetProperty("abilityMod").GetInt32());     // INT 16 → +3
        Assert.Empty(dc.GetProperty("focus").EnumerateArray());
    }

    [Fact]
    public void SchoolFocusIsListedPerSchool()
    {
        var w = Make();
        var dc = SpellDc(w, Make(w, FeatSpellFocusEvocation));
        var focus = dc.GetProperty("focus").EnumerateArray().ToList();
        var line = Assert.Single(focus);
        Assert.Equal(2, line.GetProperty("amount").GetInt32());                       // 法术专攻 +2
        Assert.Equal(JsonValueKind.String, line.GetProperty("school").ValueKind);     // 学派名（TLK，这里没有 TLK 所以是空串）
    }
}
