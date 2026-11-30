using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// 2026-11-30 的 PnP 细项开关：总开关为 PnP 时，每一项都可以单独关掉（关掉即退回经典/原版行为）；
/// 总开关为经典时全部关闭。这里挑几个不依赖游戏数据的入口验证。
/// </summary>
public class PnpRuleSwitchesTests
{
    static World Make()
    {
        var rm = new ResMan(new GamePaths("", ""));
        // 专长表至少要有一行：HasFeat 的 SUCCESSOR 链按 RowCount 限步，空表会让它直接返回 false。
        var feats = new MemorySource("feats");
        feats.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    LABEL FEAT SUCCESSOR
0   **** **** ****
"""));
        rm.Add(feats);
        return new World(rm);
    }

    static void Classic(World w, bool on) => w.Module.Locals.Ints[Game.Skills.SkillSystem.ClassicRulesVariable] = on ? 1 : 0;

    [Fact]
    public void EachSwitchFallsBackToTheClassicBehaviourWhenTurnedOff()
    {
        var w = Make();
        var c = new Creature();
        c.Skills[21] = 17;   // Tumble
        c.Skills[16] = 17;   // Spellcraft

        // PnP 总开关 + 细项默认开：翻滚不给 AC、法术辨识不给豁免
        Assert.Equal(0, CreatureRules.TumbleAcBonus(w, c));
        Assert.Equal(0, CreatureRules.SpellcraftSaveBonus(w, c));

        // 只关翻滚：翻滚回到每 5 级 +1（17/5=3），法术辨识仍按 PnP
        w.PnpTumbleAc = false;
        Assert.Equal(3, CreatureRules.TumbleAcBonus(w, c));
        Assert.Equal(0, CreatureRules.SpellcraftSaveBonus(w, c));

        // 只关法术辨识
        w.PnpTumbleAc = true;
        w.PnpSpellcraftSave = false;
        Assert.Equal(0, CreatureRules.TumbleAcBonus(w, c));
        Assert.Equal(3, CreatureRules.SpellcraftSaveBonus(w, c));

        // 总开关选经典：两项都按经典，明细开关不再有意义
        Classic(w, true);
        Assert.Equal(3, CreatureRules.TumbleAcBonus(w, c));
        Assert.Equal(3, CreatureRules.SpellcraftSaveBonus(w, c));
    }

    [Fact]
    public void VisionDistanceFollowsItsOwnSwitch()
    {
        var w = Make();
        var c = new Creature();
        c.Feats.Add(CreatureRules.FeatDarkvision);

        // PnP：黑暗视觉 60 尺
        Assert.Equal(CreatureRules.StandardDarkvisionFeet, CreatureRules.DarkvisionFeetOf(w, c));

        // 关掉这一项：经典规则不限距离
        w.PnpVision = false;
        Assert.Equal(int.MaxValue, CreatureRules.DarkvisionFeetOf(w, c));

        // 总开关经典：同样不限距离
        w.PnpVision = true;
        Classic(w, true);
        Assert.Equal(int.MaxValue, CreatureRules.DarkvisionFeetOf(w, c));
    }

    [Fact]
    public void FiveFootStepFollowsItsOwnSwitch()
    {
        var w = Make();
        var c = new Creature();

        // PnP：有通用 5 尺快步（没有区域时才报 "You can't move."）
        w.PnpFiveFootStep = true;
        Assert.Equal("You can't move.", FiveFootStep.Refusal(w, c));

        // 关掉：经典规则没有通用 5 尺快步
        w.PnpFiveFootStep = false;
        Assert.Equal("The classic rules have no 5-foot step.", FiveFootStep.Refusal(w, c));
    }
}
