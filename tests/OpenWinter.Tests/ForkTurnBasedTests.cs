using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.SaveGames;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The scheduling core of turn-based combat: order, rounds, delaying, readying, action budgets, saving; and that it is off.</summary>
public class ForkTurnBasedTests
{
    sealed class Memory : ITurnFlags
    {
        readonly HashSet<int> _used = new();
        public bool Used(int cost) => _used.Contains(cost);
        public void Note(int cost)
        {
            _used.Add(cost);
            if (cost == TurnEconomy.FullRound) { _used.Add(TurnEconomy.Standard); _used.Add(TurnEconomy.Move); }
        }
        public void Clear() => _used.Clear();
    }

    /// <summary>1 rolls 20, 2 rolls 15, 3 rolls 10, 4 rolls 5: they act in that order.</summary>
    static ForkTurnOrder Four(params uint[] unaware)
    {
        var o = new ForkTurnOrder();
        o.Start(new uint[] { 1, 2, 3, 4 }.Select(id => (id, 0, !unaware.Contains(id))), new ScriptedDice(1, 20, 15, 10, 5));
        return o;
    }

    static uint Next(ForkTurnOrder o)
    {
        if (o.Current != 0) o.EndTurn();
        return o.NextTurn()?.Id ?? 0;
    }

    static string Turns(ForkTurnOrder o, int n) => string.Concat(Enumerable.Range(0, n).Select(_ => Next(o)));

    [Fact]
    public void HighestInitiativeFirstTheSameOrderEveryRound()
    {
        var o = new ForkTurnOrder();
        o.Start(new[] { (1u, 0, true), (2u, 5, true), (3u, 2, true) }, new ScriptedDice(1, 12, 10, 18));   // 12, 15, 20
        Assert.Equal("321321", Turns(o, 6));
        Assert.Equal(2, o.Round);
    }

    [Fact]
    public void TiesGoByModifierThenAnotherRoll()
    {
        var o = new ForkTurnOrder();
        o.Start(new[] { (1u, 1, true), (2u, 4, true) }, new ScriptedDice(1, 14, 11));                      // 15 each, +1 and +4
        Assert.Equal("21", Turns(o, 2));
        o.Start(new[] { (1u, 0, true), (2u, 0, true) }, new ScriptedDice(1, 9, 9, 7, 7, 3, 8));           // tied, tied again, 3 and 8
        Assert.Equal("21", Turns(o, 2));
    }

    [Fact]
    public void SurpriseRoundIsForTheAwareAndOnlyWhenSomeAreNot()
    {
        var o = Four(unaware: [1, 3]);
        Assert.True(o.SurpriseRound);
        Assert.Equal("24", Turns(o, 2));
        Assert.True(o.FlatFooted(1));
        Assert.False(o.FlatFooted(2));
        Assert.Equal("1234", Turns(o, 4));
        Assert.Equal(1, o.Round);
        Assert.False(o.FlatFooted(1));
        Assert.Equal(1, Four().Round);
        Assert.Equal(1, Four(unaware: [1, 2, 3, 4]).Round);
    }

    [Fact]
    public void EveryoneIsFlatFootedUntilItsFirstTurn()
    {
        var o = Four();
        Assert.True(o.FlatFooted(1));
        Next(o);
        Assert.False(o.FlatFooted(1));
        Assert.True(o.FlatFooted(2));
        o.Join(9, -10, new ScriptedDice(1, 1));
        Assert.True(o.FlatFooted(9));
        Assert.False(o.FlatFooted(77));      // not in the fight
    }

    [Fact]
    public void OnesTurnsAreSixSecondsApartWhoeverComesAndGoes()
    {
        var o = Four();
        Turns(o, 2);
        double second = o.Elapsed;
        Turns(o, 2);
        o.Join(5, 0, new ScriptedDice(1, 17));
        o.Join(6, 0, new ScriptedDice(1, 16));
        o.Leave(4);
        Assert.Equal("1562", Turns(o, 4));
        Assert.Equal(second + 6, o.Elapsed, 9);
        Assert.InRange(second, 0, 6);
    }

    [Fact]
    public void DelayedActsLaterInTheRoundAndStaysThere()
    {
        var o = Four();
        Next(o);
        Assert.True(o.Delay());
        Assert.Equal("2", Turns(o, 1));
        Assert.Null(o.ActDelayed(1));        // no interrupting
        o.EndTurn();
        Assert.Equal(1u, o.ActDelayed(1)!.Id);
        Assert.Equal("342134", Turns(o, 6));
    }

    [Fact]
    public void DelayedIntoTheNextRoundMovesUpAndLosesItsRegularTurn()
    {
        var o = Four();
        Turns(o, 3);
        Assert.True(o.Delay());              // 3 delays
        Assert.Equal("41", Turns(o, 2));
        o.EndTurn();
        Assert.Equal(3u, o.ActDelayed(3)!.Id);
        Assert.Equal("24", Turns(o, 2));     // not 3 again
        Assert.Equal("1324", Turns(o, 4));
    }

    [Fact]
    public void DelayedNeverTakenComesBackAtItsRegularTurn()
    {
        var o = Four();
        Next(o);
        o.Delay();
        Assert.Equal("2341", Turns(o, 4));
        o.EndTurn();
        Assert.Null(o.ActDelayed(1));        // it had its turn
        Assert.Equal("234", Turns(o, 3));
    }

    [Fact]
    public void ADelayedTurnAfterTheLastOfTheRoundStillBelongsToIt()
    {
        var o = Four();
        Next(o);
        o.Delay();
        Turns(o, 3);
        o.EndTurn();
        Assert.Equal(1u, o.ActDelayed(1)!.Id);
        Assert.Equal(1, o.Round);
        Assert.Equal("2341", Turns(o, 4));
    }

    [Fact]
    public void AReadiedActionInterruptsAndGoesAheadOfTheTriggerer()
    {
        var o = Four();
        Next(o);
        Assert.True(o.Ready(TurnEconomy.Standard, "spell"));
        Assert.Equal("23", Turns(o, 2));
        Assert.Equal(1u, o.Trigger(1, 3)!.Id);
        Assert.Equal((1u, 3u), (o.Current, o.Interrupted));
        o.EndTurn();
        Assert.Equal(3u, o.Current);         // goes on
        Assert.Equal("4", Turns(o, 1));
        Assert.Equal("2134", Turns(o, 4));
        Assert.Null(o.Trigger(1, 4));        // used up
    }

    [Fact]
    public void AReadiedActionInTheNextRoundCostsTheRegularTurn()
    {
        var o = Four();
        Turns(o, 3);
        o.Ready(TurnEconomy.Move, "");       // 3 readies
        Assert.Equal("41", Turns(o, 2));
        Assert.NotNull(o.Trigger(3, 1));
        o.EndTurn();
        Assert.Equal("24", Turns(o, 2));
        Assert.Equal("3124", Turns(o, 4));
    }

    [Fact]
    public void AReadiedActionNotTriggeredIsLostAtTheNextTurn()
    {
        var o = Four();
        Next(o);
        o.Ready(TurnEconomy.Standard, "");
        Assert.Equal("2341", Turns(o, 4));
        Assert.Null(o.Trigger(1, 2));
        Assert.False(o.Ready(TurnEconomy.FullRound, ""));
    }

    [Fact]
    public void LeavingOnOnesTurnEndsItAndAnInterruptedOneGoesOn()
    {
        var o = Four();
        Next(o);
        o.Leave(1);
        Assert.Equal(0u, o.Current);
        Assert.Equal("234", Turns(o, 3));
        Next(o);
        o.Ready(TurnEconomy.Standard, "");
        Next(o);
        o.Trigger(2, 3);
        o.Leave(2);
        Assert.Equal((3u, 0u), (o.Current, o.Interrupted));
        o.Leave(3);
        Assert.Equal("44", Turns(o, 2));
        o.Leave(4);
        Assert.Equal(0u, Next(o));
    }

    [Fact]
    public void SlotsStayApartHoweverOftenTheyAreHalved()
    {
        var o = Four();
        for (int i = 0; i < 200; i++)
        {
            uint id = Next(o);
            o.Delay();
            Next(o);
            o.EndTurn();
            o.ActDelayed(id);
            var slots = o.Entries.Select(e => e.Slot).ToList();
            Assert.Equal(4, slots.Distinct().Count());
            Assert.Equal(slots.Order(), slots);
            Assert.All(slots, s => Assert.InRange(s, 1e-9, 1 - 1e-9));
        }
    }

    // ---------------------------------------------------------------- budgets

    static (ForkTurnBudget, Memory) Turn(bool oneAction = false)
    {
        var b = new ForkTurnBudget();
        var f = new Memory();
        b.Begin(f, oneAction);
        return (b, f);
    }

    [Fact]
    public void AStandardAndAMoveOrTwoMovesOrAFullRound()
    {
        var (b, f) = Turn();
        Assert.Equal(TurnRefusal.None, b.Spend(f, TurnEconomy.Standard));
        Assert.Equal(TurnRefusal.Used, b.Spend(f, TurnEconomy.Standard));
        Assert.Equal(TurnRefusal.NeedsWholeRound, b.Check(f, TurnEconomy.FullRound));
        Assert.Equal(TurnRefusal.None, b.Spend(f, TurnEconomy.Move));
        Assert.Equal(TurnRefusal.Used, b.Spend(f, TurnEconomy.Move));
        Assert.Equal(TurnRefusal.None, b.Spend(f, TurnEconomy.Free));

        (b, f) = Turn();
        Assert.Equal(TurnRefusal.None, b.Spend(f, TurnEconomy.Move));
        Assert.Equal(TurnRefusal.None, b.Spend(f, TurnEconomy.Move));           // in the standard's place
        Assert.Equal(TurnRefusal.Used, b.Spend(f, TurnEconomy.Standard));

        (b, f) = Turn();
        Assert.Equal(TurnRefusal.None, b.Spend(f, TurnEconomy.FullRound));
        Assert.Equal(TurnRefusal.Used, b.Spend(f, TurnEconomy.Standard));
        Assert.Equal(TurnRefusal.Used, b.Spend(f, TurnEconomy.Move));
        Assert.Equal(TurnRefusal.None, b.Spend(f, TurnEconomy.Swift));
    }

    [Fact]
    public void OneActionInTheSurpriseRound()
    {
        var (b, f) = Turn(oneAction: true);
        Assert.Equal(TurnRefusal.OneActionOnly, b.Check(f, TurnEconomy.FullRound));
        Assert.Equal(30, b.Reach(f, 30));
        Assert.Equal(TurnRefusal.None, b.Spend(f, TurnEconomy.Standard));
        Assert.Equal(0, b.Reach(f, 30));
        Assert.Equal(TurnRefusal.OneActionOnly, b.Spend(f, TurnEconomy.Move));
        (b, f) = Turn(oneAction: true);
        Assert.Equal(TurnRefusal.None, b.Move(f, 20, 30));
        Assert.Equal(TurnRefusal.OneActionOnly, b.Spend(f, TurnEconomy.Standard));
        Assert.Equal(TurnRefusal.None, b.Move(f, 10, 30));                      // the rest of the same move
    }

    [Fact]
    public void ImmediateActionsTakeTheNextTurnsSwift()
    {
        var (b, f) = Turn();
        Assert.Equal(TurnRefusal.None, b.Spend(f, TurnEconomy.Immediate));      // own turn: the swift action
        Assert.Equal(TurnRefusal.Used, b.Spend(f, TurnEconomy.Swift));
        b.End();
        Assert.Equal(TurnRefusal.NotYourTurn, b.Spend(f, TurnEconomy.Standard));
        Assert.Equal(TurnRefusal.FlatFooted, b.Check(f, TurnEconomy.Immediate, flatFooted: true));
        Assert.Equal(TurnRefusal.None, b.Spend(f, TurnEconomy.Immediate));
        Assert.Equal(TurnRefusal.Used, b.Spend(f, TurnEconomy.Immediate));
        b.Begin(f);
        Assert.True(b.Untouched(f));
        Assert.Equal(TurnRefusal.Used, b.Spend(f, TurnEconomy.Swift));
        Assert.Equal(TurnRefusal.Used, b.Spend(f, TurnEconomy.Immediate));
        b.End();
        Assert.Equal(TurnRefusal.None, b.Spend(f, TurnEconomy.Immediate));      // after that turn, again
    }

    [Fact]
    public void MovementSpendsMoveActionsAndExcludesTheStep()
    {
        var (b, f) = Turn();
        Assert.Equal(60, b.Reach(f, 30));
        Assert.Equal(TurnRefusal.None, b.Move(f, 10, 30));
        Assert.Equal(TurnRefusal.None, b.Move(f, 20, 30));
        Assert.False(f.Used(TurnEconomy.Standard));
        Assert.Equal(TurnRefusal.AlreadyMoved, b.Step());
        Assert.Equal(TurnRefusal.TooFar, b.Move(f, 31, 30));
        Assert.Equal(TurnRefusal.None, b.Move(f, 1, 30));
        Assert.True(f.Used(TurnEconomy.Standard));

        (b, f) = Turn();
        Assert.Equal(TurnRefusal.None, b.Step());
        Assert.Equal(TurnRefusal.AlreadyStepped, b.Step());
        Assert.Equal(TurnRefusal.None, b.Step(allowed: 2));                     // Capricious Step
        Assert.Equal(TurnRefusal.AlreadyStepped, b.Move(f, 5, 30));
        Assert.Equal(TurnRefusal.None, b.Spend(f, TurnEconomy.Move));           // a move action that goes nowhere
        Assert.Equal(TurnRefusal.AlreadyStepped, b.MovingRound(f, 60));

        (b, f) = Turn();
        Assert.Equal(TurnRefusal.None, b.MovingRound(f, 60));                   // a charge
        Assert.Equal(TurnRefusal.AlreadyMoved, b.Step());
    }

    [Fact]
    public void AFullAttackIsDecidedAfterTheFirstAttack()
    {
        var (b, f) = Turn();
        Assert.Equal(TurnRefusal.NeedsWholeRound, b.FullAttack(f));
        Assert.Equal(TurnRefusal.None, b.Attack(f));
        Assert.Equal(TurnRefusal.None, b.Step());
        Assert.Equal(TurnRefusal.None, b.Spend(f, TurnEconomy.Swift));
        Assert.Equal(TurnRefusal.None, b.FullAttack(f));
        Assert.Equal(TurnRefusal.Used, b.Spend(f, TurnEconomy.Move));

        (b, f) = Turn();
        b.Attack(f);
        Assert.Equal(TurnRefusal.None, b.Move(f, 30, 30));                      // or a move instead
        Assert.Equal(TurnRefusal.AlreadyMoved, b.FullAttack(f));
        Assert.Equal(TurnRefusal.TooFar, b.Move(f, 1, 30));

        (b, f) = Turn();
        b.Move(f, 10, 30);
        b.Attack(f);
        Assert.Equal(TurnRefusal.AlreadyMoved, b.FullAttack(f));
    }

    [Fact]
    public void AReadiedActionIsThatOneActionAndAStepIfItHasntMoved()
    {
        var (b, f) = Turn();
        b.Spend(f, TurnEconomy.Standard);
        b.End();
        b.BeginReadied(TurnEconomy.Standard);
        Assert.Equal(TurnRefusal.NotReadied, b.Spend(f, TurnEconomy.Move));
        Assert.Equal(TurnRefusal.None, b.Step());
        Assert.Equal(TurnRefusal.None, b.Attack(f));
        Assert.Equal(TurnRefusal.NotReadied, b.Attack(f));
        Assert.Equal(TurnRefusal.OneActionOnly, b.FullAttack(f));

        (b, f) = Turn();
        b.Move(f, 30, 30);
        b.Spend(f, TurnEconomy.Standard);
        b.End();
        b.BeginReadied(TurnEconomy.Move);
        Assert.Equal(TurnRefusal.AlreadyMoved, b.Step());
        Assert.Equal(30, b.Reach(f, 30));
        Assert.Equal(TurnRefusal.None, b.Move(f, 30, 30));
        Assert.Equal(0, b.Reach(f, 30));
    }

    // ---------------------------------------------------------------- in a world

    static (Creature A, Creature B, ForkTurnBased Turns) Two(ModuleTransitionTests.Fixture f, bool on = true)
    {
        var a = f.Join("One").Session.Creature!;
        var b = f.Join("Two").Session.Creature!;
        var w = f.Server.World;
        if (on) w.Module.Locals.Ints[ForkTurnBased.Switch] = 1;
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 20, 1);
        return (a, b, w.System<ForkTurnBased>());
    }

    [DataFact]
    public void OffByDefaultAndUnderTheClassicRules()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, b, turns) = Two(f, on: false);
        var w = f.Server.World;
        Assert.False(ForkTurnBased.Enabled(w));
        TurnEconomy.Note(w, a, TurnEconomy.Swift);
        Assert.False(turns.Begin([(a, true), (b, true)]));
        w.System<CombatSystem>().EnterCombat(b);
        for (int i = 0; i < 100; i++) f.Server.Tick(.1f);
        Assert.Null(turns.Order);
        Assert.Null(turns.Advance());
        Assert.True(TurnEconomy.Used(a, TurnEconomy.Swift));      // nothing was touched
        w.Module.Locals.Ints[ForkTurnBased.Switch] = 1;
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.False(ForkTurnBased.Enabled(w));
        Assert.False(turns.Begin([(a, true), (b, true)]));
    }

    [DataFact]
    public void TheSwitchAloneChangesNothingYet()
    {
        (double Time, System.Numerics.Vector3 At, bool InCombat, double Defence) Run(bool on)
        {
            using var f = new ModuleTransitionTests.Fixture();
            var (a, _, turns) = Two(f, on);
            var w = f.Server.World;
            w.System<CombatSystem>().EnterCombat(a);
            a.Actions.Add(new MoveAction { Target = a.Position + new System.Numerics.Vector3(3, 0, 0) });
            int fired = 0;
            w.After(2, () => fired++);
            for (int i = 0; i < 50; i++) f.Server.Tick(.1f);
            Assert.Equal(1, fired);
            Assert.Null(turns.Order);
            return (w.Time, a.Position, a.InCombat, w.System<CombatSystem>().State(a).DefenceStart);
        }
        Assert.Equal(Run(false), Run(true));
    }

    [DataFact]
    public void AnEncounterSpendsThroughTurnEconomyAndEndsCleanly()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, b, turns) = Two(f);
        Assert.True(turns.Begin([(a, true), (b, true)]));
        Assert.False(turns.Begin([(a, true), (b, true)]));
        Assert.Same(a, turns.Advance());
        var budget = turns.Order!.Find(a.Id)!.Budget;
        Assert.Equal(TurnRefusal.None, budget.Spend(turns.FlagsOf(a), TurnEconomy.Standard));
        Assert.True(TurnEconomy.Used(a, TurnEconomy.Standard));
        Assert.False(turns.Delay());                              // has acted
        Assert.Same(b, turns.Advance());
        Assert.True(turns.Delay());
        Assert.Same(a, turns.Advance());
        Assert.False(TurnEconomy.Used(a, TurnEconomy.Standard));  // a new turn
        Assert.Equal(TurnRefusal.None, turns.Ready(TurnEconomy.Standard, "approach"));
        Assert.Same(b, turns.Advance());
        Assert.True(turns.Trigger(a, b));
        Assert.Equal(TurnRefusal.None, turns.Order.Find(a.Id)!.Budget.Attack(turns.FlagsOf(a)));
        Assert.Same(b, turns.Advance());                          // b's turn goes on
        Assert.Equal(TurnRefusal.None, turns.Order.Find(b.Id)!.Budget.Spend(turns.FlagsOf(b), TurnEconomy.Standard));
        b.IsDead = true;
        Assert.Null(turns.Advance());
        Assert.Null(turns.Order);
        Assert.False(TurnEconomy.Used(b, TurnEconomy.Standard));
    }

    [DataFact]
    public void TurningTheModeOffEndsTheEncounter()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, b, turns) = Two(f);
        Assert.True(turns.Begin([(a, true), (b, true)]));
        Assert.NotNull(turns.Advance());
        f.Server.World.Module.Locals.Ints.Remove(ForkTurnBased.Switch);
        Assert.Null(turns.Advance());
        Assert.Null(turns.Order);
    }

    [DataFact]
    public void AnEncounterIsSavedWithTheGame()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, b, turns) = Two(f);
        Assert.True(turns.Begin([(a, true), (b, false)]));
        Assert.Same(a, turns.Advance());
        turns.Order!.Find(a.Id)!.Budget.Move(turns.FlagsOf(a), 20, 30);
        turns.Order.Ready(TurnEconomy.Move, "spell");
        var snapshot = WorldSnapshot.Capture(f.Server.World, out _);

        using var g = new ModuleTransitionTests.Fixture();
        WorldSnapshot.Apply(g.Server.World, snapshot);
        var restored = g.Server.World.System<ForkTurnBased>();
        var order = restored.Order!;
        Assert.Equal((0, 0, a.Id, turns.Order.Cursor), (order.Round, order.FirstRound, order.Current, order.Cursor));
        Assert.Equal(turns.Order.Entries.Select(e => (e.Id, e.Total, e.Slot, e.Aware, e.Acted, e.TurnRound, e.Waiting)),
            order.Entries.Select(e => (e.Id, e.Total, e.Slot, e.Aware, e.Acted, e.TurnRound, e.Waiting)));
        var entry = order.Find(a.Id)!;
        Assert.Equal((TurnEconomy.Move, "spell"), (entry.ReadiedCost, entry.ReadiedTrigger));
        Assert.Equal((ForkTurnBudget.Limits.OneAction, 20f, 10f), (entry.Budget.Limit, entry.Budget.Moved, entry.Budget.MoveLeft));
        Assert.True(TurnEconomy.Used(g.Server.World.Get<Creature>(a.Id)!, TurnEconomy.Move));
    }
}
