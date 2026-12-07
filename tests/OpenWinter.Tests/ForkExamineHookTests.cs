using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 641: the scripts that run when a creature is examined.</summary>
public class ForkExamineHookTests
{
    [DataFact]
    public void TheCreaturesAndTheModulesScriptsRunOnceEach()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var viewer = f.Join("Looker").Item1.Creature!;
        var seen = f.Join("Marked").Item1.Creature!;
        var w = f.Server.World;
        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        Assert.Empty(ForkExamineHook.Scripts(w, seen));
        Assert.Equal("", ForkExamineHook.Note(w, viewer, seen));
        seen.Locals.Strings[ForkExamineHook.ScriptLocal] = "rune_look; extra";
        w.Module.Locals.Strings[ForkExamineHook.ScriptLocal] = "EXTRA;module_look";
        Assert.Equal(new[] { "rune_look", "extra", "module_look" }, ForkExamineHook.Scripts(w, seen));
        Assert.Equal("", ForkExamineHook.Note(w, viewer, seen));   // scripts that leave no note
        Assert.False(viewer.Locals.Objects.ContainsKey(ForkExamineHook.Examinee));
    }
}
