using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 780 (6): subtype and age requirements, subtypes for some base creatures only.</summary>
public class ForkTemplate780SubtypeRaceTests
{
    [DataFact]
    public void SubtypeTermsAndConditionalSubtypes()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var src = new MemorySource("template subtypes 780");
        src.Set(ResKey.Of(ForkTemplates.Table, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(
            "2DA V2.0\n\n  Label LA Kind Subtype\n0 Trollish 0 2 Extraplanar@Outsider;Cold\n\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var pc = f.Join("Trollish").Item1.Creature!;
        CreatureRules.EnsureInit(w, pc);
        Assert.False(ForkReq.Meets(w, pc, "subtype:Evil"));
        Assert.True(ForkReq.Meets(w, pc, "subtype:!Evil"));
        Assert.False(ForkReq.Meets(w, pc, "dragonage:6"));

        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Trollish"));
        Assert.True(ForkTemplates.AddsSubtype(w, pc, "Cold"));
        Assert.False(ForkTemplates.AddsSubtype(w, pc, "Extraplanar"));
        pc.Race = 20;   // outsider
        Assert.True(ForkTemplates.AddsSubtype(w, pc, "Extraplanar"));
        pc.Locals.Strings[ForkRaceGaps.SubtypeLocal] = "Evil";
        Assert.True(ForkReq.Meets(w, pc, "subtype:Evil"));
    }
}
