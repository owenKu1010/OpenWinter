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

/// <summary>The three skills of the original list found by Label in PRC8's own rows (30 Sense_Motive, 32 Balance, 37 Climb; request 229).</summary>
public class SkillsByLabelTests
{
    /// <summary>The module's skills.2da with PRC8's rows for the three at 30, 32 and 37 (every other column copied from the base rows).</summary>
    static OpenWinter.Game.World Prc8Skills(ModuleTransitionTests.Fixture f)
    {
        var w = f.Server.World;
        var t = w.Resources.TwoDA("skills");
        var text = new System.Text.StringBuilder("2DA V2.0" + Environment.NewLine + Environment.NewLine + "   " + string.Join(" ", t.Columns) + Environment.NewLine);
        for (int r = 0; r < 38; r++)
        {
            int from = r < t.RowCount ? r : 0;
            string label = r == 30 ? "Sense_Motive" : r == 32 ? "Balance" : r == 37 ? "Climb" : r < t.RowCount ? t.Get(r, "Label") : "Filler" + r;
            text.Append(r + " " + string.Join(" ", t.Columns.Select(c => c == "Label" ? label : t.Get(from, c) is { Length: > 0 } v ? v.Replace(' ', '_') : "****")) + Environment.NewLine);
        }
        var src = new OpenWinter.Game.Persistence.MemorySource("prc8 skills");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of("skills", OpenWinter.Aurora.Resources.ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(text.ToString()));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        return w;
    }

    [DataFact]
    public void BalanceClimbAndSenseMotiveAreFoundInTheOriginalsOwnRows()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = Prc8Skills(f);
        var skills = w.System<OpenWinter.Game.Skills.SkillSystem>();
        Assert.Equal(30, skills.Found("SenseMotive"));                    // Sense_Motive
        Assert.Equal(32, skills.Found("Balance"));
        Assert.Equal(37, skills.Found("Climb"));
        Assert.Equal(-1, skills.Added("Climb"));                          // not past row 39: the old lookup would miss it
        Assert.Equal(-1, skills.Found("NoSuchSkill"));
        // gravity's -2 is on the skill row, so the climb's DC adds nothing of its own
        var (session, _) = f.Join("Climber");
        var pc = session.Creature!;
        pc.Area!.Locals.Ints[ForkGravity.GravityLocal] = 1;                // heavy
        Assert.Equal(0, ForkGravity.ClimbDc(w, pc));
        // Grant by either name
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, pc, "a", "Skill:SenseMotive", "competence", 4, "Session"));
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, pc, "b", "Trained:Sense_Motive", "untyped", 1, "Session"));
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, pc, "c", "Skill:Climb", "competence", 3, "Session"));
        Assert.Equal(4, ForkBonuses.Total(w, pc, "Skill:30"));
        Assert.Equal(3, ForkBonuses.Total(w, pc, "Skill:37"));
        // the climb check and the feint take the skill, with what was granted
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, pc, "d", "Trained:Climb", "untyped", 1, "Session"));
        pc.Abilities[NwRules.AbilityStr] = 6;             // -2: what the fallback on Strength would be
        int viaSkill = w.System<OpenWinter.Game.Skills.SkillSystem>().Bonus(pc, 37) - CreatureRules.LoadCheckPenalty(pc);
        Assert.Equal(viaSkill, ForkClimb.Bonus(w, pc));
        Assert.True(viaSkill >= 3 - 1);                                   // the granted +3 is in it, not Strength's -2
        // classic rules: none of it
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(-1, skills.Found("Climb"));
    }
}
