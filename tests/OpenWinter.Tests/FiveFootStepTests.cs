using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The 5-foot step: how far, how often, and what it does to walking.</summary>
public class FiveFootStepTests
{
    static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new(a.X, a.Y), new(b.X, b.Y));

    [DataFact]
    public void AStepIsFiveFeetOnceARoundAndRootsAFighter()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Stepper");
        var w = f.Server.World; var pc = session.Creature!;
        var start = pc.Position;

        Assert.True(FiveFootStep.Take(w, pc, start + new Vector3(8, 0, 0)));          // a far click is cut to 5 feet
        Assert.Equal(FiveFootStep.Reach, Flat(start, pc.Position), 3);
        var after = pc.Position;
        Assert.False(FiveFootStep.Take(w, pc, after + new Vector3(1, 0, 0)));         // once a round
        Assert.Equal(after, pc.Position);
        Assert.True(Movement.MaxSpeed(w, pc, out _) > 0);                             // out of combat nothing holds it
        pc.InCombat = true;
        Assert.Equal(0, Movement.MaxSpeed(w, pc, out _));                             // in combat: no further this round
        pc.StepRoundStart = pc.StepRootUntil = double.NegativeInfinity;
        Assert.True(Movement.MaxSpeed(w, pc, out _) > 0);

        pc.LastWalkAt = w.Time;                                                       // walked this round
        Assert.False(FiveFootStep.Take(w, pc, start));
        pc.InCombat = false;
        Assert.True(FiveFootStep.Take(w, pc, start));                                 // no rounds out of combat
    }

    [DataFact]
    public void CapriciousStepGivesASecondAndClassicRulesKeepOnlyThat()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Elocater");
        var w = f.Server.World; var pc = session.Creature!;
        var start = pc.Position;
        pc.Feats.Add(FiveFootStep.CapriciousStep);
        pc.InCombat = true;
        pc.LastWalkAt = double.NegativeInfinity;

        Assert.True(FiveFootStep.Take(w, pc, start + new Vector3(2, 0, 0)));
        Assert.True(FiveFootStep.Take(w, pc, start));                                 // the second one
        Assert.False(FiveFootStep.Take(w, pc, start + new Vector3(2, 0, 0)));         // no third
        Assert.Equal(0, Movement.MaxSpeed(w, pc, out _));

        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        pc.StepRoundStart = pc.StepRootUntil = double.NegativeInfinity;
        pc.LastWalkAt = w.Time;
        Assert.True(FiveFootStep.Take(w, pc, start + new Vector3(2, 0, 0)));          // walking doesn't matter
        Assert.False(FiveFootStep.Take(w, pc, start));                                // one a round
        Assert.True(Movement.MaxSpeed(w, pc, out _) > 0);                             // and nothing roots
        pc.Feats.Remove(FiveFootStep.CapriciousStep);
        pc.StepRoundStart = double.NegativeInfinity;
        Assert.False(FiveFootStep.Take(w, pc, start));                                // classic has no general step
    }

    [DataFact]
    public void AStepKeepsTheActionsAndNeedsOpenGround()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Fighter");
        var w = f.Server.World; var pc = session.Creature!;
        var waiting = new AttackAction { Target = pc.Id };
        pc.Actions.Add(waiting);
        Assert.True(FiveFootStep.Take(w, pc, pc.Position + new Vector3(0, 2, 0)));
        Assert.Same(waiting, Assert.Single(pc.Actions));

        pc.StepRoundStart = pc.StepRootUntil = double.NegativeInfinity;
        var at = pc.Position;
        Assert.False(FiveFootStep.Take(w, pc, at));                                   // nowhere to go
        pc.Position = new Vector3(0.5f, 0.5f, at.Z);                                  // by the area's corner
        Assert.False(FiveFootStep.Take(w, pc, new Vector3(-3, 0.5f, at.Z)));          // off the walkmesh
        Assert.Equal(new Vector3(0.5f, 0.5f, at.Z), pc.Position);
        Assert.Equal(double.NegativeInfinity, pc.StepRoundStart);                      // a refused step costs nothing
    }
}
