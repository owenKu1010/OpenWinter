using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 780 (1): the vampire's coffin, home and familiar rules.</summary>
public class ForkTemplate780VampireRaceTests
{
    [DataFact]
    public void CoffinInvitationAndFamiliar()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var src = new MemorySource("template vampire 780");
        src.Set(ResKey.Of(ForkTemplates.Table, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(
            "2DA V2.0\n\n  Label LA Kind Weakness Coffin FamiliarOnly\n0 Vamp 0 2 water;invite;stake 1 bat;rat\n\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var pc = f.Join("Vamp").Item1.Creature!;
        CreatureRules.EnsureInit(w, pc);
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Vamp"));

        Assert.True(ForkTemplateVampire.FamiliarAllowed(w, pc, "nw_fm_bat"));
        Assert.False(ForkTemplateVampire.FamiliarAllowed(w, pc, "nw_fm_pixi"));
        Assert.False(ForkTemplateVampire.ToCoffin(w, pc));               // no coffin
        pc.Locals.Locations[ForkTemplateVampire.CoffinLocal] = pc.Location;
        pc.CurrentHitPoints = 0;
        Assert.True(ForkTemplateVampire.ToCoffin(w, pc));
        Assert.Equal(1, pc.CurrentHitPoints);
        Assert.False(ForkTemplateVampire.ToCoffin(w, pc));               // struck down again while it rests

        var home = pc.Area!;
        Assert.False(ForkTemplateVampire.Uninvited(w, pc, home));        // already inside
        Assert.True(ForkTemplateVampire.Weak(w, pc, "invite"));
        Assert.True(ForkTemplateVampire.Weak(w, pc, "stake"));
    }
}
