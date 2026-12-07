using OpenWinter.Game;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 677 E: temporary essentia stacks, runs out, and takes what was invested in it along.</summary>
public class ForkRequest677EssentiaTests
{
    [DataFact]
    public void TemporaryEssentiaStacksAndRunsOut()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Mind");
        var w = f.Server.World;
        var c = session.Creature!;
        int before = ForkIncarnum.EssentiaPool(w, c);
        ForkIncarnum.AddTemp(w, c, 2, 60);
        ForkIncarnum.AddTemp(w, c, 1, 600);
        Assert.Equal(before + 3, ForkIncarnum.EssentiaPool(w, c));
        c.Locals.Ints[ForkIncarnum.OtherPrefix + "I21261"] = before + 3;
        Assert.Equal(before + 3, ForkIncarnum.InvestedInInvocation(c, 21261));
        for (int i = 0; i < 700; i++) w.Step(0.1f);          // 70 seconds: the first gain is gone
        Assert.Equal(before + 1, ForkIncarnum.EssentiaPool(w, c));
        Assert.Equal(before + 1, ForkIncarnum.InvestedInInvocation(c, 21261));
    }
}
