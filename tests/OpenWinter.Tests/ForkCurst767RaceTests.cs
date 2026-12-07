using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 767 item 3: a curst falls instead of dying, and remove curse destroys it.</summary>
public class ForkCurst767RaceTests
{
    [DataFact]
    public void ItFallsGetsUpOnItsCheckAndRemoveCurseDestroysIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Curst");
        var w = f.Server.World;
        var src = new MemorySource("curst 767");
        src.Set(ResKey.Of(ForkTemplates.Table, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(
            "2DA V2.0\n\n  Label LA Kind RemoveDC DownCheck RemoveKills\n0 Cursed 0 2 10+HD 20 1\n\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        Creature pc = session.Creature!;
        CreatureRules.EnsureInit(w, pc);
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Cursed"));

        pc.CurrentHitPoints = -30;
        Assert.True(ForkTemplates.Fall(w, pc, -1));
        Assert.True(ForkTemplates.IsDown(pc));
        Assert.False(pc.IsDead);
        Assert.Equal(0, pc.CurrentHitPoints);

        var templates = w.System<ForkTemplates>();
        ForkTemplates.DownStep(w, pc);                                   // not due yet
        Assert.True(ForkTemplates.IsDown(pc));
        pc.Locals.Strings[ForkTemplates.DownNextLocal] = "0";
        templates.Dice = _ => 20;
        pc.CurrentHitPoints = 0;
        ForkTemplates.DownStep(w, pc);
        bool made = 20 + pc.TotalLevel >= 20;
        Assert.Equal(!made, ForkTemplates.IsDown(pc));
        if (made) Assert.Equal(1, pc.CurrentHitPoints);

        Assert.Equal(1, ForkTemplates.RemoveByMagic(w, pc, "Cursed", 40, GameObject.InvalidId, 20));
        Assert.True(pc.IsDead || pc.CurrentHitPoints <= 0);
        Assert.False(ForkTemplates.Has(pc, "Cursed"));
    }
}
