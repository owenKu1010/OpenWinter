using System.Text.Json;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Society;
using OpenWinter.Game.Spells;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Party control, requests 188 and 191: what asks "is this a player" tells the player's own character from the
/// companion she drives, and a creature she dominated takes her orders while she drives it.
/// </summary>
public class ForkDrivenTests
{
    static Creature Companion(World w, Creature master, int type = AssociateService.Henchman)
    {
        var c = w.Creatures.FromBlueprint("nw_fm_bat01")!;
        c.Scripts.Clear(); w.AddToArea(c, master.Area!, master.Position, 0);
        AssociateService.Add(w, master, c, type); return c;
    }

    /// <summary>A creature with no immunities of its own (the bat's hide wards its mind).</summary>
    static Creature Plain(World w, Creature near)
    {
        var c = new Creature { Tag = "plain", Faction = 1, CurrentHitPoints = 8, MaxHitPoints = 8 };
        w.AddToArea(c, near.Area!, near.Position, 0); return c;
    }

    static List<string> Kinds(LoopbackConnection client) => ModuleTransitionTests.Fixture.Drain(client).Select(x => new MessageReader(x))
        .Where(r => r.Type == MessageType.Notify).Select(NotifyMessage.Read).Select(n => n.Kind).ToList();

    [DataFact]
    public void WhatHerOwnCharacterIsToldReachesHerWhileSheDrivesACompanion()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, client) = f.Join("Alice");
        var w = f.Server.World; var master = s.Creature!; var a = Companion(w, master);
        var control = w.System<FamiliarPossession>();
        Assert.True(control.ControlCompanion(s, a));
        Assert.Same(master, FamiliarPossession.Own(a)); Assert.Same(master, FamiliarPossession.Own(master));
        Assert.True(FamiliarPossession.Driven(a)); Assert.False(FamiliarPossession.Driven(master));
        Kinds(client);
        w.Output!.Notify("probe-own", master, new { }, master);
        w.Output.Notify("probe-other", a, new { }, master);
        var kinds = Kinds(client);
        Assert.Contains("probe-own", kinds); Assert.Contains("probe-other", kinds);
        control.Release(s);

        // A possessed familiar's master is told nothing, as before.
        var familiar = Companion(w, master, AssociateService.Familiar);
        Assert.True(control.Possess(s, familiar));
        Assert.Same(familiar, FamiliarPossession.Own(familiar)); Assert.False(FamiliarPossession.Driven(familiar));
        Kinds(client);
        w.Output.Notify("probe-own", master, new { }, master);
        Assert.DoesNotContain("probe-own", Kinds(client));
    }

    [DataFact]
    public void TheRestButtonRestsHerOwnCharacterNotTheCompanion()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, _) = f.Join("Alice");
        var w = f.Server.World; var master = s.Creature!; var a = Companion(w, master);
        Assert.True(w.System<FamiliarPossession>().ControlCompanion(s, a));
        ClientRequests.Handle(w, a, "rest", "{}");
        Assert.DoesNotContain(a.Actions, x => x is RestAction);
        Assert.Contains(master.Actions, x => x is RestAction);
    }

    [DataFact]
    public void DrivingOneCompanionSheStillOrdersTheOthers()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, _) = f.Join("Alice");
        var w = f.Server.World; var master = s.Creature!; var a = Companion(w, master); var b = Companion(w, master);
        Assert.False(AssociateService.CommandableBy(w, a, b));
        Assert.True(w.System<FamiliarPossession>().ControlCompanion(s, a));
        Assert.True(AssociateService.CommandableBy(w, a, b));
        Assert.True(AssociateService.CommandableBy(w, master, b));
    }

    [DataFact]
    public void ACreatureSheDominatedTakesHerOrdersWhileSheDrivesIt()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, _) = f.Join("Alice");
        var w = f.Server.World; var master = s.Creature!;
        var thrall = Plain(w, master);
        var k = EffectConstants.Of(w); var effects = w.System<EffectSystem>(); var control = w.System<FamiliarPossession>();
        var domination = new Effect { Type = k["EFFECT_TYPE_DOMINATED"], Creator = master.Id };
        effects.Apply(domination, k.Permanent, thrall, 0);
        Assert.Equal(AssociateService.Dominated, thrall.AssociateType);
        Assert.False(thrall.Commandable);
        Assert.True(control.DrivableBy(s, thrall));

        Assert.True(control.ControlCompanion(s, thrall));
        Assert.True(thrall.Commandable);
        // A stun still holds it, and its end does not hand the lock back to the domination.
        var stun = new Effect { Type = k["EFFECT_TYPE_STUNNED"], Creator = master.Id };
        effects.Apply(stun, k.Temporary, thrall, 60);
        Assert.False(thrall.Commandable);
        Assert.Equal(1, effects.RemoveWhere(thrall, e => e.Type == stun.Type)); f.Server.Tick(.01f);
        Assert.True(thrall.Commandable);

        // Let go: the domination locks it again.
        control.Release(s);
        Assert.False(thrall.Commandable);
        // Stunned as well, it is not hers to drive.
        effects.Apply(new Effect { Type = k["EFFECT_TYPE_STUNNED"], Creator = master.Id }, k.Temporary, thrall, 60);
        Assert.False(control.DrivableBy(s, thrall));
    }

    [DataFact]
    public void AnothersDominationIsNoneOfHers()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, _) = f.Join("Alice");
        var w = f.Server.World; var master = s.Creature!; var a = Plain(w, master);
        AssociateService.Add(w, master, a, AssociateService.Henchman);
        var lord = Plain(w, master);
        var k = EffectConstants.Of(w); var control = w.System<FamiliarPossession>();
        Assert.True(control.ControlCompanion(s, a));
        w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_DOMINATED"], Creator = lord.Id }, k.Permanent, a, 0);
        Assert.False(a.Commandable);
        control.Release(s);
        Assert.False(control.DrivableBy(s, a));
    }
}
