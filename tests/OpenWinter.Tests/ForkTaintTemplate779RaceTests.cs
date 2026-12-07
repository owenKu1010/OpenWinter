using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 779: which template taint gives, and the requirement words.</summary>
public class ForkTaintTemplate779RaceTests
{
    [DataFact]
    public void TaintNamesTheTemplateAndTheRequirements()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Tainted").Item1.Creature!;
        CreatureRules.EnsureInit(w, pc);
        Assert.False(ForkReq.Meets(w, pc, "corruption:1"));
        pc.Locals.Ints["OW_CORRUPTION"] = 3;
        Assert.True(ForkReq.Meets(w, pc, "corruption:1"));
        pc.Locals.Ints[ForkTemplates.TaintLostLocal] = 2;
        Assert.Null(ForkTemplates.TaintTemplate(w, pc));                    // one track only
        pc.Locals.Ints["OW_DEPRAVITY"] = 1;
        Assert.True(ForkReq.Meets(w, pc, "corruption:1;depravity:1"));
        Assert.Equal(ForkTemplates.TaintedRaver, ForkTemplates.TaintTemplate(w, pc));
        pc.Locals.Ints[ForkTemplates.TaintLostLocal] = 1;
        Assert.Equal(ForkTemplates.TaintedServant, ForkTemplates.TaintTemplate(w, pc));
    }
}
