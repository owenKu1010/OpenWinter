using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// PRC 德鲁伊变身（PRC_DRUID_USES_SHIFTING）只在时间到时变回原形；会野性变身的德鲁伊在开关打开时得到“回复原形”
/// （专长 2914），可以随时结束（群友回报只能先变原版野性变身再取消魔法效果）。
/// </summary>
public class PrcDruidShiftingTests
{
    [Fact]
    public void WildShapeDruidGetsTrueFormWhileTheSwitchIsOn()
    {
        var w = VitalRecoveryTests.World();
        var druid = new Creature { Race = 6, RulesInitialised = true };
        druid.Feats.Add(337); // Wild Shape 4/day
        var fighter = new Creature { Race = 6, RulesInitialised = true };

        Assert.False(CreatureRules.OwnsFeat(w, druid, PrcDruidShifting.FeatTrueForm));

        w.Module.Locals.Ints[PrcDruidShifting.Switch] = 1;
        Assert.True(CreatureRules.OwnsFeat(w, druid, PrcDruidShifting.FeatTrueForm));
        Assert.Contains(PrcDruidShifting.FeatTrueForm, CreatureRules.AllFeats(w, druid));
        Assert.False(CreatureRules.OwnsFeat(w, fighter, PrcDruidShifting.FeatTrueForm));
        // 只是加值专长，不写进角色
        Assert.DoesNotContain(PrcDruidShifting.FeatTrueForm, druid.Feats);
    }
}
