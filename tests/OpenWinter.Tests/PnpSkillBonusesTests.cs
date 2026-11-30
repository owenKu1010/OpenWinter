using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// 翻滚与法术辨识跟随 PnP／经典规则（OW_RULES_CLASSIC）：PnP（默认）翻滚不给 AC、法术辨识不给对法术的豁免加值；
/// 经典是 NWN 规则——每 5 级各 +1（base rank 算，不含属性/装备）。
/// </summary>
public class PnpSkillBonusesTests
{
    const int Tumble = 21, Spellcraft = 16;

    static World Make() => new(new ResMan(new GamePaths("", "")));

    /// <summary>PRC8's ruleset.2da writes 99 into both keys as its way of disabling the bonuses.</summary>
    static World MakeWithRuleset(string tumble = "99", string spellcraft = "99")
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("ruleset");
        src.Set(ResKey.Of("ruleset", ResType.TwoDA), Encoding.UTF8.GetBytes($"""
2DA V2.0

    Label Value
0   TUMBLE_NUM_RANKS_PER_AC_BONUS {tumble}
1   SPELLCRAFT_NUM_RANKS_PER_SAVE_BONUS {spellcraft}
"""));
        rm.Add(src);
        return new World(rm);
    }

    static void Classic(World w, bool on) => w.Module.Locals.Ints[Game.Skills.SkillSystem.ClassicRulesVariable] = on ? 1 : 0;

    static Creature Skilled()
    {
        var c = new Creature();
        c.Skills[Tumble] = 17;      // 17 / 5 = 3
        c.Skills[Spellcraft] = 17;
        return c;
    }

    [Fact]
    public void OnlyTheClassicRulesGiveTheSkillBonuses()
    {
        var w = Make();
        var c = Skilled();
        Assert.Equal(0, CreatureRules.TumbleAcBonus(w, c)); // nothing set: the tabletop rules
        // 经典 = NWN 规则：翻滚 +3 AC、法术辨识 +3 对法术的豁免
        Classic(w, true);
        Assert.Equal(3, CreatureRules.TumbleAcBonus(w, c));
        Assert.Equal(3, CreatureRules.SpellcraftSaveBonus(w, c));

        // PnP（默认）：两项都不再提供
        Classic(w, false);
        Assert.Equal(0, CreatureRules.TumbleAcBonus(w, c));
        Assert.Equal(0, CreatureRules.SpellcraftSaveBonus(w, c));
    }

    [Fact]
    public void UntrainedSkillsGiveNothingEitherWay()
    {
        var w = Make();
        var c = new Creature();
        foreach (bool pnp in new[] { false, true })
        {
            Classic(w, !pnp);
            Assert.Equal(0, CreatureRules.TumbleAcBonus(w, c));
            Assert.Equal(0, CreatureRules.SpellcraftSaveBonus(w, c));
        }
    }

    [Fact]
    public void PrcRuleset99IsInterceptedSoTheNwnSideStillCounts()
    {
        var w = MakeWithRuleset();
        var c = Skilled();
        // 经典 = NWN：PRC 的 99 被拦截，按 5 算 → +3
        Classic(w, true);
        Assert.Equal(3, CreatureRules.TumbleAcBonus(w, c));
        Assert.Equal(3, CreatureRules.SpellcraftSaveBonus(w, c));
        // PnP（默认）：两项都没有
        Classic(w, false);
        Assert.Equal(0, CreatureRules.TumbleAcBonus(w, c));
        Assert.Equal(0, CreatureRules.SpellcraftSaveBonus(w, c));
    }

    [Fact]
    public void ADeliberateModuleStepStillCounts()
    {
        var w = MakeWithRuleset(tumble: "10", spellcraft: "10");
        var c = Skilled();
        Classic(w, true);
        Assert.Equal(1, CreatureRules.TumbleAcBonus(w, c));       // 17 / 10
        Assert.Equal(1, CreatureRules.SpellcraftSaveBonus(w, c));
    }
}
