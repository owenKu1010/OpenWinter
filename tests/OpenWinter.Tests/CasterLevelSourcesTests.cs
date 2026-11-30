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
/// 法术书里「施法者等级 N」的悬浮提示把 N 拆成来源明细（<c>casterLevelSources</c>）。
/// 这里钉住两条：明细求和 == 等级本身；本职/进阶职业按 ArcCastProg 表的贡献对得上。
/// </summary>
public class CasterLevelSourcesTests
{
    const int Wizard = 10, Fighter = 4, Paladin = 6, Blade = 99;

    static World Make()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("caster level sources");
        src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Name Label AttackBonusTable SpellCaster Arcane MemorizesSpells SpellGainTable SpellcastingAbil SpellTableColumn SpellKnownTable CanCastSpontaneously ArcCastProg
0   -1 0 **** **** **** **** **** **** **** **** **** ****
4   -1 Fighter cls_atk_ftr 0 0 **** **** **** **** **** 0 ****
6   -1 Paladin cls_atk_pal 1 0 1 cls_spgn_pal WIS Paladin **** 0 0111
10  -1 Wizard cls_atk_wiz 1 1 1 cls_spgn_wiz INT Wiz_Sorc **** 0 1111
99  -1 Blade cls_atk_wiz 0 1 0 **** **** **** 0111 0 0111
"""));
        foreach (var table in new[] { "cls_atk_ftr", "cls_atk_pal", "cls_atk_wiz" })
        {
            var bab = new StringBuilder("2DA V2.0\n\n    BAB\n");
            for (int level = 1; level <= 20; level++) bab.Append(level - 1).Append("   ").Append(level).Append('\n');
            src.Set(ResKey.Of(table, ResType.TwoDA), Encoding.UTF8.GetBytes(bab.ToString()));
        }
        foreach (var table in new[] { "cls_spgn_pal", "cls_spgn_wiz" })
            src.Set(ResKey.Of(table, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    SpellLevel0 SpellLevel1 SpellLevel2 SpellLevel3\n0   3 1 0 0\n1   3 2 0 0\n2   3 2 1 0\n3   3 3 2 1\n"));
        src.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    Label Name Innate Cleric Wiz_Sorc \n0   **** **** 0 **** ****\n"));
        rm.Add(src);
        return new World(rm);
    }

    static Creature Make(World w, params (int Class, int Level)[] classes)
    {
        var c = new Creature();
        c.Abilities[NwRules.AbilityInt] = 16;
        c.Abilities[NwRules.AbilityWis] = 16;
        foreach (var (cls, level) in classes) c.Classes.Add(new CreatureClass { Class = cls, Level = level });
        CreatureRules.EnsureInit(w, c);
        return c;
    }

    [Fact]
    public void SourcesAddUpToTheCasterLevelTheEngineUses()
    {
        var w = Make();
        var c = Make(w, (Wizard, 3), (Blade, 2), (Fighter, 4));
        Assert.Equal(4, CreatureRules.CasterLevel(w, c, Wizard));
        var sources = CreatureRules.CasterLevelSources(w, c, Wizard);
        Assert.Equal(4, sources.Sum(x => x.Levels));
        Assert.Contains(sources, x => x.Levels == 3);   // the wizard's own levels
        Assert.Contains(sources, x => x.Levels == 1);   // one blade level advances arcane casting
    }

    [Fact]
    public void TheSpellbookPayloadBreaksTheLevelDownAndAddsUp()
    {
        var w = Make();
        var c = Make(w, (Wizard, 3), (Blade, 2), (Paladin, 4));
        var book = JsonSerializer.SerializeToElement(SpellbookRequests.Describe(w, c));
        foreach (var cls in book.GetProperty("classes").EnumerateArray())
        {
            int total = cls.GetProperty("casterLevel").GetInt32();
            int sum = cls.GetProperty("casterLevelSources").EnumerateArray().Sum(s => s.GetProperty("amount").GetInt32());
            Assert.Equal(total, sum);
        }
        // 半施法者：圣武士 4 级 → 直接给结果（圣武士 +2），不再显示「圣武士 +4 / 半施法者 -2」
        var paladin = book.GetProperty("classes").EnumerateArray().Single(x => x.GetProperty("class").GetInt32() == Paladin);
        Assert.Equal(2, paladin.GetProperty("casterLevel").GetInt32());
        var paladinLines = paladin.GetProperty("casterLevelSources").EnumerateArray().ToList();
        Assert.Single(paladinLines);
        Assert.Equal("class", paladinLines[0].GetProperty("kind").GetString());
        Assert.Equal(2, paladinLines[0].GetProperty("amount").GetInt32());
        Assert.Equal(Paladin, paladin.GetProperty("class").GetInt32());
    }
}
