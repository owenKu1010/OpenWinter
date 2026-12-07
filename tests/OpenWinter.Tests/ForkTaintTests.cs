using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 731 item 11: taint by Heroes of Horror.</summary>
public class ForkTaintTests
{
    [Theory]
    [InlineData(3, 1, 1)]
    [InlineData(3, 14, 4)]
    [InlineData(8, 3, 1)]
    [InlineData(8, 4, 2)]
    [InlineData(14, 23, 2)]
    [InlineData(14, 56, 4)]
    [InlineData(34, 125, 3)]
    public void TheStagesAreTable4Dash1(int score, int points, int stage) => Assert.Equal(stage, ForkTaint.StageFor(score, points));

    [DataFact]
    public void ASymptomSetsInAfterADayAndOnlyThenHoldsAgainstCures()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Tainted").Item1.Creature!;
        var taint = w.System<ForkTaint>();
        pc.Abilities[NwRules.AbilityWis] = 10;
        int mild = ForkTaint.Top(CreatureRules.AbilityScore(w, pc, NwRules.AbilityWis, baseOnly: true), ForkTaint.Mild);
        pc.CurrentHitPoints = pc.MaxHitPoints;

        Assert.Equal(mild + 1, taint.Gain(pc, ForkTaint.Depravity, mild + 1));
        Assert.Equal(ForkTaint.Moderate, ForkTaint.Stage(w, pc, ForkTaint.Depravity));
        taint.Check(pc);
        Assert.False(pc.Locals.Ints.ContainsKey("OW_TAINT_STAGE_D"));

        w.Clock.AddHours(24);
        taint.Check(pc);
        int row = pc.Locals.Ints["OW_TAINT_ROW_D"];
        Assert.Equal(ForkTaint.Moderate, pc.Locals.Ints["OW_TAINT_STAGE_D"]);
        Assert.Equal(1, pc.Locals.Ints["OW_TAINT_D1_" + row]);
        Assert.Equal(1, pc.Locals.Ints["OW_TAINT_D2_" + row]);

        taint.Reduce(pc, ForkTaint.Depravity, 100);                      // an ordinary cure stops at moderate's floor
        Assert.Equal(mild + 1, ForkTaint.Points(w, pc, ForkTaint.Depravity));
        taint.Reduce(pc, ForkTaint.Depravity, 0, ForkTaint.Wish);        // a wish takes the whole stage
        Assert.Equal(mild, ForkTaint.Points(w, pc, ForkTaint.Depravity));
        Assert.Equal(ForkTaint.Mild, pc.Locals.Ints["OW_TAINT_STAGE_D"]);
        Assert.False(pc.Locals.Ints.ContainsKey("OW_TAINT_D2_" + row));
        taint.Reduce(pc, ForkTaint.Depravity, 100, ForkTaint.Atonement);
        Assert.Equal(0, ForkTaint.Points(w, pc, ForkTaint.Depravity));
        Assert.False(pc.Locals.Ints.ContainsKey("OW_TAINT_D1_" + row));
    }
}
