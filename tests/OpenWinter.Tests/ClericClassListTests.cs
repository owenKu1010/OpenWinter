using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// 牧师/德鲁伊/圣武士这类「升环直接拿整张职业表」的准备型职业，不能被 PRC 的
/// cls_spell_*.2da 误判成法术书职业；否则 Preparable 会去读空的 KnownSpells，
/// 新环的整张表都拿不到。
/// </summary>
public class ClericClassListTests
{
    static World Make()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("cleric class list");
        src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    MemorizesSpells SpellbookRestricted SpellCaster SpellGainTable SpellcastingAbil SpellTableColumn SpellKnownTable CanCastSpontaneously
0   **** **** **** **** **** **** **** ****
1   **** **** **** **** **** **** **** ****
2   1 0 1 cls_spgn_clr WIS Cleric **** 1
"""));
        src.Set(ResKey.Of("cls_spgn_clr", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    SpellLevel0 SpellLevel1 SpellLevel2
0   3 2 1
1   3 2 1
2   3 2 1
"""));
        // 故意放一张与 classes.2da 的 CLS_SPGN_CLR 对应的 PRC 表；旧逻辑会因此把牧师当成法术书职业。
        // 表名必须是程序实际会找的 cls_spell_clr（不是 cls_spell_cler），列名要用 SpellID/RealSpellID
        // （ReadTable 不认 "Spell"），否则旧逻辑根本读不到这张表，测试不修也会通过。
        src.Set(ResKey.Of("cls_spell_clr", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Level SpellID RealSpellID
0   1 1 1
"""));
        src.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Label Name Cleric Wiz_Sorc Innate
0   0 **** 0 0 0
1   Bless 1 1 **** 1
2   Hold_Person 2 2 **** 2
"""));
        SparseRows.Densify(src);
        rm.Add(src);
        return new World(rm);
    }

    static Creature Cleric(World w)
    {
        var c = new Creature();
        c.Abilities[NwRules.AbilityWis] = 20;
        c.Classes.Add(new CreatureClass { Class = 2, Level = 3 });
        return c;
    }

    [Fact]
    public void ClericWithPrcClassTableStillGetsTheWholeClassList()
    {
        var w = Make();
        var c = Cleric(w);
        Assert.False(ProgressionRules.HasSpellbook(w, 2));
        Assert.Contains(1, SpellbookRequests.Preparable(w, c, 0, 1));
        Assert.Contains(2, SpellbookRequests.Preparable(w, c, 0, 2));
    }

    static World MakeBlackguard()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("blackguard class list");
        var classes = new StringBuilder("2DA V2.0\n\n    MemorizesSpells SpellbookRestricted SpellCaster SpellGainTable SpellcastingAbil SpellTableColumn SpellKnownTable CanCastSpontaneously\n");
        for (int i = 0; i <= 31; i++)
            classes.Append(i == 31
                ? "31 1 0 1 cls_spgn_blkgrd CHA Paladin **** 0\n"
                : $"{i} **** **** **** **** **** **** **** ****\n");
        src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes(classes.ToString()));
        src.Set(ResKey.Of("cls_spell_blkgrd", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Level SpellID RealSpellID
0   1 1 1
"""));
        src.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Label Paladin
1   Bless 1
"""));
        SparseRows.Densify(src);
        rm.Add(src);
        return new World(rm);
    }

    /// <summary>黑卫是原版行 31、不是 PRC8 来源，但也有 cls_spell_blkgrd，同样不能被当法术书。</summary>
    [Fact]
    public void BlackguardWithPrcClassTableIsNotASpellbookClass()
    {
        var w = MakeBlackguard();
        var c = new Creature();
        c.Classes.Add(new CreatureClass { Class = 31, Level = 3 });

        Assert.False(ProgressionRules.HasSpellbook(w, 31));
        Assert.Contains(1, SpellbookRequests.Preparable(w, c, 0, 1));
    }
}
