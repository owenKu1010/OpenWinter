using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 672, the rest: players rise again, ghostly gear, enslaved spawn, presented wards and running water.</summary>
public class ForkRequest672MoreTests
{
    static (ModuleTransitionTests.Fixture F, World W, Creature Pc, Creature C) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Mind");
        var w = f.Server.World;
        var source = new MemorySource("r672m");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes(("2DA V2.0\n\n" + text).Replace("\n", "\r\n")));
        Table(ForkTemplates.Table,
            "    Label  Weakness  GhostGear\n" +
            "0   vamp   holy      ****\n" +
            "1   ghost  ****      1\n");
        Table(ForkRebirth.Table,
            "   Template Days DC Anchor Home Hours PCHours PCShortHours\n" +
            "0  vamp     1    0  ****   **** 1     2       5\n");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        var c = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(c, pc.Area!, pc.Position, 0);
        CreatureRules.EnsureInit(w, c);
        return (f, w, pc, c);
    }

    [DataFact]
    public void APlayersCharacterIsRaisedWhenItsTimeIsUp()
    {
        var (f, w, pc, _) = Setup(); using var __ = f;
        ForkTemplates.ApplyStage(w, pc, "vamp");
        pc.IsDead = true;
        ForkRebirth.Died(w, pc);
        Assert.Equal(2, ForkRebirth.Hours(w, pc));
        pc.Locals.Strings[ForkRebirth.AtLocal] = "0";                 // the time is up
        var rule = w.System<ForkRebirth>();
        rule.Step(10); rule.Step(10);
        Assert.False(pc.IsDead);
        Assert.Equal(1, pc.CurrentHitPoints);
        Assert.False(pc.Locals.Strings.ContainsKey(ForkRebirth.AtLocal));
    }

    [DataFact]
    public void TheQuickRebirthRuleShortensAPlayersWait()
    {
        var (f, w, pc, _) = Setup(); using var __ = f;
        w.PnpOff3Choice = 1 << ((int)PnpRule.PlayerQuickRebirth - 64);
        ForkTemplates.ApplyStage(w, pc, "vamp");
        pc.IsDead = true;
        ForkRebirth.Died(w, pc);
        Assert.Equal(5, ForkRebirth.Hours(w, pc));
    }

    [DataFact]
    public void GhostlyGearIsOnlyGhostlyWhileTheCreatureIsIncorporeal()
    {
        var (f, w, _, c) = Setup(); using var __ = f;
        ForkTemplates.ApplyStage(w, c, "ghost");
        Assert.False(ForkIncorporeal.GhostGear(w, c));
        c.Locals.Ints[ForkIncorporeal.Local] = 1;
        Assert.True(ForkIncorporeal.GhostGear(w, c));
        ForkTemplates.Remove(w, c, "ghost");
        Assert.False(ForkIncorporeal.GhostGear(w, c));
    }

    [DataFact]
    public void APresentedSymbolHoldsOffTheWeakAndMarkedWaterRuns()
    {
        var (f, w, pc, c) = Setup(); using var __ = f;
        ForkTemplates.ApplyStage(w, c, "vamp");
        var symbol = new Item { BaseItem = 24 };
        Assert.Equal(0, ForkTemplateVampire.Present(w, pc, symbol, c));
        symbol.Locals.Strings[ForkTemplateVampire.WardLocal] = "holy";
        Assert.Equal(1, ForkTemplateVampire.Present(w, pc, symbol, c));
        Assert.True(ForkTemplateVampire.WardedFrom(w, c, pc.Id));

        Assert.False(ForkTemplateVampire.InRunningWater(c));
        c.Locals.Ints[ForkTemplateVampire.InWaterLocal] = 1;
        Assert.True(ForkTemplateVampire.InRunningWater(c));
    }

    [DataFact]
    public void AVampireThatShiesOutOfRunningWaterComesBackFacingTheWayItDid()
    {
        var (f, w, pc, c) = Setup(); using var __ = f;
        ForkTemplates.ApplyStage(w, c, "vamp");
        var system = w.System<ForkTemplateVampire>();
        c.Facing = MathF.PI / 2;                                           // radians: north
        var dry = c.Position;
        system.Shy(c);                                                     // dry ground: it remembers where it stood
        c.Position = dry + new System.Numerics.Vector3(2, 0, 0);
        c.MoveDirection = new System.Numerics.Vector3(1, 0, 0);
        c.Locals.Ints[ForkTemplateVampire.InWaterLocal] = 1;
        system.Shy(c);
        Assert.True(System.Numerics.Vector3.Distance(c.Position, dry) < 0.5f);
        Assert.Equal(90f, c.FacingDegrees, 1);
    }
}
