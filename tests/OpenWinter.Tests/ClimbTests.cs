using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Climbing rock faces by the Climb skill (tabletop rules): who may, the check and the fall.</summary>
public class ClimbTests
{
    [Fact]
    public void AMarkedZoneMakesAnySolidGroundClimbable()
    {
        var mesh = new OpenWinter.Game.Areas.Walkmesh();
        mesh.Add(new(0, 0, 0), new(10, 0, 0), new(0, 10, 0), 0, false);          // solid and flat: not a steep face
        Assert.Null(mesh.Climbing.GroundHeight(2, 2, 0));
        mesh.ClimbZone = at => at.X < 5;
        Assert.NotNull(mesh.Climbing.GroundHeight(2, 2, 0));                     // marked: it can be climbed
        mesh.ClimbZone = at => false;
        Assert.Null(mesh.Climbing.GroundHeight(2, 2, 0));
    }

    [DataFact]
    public void APlayerClimbsBySkillAndFallsOnABadCheck()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var (session, _) = f.Join("Climber");
        var pc = session.Creature!;
        pc.MaxHitPoints = pc.CurrentHitPoints = 100;

        Assert.True(ForkClimb.BySkill(w, pc));
        Assert.True(CreatureRules.Climbs(w, pc));                         // goes where climbers go
        Assert.False(ForkClimb.Climbing(w, pc));                          // standing on the ground
        Assert.Equal(1f, ForkClimb.SpeedFactor(w, pc));
        Assert.False(ForkClimb.LosesDex(w, pc));

        Assert.Equal(0, ForkClimb.Outcome(15, 15));
        Assert.Equal(1, ForkClimb.Outcome(11, 15));                       // short by 4: no headway
        Assert.Equal(2, ForkClimb.Outcome(10, 15));                       // short by 5: a fall
        Assert.Equal(15, ForkClimb.Dc(w));
        w.Module.Locals.Ints[ForkClimb.DcLocal] = 25;
        Assert.Equal(25, ForkClimb.Dc(w));
        w.Module.Locals.Ints.Remove(ForkClimb.DcLocal);

        int bonus = ForkClimb.Bonus(w, pc);
        Assert.True(ForkClimb.Check(w, pc, 15 - bonus));
        Assert.False(ForkClimb.Check(w, pc, 12 - bonus));
        Assert.Equal(100, pc.CurrentHitPoints);
        Assert.False(ForkClimb.Check(w, pc, 10 - bonus));                 // falls: at least 1d6
        Assert.InRange(pc.CurrentHitPoints, 94, 99);
        Assert.Equal(0, pc.Locals.Ints.GetValueOrDefault(ForkClimb.PassLocal));   // and no new check until the next round
        Assert.Equal((int)(w.Time / 6.0), pc.Locals.Ints.GetValueOrDefault(ForkClimb.RoundLocal, -1));

        var area = pc.Area!;
        area.Locals.Ints[ForkClimb.DcLocal] = 20;                         // the area's face (a trigger's would come first)
        Assert.Equal(20, ForkClimb.Dc(w, pc));
        ForkClimb.GravityDc = (_, _) => 2;                                // what gravity adds
        try { Assert.Equal(22, ForkClimb.Dc(w, pc)); }
        finally { ForkClimb.GravityDc = ForkGravity.ClimbDc; }
        Assert.True(ForkClimb.Check(w, pc, 20 - bonus));
        pc.Locals.Ints[ForkClimb.FastLocal] = 1;                          // accelerated: -5
        Assert.False(ForkClimb.Check(w, pc, 21 - bonus));
        Assert.True(ForkClimb.Check(w, pc, 25 - bonus));
        pc.Locals.Ints.Remove(ForkClimb.FastLocal);
        area.Locals.Ints[ForkClimb.DcLocal] = ForkClimb.NoHolds;          // nothing to hold: it drops
        int hp = pc.CurrentHitPoints;
        Assert.False(ForkClimb.Check(w, pc, 40));
        Assert.True(pc.CurrentHitPoints < hp);
        area.Locals.Ints.Remove(ForkClimb.DcLocal);

        pc.Locals.Ints[CreatureRules.ClimbSpeedLocal] = 20;               // a climb speed: no checks
        Assert.False(ForkClimb.BySkill(w, pc));
        pc.Locals.Ints.Remove(CreatureRules.ClimbSpeedLocal);

        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.False(ForkClimb.BySkill(w, pc));
        Assert.False(CreatureRules.Climbs(w, pc));
    }
}
