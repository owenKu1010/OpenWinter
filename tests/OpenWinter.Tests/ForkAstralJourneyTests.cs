using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 597 item 13: the Astral Caravan journey (hand-holding chain, Knowledge (Planes) checks, six passes, silver cord).</summary>
public class ForkAstralJourneyTests
{
    static (ModuleTransitionTests.Fixture F, World W, Creature Lead, Creature Two, Creature Three, Creature Far) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var lead = f.Join("Lead").Session.Creature!;
        var two = f.Join("Two").Session.Creature!;
        var three = f.Join("Three").Session.Creature!;
        var far = f.Join("Far").Session.Creature!;
        lead.Position = new Vector3(0, 0, 0); two.Position = new Vector3(1.5f, 0, 0); three.Position = new Vector3(3f, 0, 0); far.Position = new Vector3(30, 0, 0);
        foreach (var c in new[] { two, three, far }) c.Locals.Ints[ForkAstralJourney.TravelerLocal] = 1;
        return (f, f.Server.World, lead, two, three, far);
    }

    [DataFact]
    public void TheTravelersHoldHandsInAChainAndTheChainBreakingForTwoRoundsStrandsThem()
    {
        var (f, w, lead, two, three, far) = Setup(); using var fx = f;
        var sys = ForkAstralJourney.Of(w);
        Assert.Equal(ForkAstralJourney.Begun, sys.Begin(lead, 0, 0));
        Assert.Equal(ForkAstralJourney.Already, sys.Begin(lead, 0, 0));
        Assert.Equal(new[] { lead, two, three }, sys.Members(lead));                    // the far one is not in reach
        Assert.Equal(30, two.Locals.Ints[ForkAstralJourney.SpeedLocal]);
        Assert.Equal(1, three.Locals.Ints[ForkAstralJourney.CordLocal]);
        Assert.False(far.Locals.Ints.ContainsKey(ForkAstralJourney.SpeedLocal));
        three.Position = new Vector3(9, 0, 0);                                           // the hand lets go
        sys.Step(6.1f);
        Assert.Equal(0, sys.Progress(lead));                                             // one round: still on
        sys.Step(6.1f);
        Assert.Equal(-1, sys.Progress(lead));                                            // two: stranded
        Assert.Equal("stranded", lead.Locals.Strings[ForkAstralJourney.ResultLocal]);
        Assert.False(two.Locals.Ints.ContainsKey(ForkAstralJourney.SpeedLocal));
        Assert.False(three.Locals.Ints.ContainsKey(ForkAstralJourney.CordLocal));
    }

    [DataFact]
    public void ARepairedChainKeepsTheJourneyAndTheMembraneNeedsNoHands()
    {
        var (f, w, lead, two, three, _) = Setup(); using var fx = f;
        var sys = ForkAstralJourney.Of(w);
        sys.Begin(lead, 0, 0);
        three.Position = new Vector3(9, 0, 0);
        sys.Step(6.1f);
        three.Position = new Vector3(3, 0, 0);
        sys.Step(6.1f); sys.Step(6.1f);
        Assert.Equal(0, sys.Progress(lead));                                             // the break was mended in time
        sys.End(lead, "dismissed");
        var (g, w2, l2, t2, _, _) = Setup(); using var gx = g;
        var s2 = ForkAstralJourney.Of(w2);
        s2.Begin(l2, 1, 0);
        Assert.Equal(40, t2.Locals.Ints[ForkAstralJourney.SpeedLocal]);
        t2.Position = new Vector3(15, 0, 0);
        for (int i = 0; i < 5; i++) s2.Step(6.1f);
        Assert.Equal(0, s2.Progress(l2));                                                // no chain to break
    }

    [DataFact]
    public void SixPassedChecksInTwelveDaysEndItWithTheLeaderArrivedMilesOff()
    {
        var (f, w, lead, _, _, _) = Setup(); using var fx = f;
        var sys = ForkAstralJourney.Of(w);
        ForkAstralJourney.Check = (c, dc) => dc <= 25;                                    // the leader passes anything up to DC 25
        try
        {
            sys.Begin(lead, 1, 0);
            for (int day = 1; day <= 5; day++)
            {
                w.Clock.AddHours(12);                                                    // the membrane: a check every 12 hours
                sys.Step(0.1f);
                Assert.Equal(day, sys.Progress(lead));
            }
            w.Clock.AddHours(12);
            sys.Step(0.1f);
        }
        finally { ForkAstralJourney.Check = null; }
        Assert.Equal(-1, sys.Progress(lead));
        Assert.Equal("arrived", lead.Locals.Strings[ForkAstralJourney.ResultLocal]);
        int miles = lead.Locals.Ints[ForkAstralJourney.MilesLocal];
        Assert.InRange(miles, 10, 1000);
        Assert.Equal(0, miles % 10);
    }

    [DataFact]
    public void FailedChecksCountNothingAndOldPassesFallOutOfTheWindow()
    {
        var (f, w, lead, _, _, _) = Setup(); using var fx = f;
        var sys = ForkAstralJourney.Of(w);
        lead.Locals.Ints[ForkAstralJourney.DcLocal] = 200;                               // nobody finds the way
        ForkAstralJourney.Check = (c, dc) => dc <= 25;
        try
        {
            sys.Begin(lead, 1, 0);
            w.Clock.AddHours(24 * 3);
            sys.Step(0.1f);
            Assert.Equal(0, sys.Progress(lead));
            lead.Locals.Ints[ForkAstralJourney.DcLocal] = 0;                             // 20 again, a pass each check
            w.Clock.AddHours(12);
            sys.Step(0.1f);
            Assert.Equal(1, sys.Progress(lead));
            w.Clock.AddHours(24 * 13);                                                   // the one pass is thirteen days old now
        }
        finally { ForkAstralJourney.Check = null; }
        Assert.Equal(0, sys.Progress(lead));
    }
}
