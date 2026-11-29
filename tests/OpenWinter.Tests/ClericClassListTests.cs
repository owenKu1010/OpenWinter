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
        // 故意放一张 PRC 的 cls_spell_cler，旧逻辑会因此把牧师当成法术书职业。
        src.Set(ResKey.Of("cls_spell_cler", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Level Spell
0   1 1
"""));
        src.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Label Name Cleric Wiz_Sorc Innate
0   0 **** 0 0 0
1   Bless 1 1 **** 1
2   Hold_Person 2 2 **** 2
"""));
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
}
