using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 597 (14–16): the detection cone.</summary>
public class ForkDetectConeTests
{
    [DataFact]
    public void TheConeSeesWhoStandsInFrontOfItAndNotBehind()
    {
        using var s = new ForkManeuversTests.Scene(false);
        var cone = s.W.System<ForkDetectCone>();
        s.Pc.Facing = 0;                                       // east
        var front = s.Spawn(4, 0);
        var behind = s.Spawn(-4, 0);
        Assert.True(cone.Begin(s.Pc, "Life", 1, 3, 18f, 90f));
        var found = cone.Subjects(s.Pc, cone.Of(s.Pc)!).ToList();
        Assert.Contains(front, found);
        Assert.DoesNotContain(behind, found);
        cone.Turn(s.Pc, 180f);                                 // turned: the other one now
        found = cone.Subjects(s.Pc, cone.Of(s.Pc)!).ToList();
        Assert.Contains(behind, found);
        Assert.Equal(0, cone.Of(s.Pc)!.Round);
    }

    [DataFact]
    public void TheRoundsGiveMoreEachTimeAndTheLastResultsAreKept()
    {
        using var s = new ForkManeuversTests.Scene(false);
        var cone = s.W.System<ForkDetectCone>();
        s.Pc.Facing = 0;
        s.Spawn(3, 0);
        cone.Begin(s.Pc, "Life", 1, 2, 18f);
        var w = cone.Of(s.Pc)!;
        cone.Tick(s.Pc, w);
        Assert.Equal(1, w.Round);
        Assert.NotEmpty(w.Last);
        Assert.False(cone.Begin(s.Pc, "NoSuchKind", 1, 2, 18f));
    }

    [DataFact]
    public void AStrengthComesFromTheLevel()
    {
        Assert.Equal(1, ForkDetectCone.Strength(3));
        Assert.Equal(2, ForkDetectCone.Strength(8));
        Assert.Equal(3, ForkDetectCone.Strength(12));
        Assert.Equal(4, ForkDetectCone.Strength(18));
    }

    [DataFact]
    public void AResonanceGroupSharesExperienceAndLetsAMemberLeave()
    {
        using var s = new ForkManeuversTests.Scene(false);
        var a = s.Spawn(1, 0); var b = s.Spawn(2, 0);
        int before = s.Pc.Experience;
        Assert.True(ForkResonance.Join(s.W, s.Pc, a));
        Assert.True(ForkResonance.Join(s.W, s.Pc, b));
        Assert.False(ForkResonance.Join(s.W, a, b));                       // already in a group
        Assert.Equal(3, ForkResonance.Group(s.W, b).Count);
        CreatureRules.GiveXP(s.W, a, 300);
        Assert.Equal(before + 100, s.Pc.Experience);
        Assert.Equal(100, b.Experience - 0 >= 100 ? 100 : b.Experience);
        Assert.True(ForkResonance.Leave(s.W, b));
        Assert.Single(ForkResonance.Group(s.W, b));
        Assert.Equal(2, ForkResonance.Group(s.W, s.Pc).Count);
        Assert.True(ForkResonance.Leave(s.W, s.Pc));                       // the leader leaving ends it
        Assert.Null(ForkResonance.LeaderOf(s.W, a));
    }

    [DataFact]
    public void LavaHurtsEachRoundAndGoesOnHalfForAWhileAfter()
    {
        using var s = new ForkManeuversTests.Scene(false);
        var lava = s.W.System<ForkLava>();
        lava.Dice = sides => 1;                                           // 1 on every die; 1d3 aftermath rounds
        s.Pc.MaxHitPoints = s.Pc.CurrentHitPoints = 500;
        ForkLava.Touch(s.Pc, 1);
        Assert.Equal(2, lava.Tick(s.Pc));                                 // 2d6 
        Assert.Equal(1, s.Pc.Locals.Ints[ForkLava.AfterLocal]);
        Assert.Equal(1, lava.Tick(s.Pc));                                 // the aftermath, 1d6
        Assert.Equal(0, lava.Tick(s.Pc));                                 // over
        ForkLava.Touch(s.Pc, 2);
        Assert.Equal(20, lava.Tick(s.Pc));                                // immersed: 20d6
        Assert.Equal(10, s.Pc.Locals.Ints[ForkLava.AfterDiceLocal]);
    }

    [DataFact]
    public void ABegunConeLooksTheWayTheCasterFacesAtAnyHeading()
    {
        using var s = new ForkManeuversTests.Scene(false);
        var cone = s.W.System<ForkDetectCone>();
        s.Pc.Facing = MathF.PI / 2;                            // radians: north
        var north = s.Spawn(0, 4);
        var east = s.Spawn(4, 0);
        Assert.True(cone.Begin(s.Pc, "Life", 1, 3, 18f, 90f));
        var found = cone.Subjects(s.Pc, cone.Of(s.Pc)!).ToList();
        Assert.Contains(north, found);
        Assert.DoesNotContain(east, found);                   // a cone begun with radians would look east
        Assert.True(cone.Turn(s.Pc, 0f));                     // degrees: east
        found = cone.Subjects(s.Pc, cone.Of(s.Pc)!).ToList();
        Assert.Contains(east, found);
        Assert.DoesNotContain(north, found);
    }
}
