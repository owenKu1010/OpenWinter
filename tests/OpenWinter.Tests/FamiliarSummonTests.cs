using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// 「建角时选过魔宠，进游戏用召唤魔宠不该再弹 PRC 的选择对话」——
/// 引擎能认出已知魔宠时直接召唤；带专属魔宠的 PRC 职业（恐惧死灵等）仍然走 PRC 的脚本。
/// </summary>
public class FamiliarSummonTests
{
    const int Wizard = 10, DreadNecro = 40;

    static World Make(bool withDreadNecro)
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("familiar summon");
        src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes($"""
2DA V2.0

    Name Label AttackBonusTable SpellCaster Arcane MemorizesSpells SpellGainTable SpellcastingAbil SpellTableColumn SpellKnownTable CanCastSpontaneously ArcCastProg
0   -1 0 **** **** **** **** **** **** **** **** **** ****
10  -1 Wizard cls_atk_wiz 1 1 1 cls_spgn_wiz INT Wiz_Sorc **** 0 1111
{(withDreadNecro ? "40  -1 DreadNecromancer cls_atk_wiz 1 1 1 cls_spgn_wiz CHA Wiz_Sorc **** 0 0111" : "")}
"""));
        var bab = new StringBuilder("2DA V2.0\n\n    BAB\n");
        for (int level = 1; level <= 20; level++) bab.Append(level - 1).Append("   ").Append(level).Append('\n');
        src.Set(ResKey.Of("cls_atk_wiz", ResType.TwoDA), Encoding.UTF8.GetBytes(bab.ToString()));
        src.Set(ResKey.Of("cls_spgn_wiz", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    SpellLevel0 SpellLevel1 SpellLevel2\n0   3 1 0\n1   3 2 0\n"));
        src.Set(ResKey.Of("prc_familiar", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    NAME STRREF BASERESREF BONUS PARAM1 PARAM2
0   **** **** **** **** **** ****
1   Bat 1 prc_pnpfam_bat sk 6 3
4   Rat 2 prc_pnpfam_rat sv 1 3
"""));
        src.Set(ResKey.Of("hen_familiar", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    NAME BASERESREF STRREF\n0   Bat nw_fm_bat 1\n"));
        src.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    LABEL\n303 SummonFamiliar\n"));
        src.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    Label Innate\n0   **** 0\n"));
        rm.Add(src);
        return new World(rm);
    }

    static Creature Make(World w, bool withDreadNecro)
    {
        var c = new Creature();
        c.Abilities[NwRules.AbilityInt] = 16;
        c.Abilities[NwRules.AbilityCha] = 16;
        c.Classes.Add(new CreatureClass { Class = Wizard, Level = 5 });
        if (withDreadNecro) c.Classes.Add(new CreatureClass { Class = DreadNecro, Level = 7 });
        c.Feats.Add(NwRules.FeatSummonFamiliar);
        c.Locals.Ints[FamiliarTables.PnpLocal] = 1;   // 建角时选了 PnP 魔宠
        CreatureRules.EnsureInit(w, c);
        c.FamiliarType = 4;                            // 老鼠（初始化之后再写，和 LevelApplier 的顺序一致）
        return c;
    }

    [Fact]
    public void KnownPnpFamiliarIsSummonedWithoutAskingAgain()
    {
        var w = Make(false);
        var c = Make(w, withDreadNecro: false);
        Assert.True(CreatureRules.CanSummonKnownFamiliar(w, c));
    }

    [Fact]
    public void ClassesWithTheirOwnFamiliarKeepPrcDialog()
    {
        var w = Make(true);
        var c = Make(w, withDreadNecro: true);
        Assert.False(CreatureRules.CanSummonKnownFamiliar(w, c));
    }

    [Fact]
    public void WithoutAChosenFamiliarTheDialogStillRuns()
    {
        var w = Make(false);
        var c = Make(w, withDreadNecro: false);
        c.FamiliarType = 0;   // PRC 表第 0 行是空的 = 没选
        Assert.False(CreatureRules.CanSummonKnownFamiliar(w, c));
    }
}
