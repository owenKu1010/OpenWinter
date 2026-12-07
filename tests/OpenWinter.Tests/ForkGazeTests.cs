using OpenWinter.Game.Combat;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 771: gaze attacks.</summary>
public class ForkGazeTests
{
    [DataFact]
    public void LookingAvertingAndShuttingEyesEachMeetTheGazeTheirOwnWay()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var gazer = f.Join("Ghost").Item1.Creature!;
        var victim = f.Join("Victim").Item1.Creature!;
        victim.Position = gazer.Position + new System.Numerics.Vector3(1, 0, 0);
        gazer.Locals.Strings[ForkGaze.ScriptLocal] = "zz_gaze";
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.False(ForkGaze.MustSave(w, gazer, victim));

        w.Module.Locals.Ints.Remove(SkillSystem.ClassicRulesVariable);
        // two player characters may count as friends, whose averted eyes give the half chance: the die says "caught"
        Assert.True(ForkGaze.MustSave(w, gazer, victim, _ => 0));
        ForkGaze.SetGuard(w, victim, ForkGaze.Avert);
        Assert.True(ForkGaze.MustSave(w, gazer, victim, _ => 0));
        Assert.False(ForkGaze.MustSave(w, gazer, victim, _ => 1));
        Assert.True(CombatVision.CanSee(w, victim, gazer));
        ForkGaze.SetGuard(w, victim, ForkGaze.Shut);
        Assert.False(ForkGaze.MustSave(w, gazer, victim, _ => 0));
        Assert.False(CombatVision.CanSee(w, victim, gazer));

        ForkGaze.SetGuard(w, victim, ForkGaze.Look);
        victim.Locals.Strings[ForkGaze.ScriptLocal] = "zz_gaze";   // its own kind
        Assert.False(ForkGaze.MustSave(w, gazer, victim, _ => 0));
        victim.Locals.Strings.Remove(ForkGaze.ScriptLocal);
        victim.Position = gazer.Position + new System.Numerics.Vector3(40, 0, 0);
        Assert.False(ForkGaze.MustSave(w, gazer, victim, _ => 0));
    }

    [DataFact]
    public void APlayerIsAskedBeforeTheFirstSaveAndEyesOpenOnLeaving()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var gazer = f.Join("Medusa").Item1.Creature!;
        var victim = f.Join("Hero").Item1.Creature!;
        victim.Position = gazer.Position + new System.Numerics.Vector3(1, 0, 0);
        gazer.Locals.Strings[ForkGaze.ScriptLocal] = "zz_gaze";

        ForkGaze.TurnBegins(w, victim, driven: true, _ => 0);
        Assert.False(gazer.Locals.Objects.ContainsKey(ForkGaze.TargetLocal));   // the question comes first
        Assert.True(ForkPrompt.AnswerChoice(victim, ForkPrompt.LastId, ForkGaze.Avert, false));
        Assert.Equal(ForkGaze.Avert, ForkGaze.Guard(w, victim));
        Assert.Equal(victim.Id, gazer.Locals.Objects[ForkGaze.TargetLocal]);

        victim.Position = gazer.Position + new System.Numerics.Vector3(40, 0, 0);
        ForkGaze.TurnBegins(w, victim, driven: true, _ => 0);
        Assert.Equal(ForkGaze.Look, ForkGaze.Guard(w, victim));
    }
}
