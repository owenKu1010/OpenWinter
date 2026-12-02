using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

public class WaterDependencyTests
{
    [Theory]
    [InlineData(9, 0, 0, true)]      // DC 10: 9 fails, 10 holds
    [InlineData(10, 0, 0, false)]
    [InlineData(10, 2, 0, false)]
    [InlineData(5, 2, 0, true)]
    [InlineData(12, 0, 3, true)]     // two days over a week: DC 13
    [InlineData(13, 0, 3, false)]
    public void TheDailyCheckIsAgainstTenPlusTheDaysOver(int roll, int modifier, int over, bool loses) =>
        Assert.Equal(loses, WaterDependency.LosesAPoint(roll, modifier, over));

    [Theory]
    [InlineData(8, false, WaterDependency.Failure.LosePoint)]
    [InlineData(2, false, WaterDependency.Failure.LosePoint)]
    [InlineData(1, false, WaterDependency.Failure.Collapse)]   // the last point stays: the creature collapses
    [InlineData(1, true, WaterDependency.Failure.Die)]         // and the failure after that kills
    [InlineData(2, true, WaterDependency.Failure.LosePoint)]
    public void TheLastPointBringsACollapseAndThenDeath(int left, bool collapsed, WaterDependency.Failure what) =>
        Assert.Equal(what, WaterDependency.OnFailure(left, collapsed));

    [DataFact]
    public void OnlyARaceWithTheColumnDependsOnWater()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("races with water days");
        source.Set(ResKey.Of("racialtypes", ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes("2DA V2.0\n\n Label ForkWaterDays\n0 SeaKin 7\n1 Human ****\n2 Odd 0\n"));
        rm.AddFirst(source);
        var w = new World(rm);
        Assert.Equal(7, WaterDependency.DaysOf(w, new Creature { Race = 0 }));
        Assert.Equal(0, WaterDependency.DaysOf(w, new Creature { Race = 1 }));
        Assert.Equal(0, WaterDependency.DaysOf(w, new Creature { Race = 2 }));
        Assert.Equal(0, WaterDependency.DaysOf(w, new Creature { Race = 200 }));
    }
}
