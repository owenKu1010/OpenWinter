using System.Text.Json;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Society;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Turn-based combat and party control: the player gives her companions their orders on their turns, and ends turns herself.</summary>
public class ForkPartyTurnsTests
{
    static Creature Companion(World w, Creature master)
    {
        var c = w.Creatures.FromBlueprint("nw_fm_bat01")!;
        c.Scripts.Clear(); w.AddToArea(c, master.Area!, master.Position, 0);
        c.MaxHitPoints = c.CurrentHitPoints = 500;
        AssociateService.Add(w, master, c, AssociateService.Henchman); return c;
    }

    static void Request(LoopbackConnection client, string kind, object? data = null) =>
        client.Send(new ClientRequestMessage { Kind = kind, Json = JsonSerializer.Serialize(data ?? new { }) }.Write());

    static void Run(World w, double seconds) { for (int i = 0; i < (int)Math.Round(seconds * 10); i++) w.Step(0.1f); }

    static void ToTurn(World w, ForkTurnBased turns, Creature who)
    {
        for (int i = 0; i < 8 && turns.Order!.Current != who.Id; i++)
        {
            turns.EndTurn(w.Get<Creature>(turns.Order.Current)!);
            w.Step(0.1f);
        }
        Assert.Equal(who.Id, turns.Order!.Current);
    }

    static bool CanEnd(World w, Creature pc) => w.System<ForkStatus>().Rows(pc).Own.Any(r => r.Id == ForkTurnBased.TurnRow);

    [DataFact]
    public void ACompanionsTurnIsHersAndHerOwnCharactersTurnBringsHerBack()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (s, client) = f.Join("Alice"); var a = s.Creature!; var b = f.Join("Two").Session.Creature!; var w = f.Server.World;
        a.MaxHitPoints = a.CurrentHitPoints = 500; b.MaxHitPoints = b.CurrentHitPoints = 500;
        var hench = Companion(w, a);
        ForkPartyControl.Choose(w, true);
        w.Module.Locals.Ints[ForkTurnBased.Switch] = 1;
        w.Factions.SetPersonal(a, b, 0); w.Factions.SetPersonal(b, a, 0);
        var turns = w.System<ForkTurnBased>(); var combat = w.System<CombatSystem>();
        Assert.True(turns.Begin([(a, true), (hench, true), (b, true)]));
        Run(w, 0.2);
        ToTurn(w, turns, b);
        combat.Attack(hench, b);                            // what its AI queued while it stood: dropped when she takes over

        ToTurn(w, turns, hench);
        Assert.Same(hench, s.Creature);
        Assert.DoesNotContain(hench.Actions, x => x is AttackAction);
        Run(w, 30);                                          // it waits for her orders
        Assert.Equal(hench.Id, turns.Order!.Current);
        Assert.True(w.ActGates.Holds(a));
        Assert.True(CanEnd(w, hench));
        Request(client, "status-act", new { act = ForkTurnBased.EndTurnAct, id = ForkTurnBased.TurnRow });
        f.Server.Tick(.01f);
        Assert.NotEqual(hench.Id, turns.Order!.Current);

        ToTurn(w, turns, a);
        Assert.Same(a, s.Creature);
        Run(w, 30);
        Assert.Equal(a.Id, turns.Order!.Current);

        ToTurn(w, turns, hench);
        Assert.True(w.System<ForkPartyControl>().Release(s));   // she looks elsewhere in its turn: still hers
        Run(w, 5);
        Assert.Equal(hench.Id, turns.Order!.Current);
        Assert.True(CanEnd(w, a));

        ToTurn(w, turns, b);
        Assert.False(CanEnd(w, s.Creature!));                  // another player's turn

        ToTurn(w, turns, hench);
        Assert.Same(hench, s.Creature);
        turns.End();
        Run(w, 0.2);
        Assert.Same(a, s.Creature);                            // what she had before the fight
    }

    [DataFact]
    public void ACompanionLeftToTheComputerTakesItsOwnTurns()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (s, client) = f.Join("Alice"); var a = s.Creature!; var b = f.Join("Two").Session.Creature!; var w = f.Server.World;
        var hench = Companion(w, a);
        ForkPartyControl.Choose(w, true);
        Assert.Null(ForkPartyControl.TurnSetting(w, a, hench));                 // no turns, nothing to choose
        w.Module.Locals.Ints[ForkTurnBased.Switch] = 1;
        Assert.False(ForkPartyControl.TurnSetting(w, a, hench));
        Assert.Null(ForkPartyControl.TurnSetting(w, b, hench));                 // not b's companion
        Request(client, "party-control-turns", new { target = hench.Id, computer = true });
        f.Server.Tick(.01f);
        Assert.True(ForkPartyControl.TurnSetting(w, a, hench));
        w.Factions.SetPersonal(a, b, 0); w.Factions.SetPersonal(b, a, 0);
        var turns = w.System<ForkTurnBased>();
        Assert.True(turns.Begin([(a, true), (hench, true), (b, true)]));
        Run(w, 0.2);
        ToTurn(w, turns, a);
        for (int i = 0; i < 3 && turns.Order!.Current != hench.Id; i++) { turns.EndTurn(w.Get<Creature>(turns.Order.Current)!); }
        Assert.Equal(hench.Id, turns.Order!.Current);
        Assert.Same(a, s.Creature);
        Assert.False(CanEnd(w, a));
        Run(w, 1);
        Assert.NotEqual(hench.Id, turns.Order!.Current);
    }

    [DataFact]
    public void WithoutPartyControlAPlayerStillEndsHerTurnAndACompanionActsAlone()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (s, client) = f.Join("Alice"); var a = s.Creature!; var b = f.Join("Two").Session.Creature!; var w = f.Server.World;
        var hench = Companion(w, a);
        w.Module.Locals.Ints[ForkTurnBased.Switch] = 1;
        w.Factions.SetPersonal(a, b, 0); w.Factions.SetPersonal(b, a, 0);
        var turns = w.System<ForkTurnBased>();
        Assert.True(turns.Begin([(a, true), (hench, true), (b, true)]));
        Run(w, 0.2);
        ToTurn(w, turns, a);
        Assert.True(CanEnd(w, a));
        Assert.False(CanEnd(w, b));
        Request(client, "status-act", new { act = ForkTurnBased.EndTurnAct, id = ForkTurnBased.TurnRow });
        f.Server.Tick(.01f);
        Assert.NotEqual(a.Id, turns.Order!.Current);
        Assert.False(turns.Awaited(hench));
        Assert.Same(a, s.Creature);
    }
}
