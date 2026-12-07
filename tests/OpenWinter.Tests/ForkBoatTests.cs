using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

public class ForkBoatTests
{
    [DataFact]
    public void ARaceCraftSetsItsBitAndSaysWhoMayNot()                                      // request 709
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Gnome");
        var w = f.Server.World;
        var pc = session.Creature!;
        ForkBeholderTests.Table(w, MundaneCraft.RaceTable,
            "  Label Name DC PriceGp Feat Need Local Bit Instant Preview\n0 rowboat Rowboat 12 50 99999 GnomesOnly ZH_BOAT_OWN 1 1 tnp_rowb_001\n");
        var plan = MundaneCraft.Evaluate(w, pc, "race:rowboat", "", false, true);
        Assert.Equal(16, plan.RawGp);
        Assert.True(plan.Instant);
        Assert.False(plan.Hurry);
        Assert.Contains("GnomesOnly", plan.Problems);
        pc.Feats.Add(99999);
        Assert.DoesNotContain("GnomesOnly", MundaneCraft.Evaluate(w, pc, "race:rowboat", "", false, false).Problems);
        Assert.True(MundaneCraft.Finish(w, pc, "race:rowboat", "", false));
        Assert.Equal(1, pc.Locals.Ints["ZH_BOAT_OWN"]);
        Assert.Contains("You already have one.", MundaneCraft.Evaluate(w, pc, "race:rowboat", "", false, false).Problems);
    }
}
