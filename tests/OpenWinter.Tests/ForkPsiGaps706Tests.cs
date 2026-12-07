using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

public class ForkPsiGaps706Tests
{
    [DataFact]
    public void TasteTimeByAmountAndMindTongues()                                      // request 706
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Psion");
        var w = f.Server.World;
        var pc = session.Creature!;
        var other = new Creature();
        w.Register(other);
        Assert.True(ForkSeenAs.SetSense(w, pc, other, ForkSeenAs.Taste, "salt"));
        Assert.Equal("salt", ForkSeenAs.Sense(w, pc.Id, other.Id, ForkSeenAs.Taste));
        ForkBeholderTests.Table(w, ForkCastTimes.Table, "  Spell Feat Seconds Skip Per\n0 5 **** 60 0 VOLUME\n");
        Assert.Equal(60f, ForkCastTimes.Of(w, 5, -1, pc).Seconds);
        pc.Locals.Ints["VOLUME"] = 3;
        Assert.Equal(180f, ForkCastTimes.Of(w, 5, -1, pc).Seconds);
        pc.Locals.Ints[ForkLanguages.MindName] = 1;
        Assert.True(ForkLanguages.Understands(w, pc, 3));
    }
}
