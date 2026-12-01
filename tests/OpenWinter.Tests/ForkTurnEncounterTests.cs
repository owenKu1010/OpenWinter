using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.SaveGames;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Turn-based combat, stage 3: the rule clock during an encounter and who is in one.</summary>
public class ForkTurnEncounterTests
{
    static (Creature A, Creature B, ForkTurnBased Turns) Two(ModuleTransitionTests.Fixture f)
    {
        var a = f.Join("One").Session.Creature!;
        var b = f.Join("Two").Session.Creature!;
        var w = f.Server.World;
        w.Module.Locals.Ints[ForkTurnBased.Switch] = 1;
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 20, 1);
        return (a, b, w.System<ForkTurnBased>());
    }

    static void Run(World w, double seconds) { for (int i = 0; i < (int)Math.Round(seconds / 0.05); i++) w.Step(0.05f); }

    [DataFact]
    public void WithoutAnEncounterTheRuleClockRunsWithTime()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (_, _, turns) = Two(f);
        var w = f.Server.World;
        double t = w.Time, r = w.RuleTime;
        Run(w, 2);
        Assert.Equal(w.Time - t, w.RuleTime - r, 5);
        Assert.Equal(w.RuleTime, turns.RuleTarget);
    }

    [DataFact]
    public void TheRuleClockStandsAtTheTurnUnderWayAndARoundIsSixSeconds()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, b, turns) = Two(f);
        var w = f.Server.World;
        bool fired = false;
        Assert.True(turns.Begin([(a, true), (b, true)]));
        double start = w.RuleTime, time = w.Time;
        w.After(6.0, () => fired = true);
        Run(w, 3);                                   // nobody's turn yet: held
        Assert.Equal(start, w.RuleTime, 5);
        Assert.True(w.Time > time + 2.9);

        var first = turns.Advance()!;
        Run(w, 10);                                  // however long the turn takes, the rules stand at its moment
        double at = w.RuleTime;
        Assert.Equal(start + turns.Order!.Elapsed, at, 4);
        var second = turns.Advance()!;
        Assert.NotSame(first, second);
        Run(w, 1);
        Assert.True(w.RuleTime > at && w.RuleTime < at + 6);
        Assert.False(fired);
        Assert.Same(first, turns.Advance());         // the same one again: exactly a round later
        Run(w, 1);
        Assert.Equal(at + ForkTurnOrder.RoundSeconds, w.RuleTime, 4);
        Assert.True(fired);                          // a six-second timer set at the start is due within the second round

        turns.End();
        double r = w.RuleTime;
        Run(w, 1);
        Assert.Equal(r + 1, w.RuleTime, 4);          // real time again, from where the rules stood
    }

    [DataFact]
    public void ASavedEncounterKeepsItsClock()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, b, turns) = Two(f);
        var w = f.Server.World;
        Run(w, 1);
        Assert.True(turns.Begin([(a, true), (b, true)]));
        turns.Advance(); turns.Advance();
        Run(w, 1);
        var snapshot = WorldSnapshot.Capture(w, out _);

        using var g = new ModuleTransitionTests.Fixture();
        WorldSnapshot.Apply(g.Server.World, snapshot);
        var restored = g.Server.World.System<ForkTurnBased>();
        Assert.Equal(turns.RuleTarget, restored.RuleTarget, 4);
        double r = g.Server.World.RuleTime;
        Run(g.Server.World, 1);
        Assert.Equal(r, g.Server.World.RuleTime, 4);  // still held after loading
    }

    [DataFact]
    public void WhoIsInTheFight()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, b, turns) = Two(f);
        var w = f.Server.World;
        var ally = f.Join("Three").Session.Creature!;       // b's friend, near b
        var far = f.Join("Four").Session.Creature!;         // b's friend, too far
        var lurker = f.Join("Five").Session.Creature!;      // a's enemy that a doesn't perceive but that sees a
        var hidden = f.Join("Six").Session.Creature!;       // a's enemy, nobody perceives anybody
        var bystander = f.Join("Seven").Session.Creature!;  // neutral
        var all = new[] { a, b, ally, far, lurker, hidden, bystander };
        foreach (var x in all) foreach (var y in all) if (x != y) w.Factions.SetPersonal(x, y, 50);
        foreach (var x in all) { x.Society.Seen.Clear(); x.Society.Heard.Clear(); }
        void Enemies(Creature x, Creature y) { w.Factions.SetPersonal(x, y, 0); w.Factions.SetPersonal(y, x, 0); }
        void Friends(Creature x, Creature y) { w.Factions.SetPersonal(x, y, 100); w.Factions.SetPersonal(y, x, 100); }
        Enemies(a, b); Enemies(a, lurker); Enemies(a, hidden);
        Friends(b, ally); Friends(b, far);
        a.Position = b.Position = bystander.Position = new Vector3(10, 10, 0);
        ally.Position = b.Position + new Vector3(20, 0, 0);
        far.Position = b.Position + new Vector3(0, ForkTurnBased.AllyRange + 25, 0);
        a.Society.Seen.Add(b.Id);
        lurker.Society.Heard.Add(a.Id);

        var found = turns.Gather(a, b);
        Assert.Equal(new[] { a.Id, b.Id, ally.Id, lurker.Id }.Order(), found.Select(x => x.Creature.Id).Order());
        Assert.True(found.Single(x => x.Creature == a).Aware);
        Assert.False(found.Single(x => x.Creature == b).Aware);        // b perceives no enemy: surprised
        Assert.True(found.Single(x => x.Creature == lurker).Aware);
        Assert.False(found.Single(x => x.Creature == ally).Aware);     // it has no enemy among them that it perceives

        Assert.True(turns.Begin(a, b));
        Assert.True(turns.Order!.SurpriseRound);
        Assert.Equal(4, turns.Order.Entries.Count);
    }
}
