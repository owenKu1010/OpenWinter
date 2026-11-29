using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// 3.5 自发转换：牧师按阵营只能把已准备法术烧成治疗或造伤，且可以烧更高环；
/// 德鲁伊只能换成召唤自然盟友；圣武士按 PnP 不能转，开了房规才允许治疗。
/// </summary>
public class SpontaneousConversionTests
{
    const int Cleric = 2, Druid = 3, Paladin = 6;
    const int Bless = 1, CureLight = 2, CauseLight = 3, SummonOne = 4, Prayer = 6, CallLightning = 7, DivineFavor = 8;

    static World Make()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("spontaneous conversion");
        src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    MemorizesSpells SpellbookRestricted SpellCaster SpellGainTable SpellcastingAbil SpellTableColumn SpellKnownTable CanCastSpontaneously
0   **** **** **** **** **** **** **** ****
1   **** **** **** **** **** **** **** ****
2   1 0 1 cls_spgn_clr WIS Cleric **** 1
3   1 0 1 cls_spgn_dru WIS Druid **** 1
4   **** **** **** **** **** **** **** ****
5   **** **** **** **** **** **** **** ****
6   1 0 1 cls_spgn_pal WIS Paladin **** 0
"""));
        foreach (var table in new[] { "cls_spgn_clr", "cls_spgn_dru", "cls_spgn_pal" })
            src.Set(ResKey.Of(table, ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    SpellLevel0 SpellLevel1 SpellLevel2 SpellLevel3
0   3 2 1 1
1   3 2 1 1
2   3 2 1 1
3   3 2 1 1
4   3 2 1 1
"""));
        src.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Label Name Wiz_Sorc Cleric Druid Paladin Innate
0   0 **** 0 0 0 0 0
1   Bless 1 **** 1 **** **** 1
2   Cure_Light_Wounds 2 **** 1 1 1 1
3   Cause_Light_Wounds 3 **** 1 **** **** 1
4   Summon_Nature_s_Ally_I 4 **** **** 1 **** 1
5   Magic_Missile 5 1 **** **** **** 1
6   Prayer 6 **** 3 **** **** 3
7   Call_Lightning 7 **** **** 3 **** 3
8   Divine_Favor 8 **** **** **** 1 1
"""));
        rm.Add(src);
        return new World(rm);
    }

    static Creature Caster(int cls, int level, int goodEvil = 100)
    {
        var c = new Creature();
        c.GoodEvil = goodEvil;
        c.Abilities[NwRules.AbilityWis] = 20;
        c.Classes.Add(new CreatureClass { Class = cls, Level = level });
        return c;
    }

    [Fact]
    public void GoodClericConvertsAnyPreparedSpellToCureOfEqualOrLowerLevel()
    {
        var w = Make();
        w.PnpSpontaneousCasting = true;
        var c = Caster(Cleric, 5);
        // A 3rd-level slot holds Prayer; a 1st-level Cure can burn it.
        Assert.Null(OpenWinter.Game.Requests.SpellbookRequests.Memorize(w, c, Cleric, 3, 0, Prayer, 0));
        CreatureRules.RestoreSpells(w, c);

        var slot = SpellSlots.Find(w, c, CureLight, 0, Cleric, 0, spontaneous: true);
        Assert.NotNull(slot);
        Assert.Equal(3, slot.SlotLevel);
        Assert.Equal(1, slot.SpellLevel);
        SpellSlots.Spend(w, c, slot);
        Assert.False(c.Classes[0].Memorized[3][0].Ready);
        Assert.Null(SpellSlots.Find(w, c, CureLight, 0, Cleric, 0, spontaneous: true));

        // Good clerics cannot convert to inflict.
        Assert.Null(SpellSlots.Find(w, c, CauseLight, 0, Cleric, 0, spontaneous: true));
    }

    [Fact]
    public void EvilClericConvertsToInflictAndNeutralChooses()
    {
        var w = Make();
        w.PnpSpontaneousCasting = true;
        var evil = Caster(Cleric, 5, goodEvil: 0);
        Assert.Null(OpenWinter.Game.Requests.SpellbookRequests.Memorize(w, evil, Cleric, 3, 0, Prayer, 0));
        CreatureRules.RestoreSpells(w, evil);
        Assert.Null(SpellSlots.Find(w, evil, CureLight, 0, Cleric, 0, spontaneous: true));
        Assert.NotNull(SpellSlots.Find(w, evil, CauseLight, 0, Cleric, 0, spontaneous: true));

        var neutral = Caster(Cleric, 5, goodEvil: 50);
        Assert.Null(OpenWinter.Game.Requests.SpellbookRequests.Memorize(w, neutral, Cleric, 3, 0, Prayer, 0));
        CreatureRules.RestoreSpells(w, neutral);
        Assert.NotNull(SpellSlots.Find(w, neutral, CureLight, 0, Cleric, 0, spontaneous: true));
        Assert.Null(SpellSlots.Find(w, neutral, CauseLight, 0, Cleric, 0, spontaneous: true));

        w.PnpNeutralClericInflict = true;
        Assert.NotNull(SpellSlots.Find(w, neutral, CauseLight, 0, Cleric, 0, spontaneous: true));
        Assert.Null(SpellSlots.Find(w, neutral, CureLight, 0, Cleric, 0, spontaneous: true));
    }

    [Fact]
    public void DruidConvertsToSummonNotCure()
    {
        var w = Make();
        w.PnpSpontaneousCasting = true;
        var c = Caster(Druid, 5);
        Assert.Null(OpenWinter.Game.Requests.SpellbookRequests.Memorize(w, c, Druid, 3, 0, CallLightning, 0));
        CreatureRules.RestoreSpells(w, c);

        Assert.Null(SpellSlots.Find(w, c, CureLight, 0, Druid, 0, spontaneous: true));
        var slot = SpellSlots.Find(w, c, SummonOne, 0, Druid, 0, spontaneous: true);
        Assert.NotNull(slot);
        Assert.Equal(3, slot.SlotLevel);
    }

    [Fact]
    public void PaladinNeverConverts()
    {
        var w = Make();
        w.PnpSpontaneousCasting = true;
        var c = Caster(Paladin, 5);
        Assert.Null(OpenWinter.Game.Requests.SpellbookRequests.Memorize(w, c, Paladin, 1, 0, DivineFavor, 0));
        CreatureRules.RestoreSpells(w, c);

        // 3.5 paladin cannot spontaneously convert, with any setting.
        Assert.Null(SpellSlots.Find(w, c, CureLight, 0, Paladin, 0, spontaneous: false));
        Assert.Null(SpellSlots.Find(w, c, CureLight, 0, Paladin, 0, spontaneous: true));
        Assert.Empty(SpellSlots.PnpSpontaneousCandidates(w, c, 0));
    }

    [Fact]
    public void PaladinCasterLevelIsHalf()
    {
        var w = Make();
        var c = Caster(Paladin, 5);
        Assert.Equal(5, CreatureRules.CasterLevel(w, c, Paladin));
        Assert.Equal(2, SpellSlots.ClassCasterLevel(w, c, Paladin));
    }

    [Fact]
    public void OffKeepsTheNativeExactLevelBehavior()
    {
        var w = Make();
        var c = Caster(Cleric, 5);
        Assert.Null(OpenWinter.Game.Requests.SpellbookRequests.Memorize(w, c, Cleric, 3, 0, Prayer, 0));
        CreatureRules.RestoreSpells(w, c);
        // Native: a 1st-level cure cannot use a 3rd-level slot.
        Assert.Null(SpellSlots.Find(w, c, CureLight, 0, Cleric, 0, spontaneous: true));
    }
}
