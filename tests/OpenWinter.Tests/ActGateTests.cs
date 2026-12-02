using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// World.ActGates (single objects held from acting, their held time not counted) and what CombatSystem opens for
/// turn-based combat: CombatEntered / CombatLeft, round boundaries driven from outside, Initiative.
/// </summary>
public class ActGateTests
{
    const int Fighter = 4, Longsword = 1, ImprovedInitiative = 377;

    sealed class Quiet : IWorldOutput
    {
        public readonly List<uint> Swings = new();
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public readonly List<string> Messages = new();
        public void SendMessage(Creature pc, string text) => Messages.Add(text);
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null)
        {
            if (kind == "attack") Swings.Add((uint)data.GetType().GetProperty("attacker")!.GetValue(data)!);
        }
        public int By(Creature c) => Swings.Count(id => id == c.Id);
    }

    sealed class Fx
    {
        public required World W;
        public required Area Area;
        public required CombatSystem Combat;
        public required Quiet Output;
        public void Run(double seconds) { for (int i = 0; i < (int)Math.Round(seconds * 10); i++) W.Step(0.1f); }
    }

    static Fx Make(bool scripts = false)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        var output = new Quiet();
        w.Output = output;
        if (scripts) w.EnableScripts();
        w.Register(w.Module);
        var area = new Area { ResRef = "gate_area", Tag = "gate_area" };
        w.Register(area);
        w.Areas.Add(area);
        w.Factions.SetFactionReputation(FactionTable.Hostile, FactionTable.Defender, 0);
        w.Factions.SetFactionReputation(FactionTable.Defender, FactionTable.Hostile, 0);
        return new Fx { W = w, Area = area, Combat = w.System<CombatSystem>(), Output = output };
    }

    static Creature Make(Fx f, int level, Vector3 pos, int faction = FactionTable.Defender, int dex = 10, params int[] feats)
    {
        var c = f.W.Creatures.FromTemplate(new GffStruct());
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = level });
        c.Race = 6;
        c.Abilities[1] = dex;
        c.MaxHitPoints = c.CurrentHitPoints = 5000;
        c.Faction = faction;
        c.Feats.AddRange([44, 45, 46]);
        c.Feats.AddRange(feats);
        f.W.Register(c);
        CreatureRules.EnsureInit(f.W, c);
        c.Size = 3;
        f.W.AddToArea(c, f.Area, pos, 0);
        var sword = new Item { BaseItem = Longsword, StackSize = 1, ResRef = "gate_sword", Tag = "gate_sword" };
        f.W.Register(sword);
        c.Equipment[EquipSlot.RightHand] = sword;
        sword.Possessor = c.Id;
        return c;
    }

    /// <summary>A level 11 fighter (three attacks a round) beside a level 1 one that fights back.</summary>
    static (Fx F, Creature A, Creature T) Fight()
    {
        var f = Make();
        var a = Make(f, 11, new Vector3(10, 10, 0));
        var t = Make(f, 1, new Vector3(11, 10, 0), FactionTable.Hostile);
        return (f, a, t);
    }

    [DataFact]
    public void AHeldAttackerDoesNotSwingAndItsRoundGoesOnWhereItStopped()
    {
        var (f, a, t) = Fight();
        bool hold = false;
        f.W.ActGates.Add(o => hold && o == a ? ActHold.Hold : ActHold.None);
        f.Combat.Attack(a, t);
        f.Combat.Attack(t, a);
        f.Run(1.0);
        Assert.Equal(1, f.Output.By(a));
        int foe = f.Output.By(t);

        hold = true;
        f.Run(20);
        Assert.Equal(1, f.Output.By(a));
        Assert.True(f.Output.By(t) >= foe + 3);          // the other one fights on, and hits a held creature all the same
        Assert.True(a.InCombat);
        Assert.Equal(20, f.W.ActGates.Held(a), 3);
        Assert.Equal(0, f.W.ActGates.Held(t));

        // Let go, the second swing comes when it was due (about 1.95 s into the round), not at once and not after a new round.
        hold = false;
        f.Run(0.5);
        Assert.Equal(1, f.Output.By(a));
        f.Run(0.7);
        Assert.Equal(2, f.Output.By(a));
        f.Run(1.9);
        Assert.Equal(3, f.Output.By(a));
    }

    [DataFact]
    public void AHeldQueueWaitsAndItsWaitDoesNotCountTheHeldTime()
    {
        var f = Make();
        var c = Make(f, 1, new Vector3(10, 10, 0));
        bool hold = false;
        f.W.ActGates.Add(o => hold && o == c ? ActHold.Hold : ActHold.None);
        c.Actions.Add(new WaitAction { Remaining = 2 });
        f.Run(1);
        hold = true;
        f.Run(10);
        Assert.Single(c.Actions);
        hold = false;
        f.Run(0.7);
        Assert.Single(c.Actions);
        f.Run(0.5);
        Assert.Empty(c.Actions);

        // Orders still reach a held creature.
        hold = true;
        c.Actions.Add(new WaitAction { Remaining = 2 });
        f.Run(1);
        ActionQueues.Clear(f.W, c);
        Assert.Empty(c.Actions);
    }

    [DataFact]
    public void AHeldCreatureStaysWhereItIsAndWalksOnWhenLetGo()
    {
        var f = Make();
        f.Area.Walkmesh.Add(new(0, 0, 0), new(40, 0, 0), new(40, 40, 0), 4, true);
        f.Area.Walkmesh.Add(new(0, 0, 0), new(40, 40, 0), new(0, 40, 0), 4, true);
        var c = Make(f, 1, new Vector3(10, 10, 0));
        var free = Make(f, 1, new Vector3(10, 20, 0));
        bool hold = true;
        f.W.ActGates.Add(o => hold && o == c ? ActHold.Hold : ActHold.None);
        c.Actions.Add(new MoveAction { Target = new Vector3(16, 10, 0), Range = 0.1f });
        free.Actions.Add(new MoveAction { Target = new Vector3(16, 20, 0), Range = 0.1f });
        f.Run(3);
        Assert.Equal(new Vector3(10, 10, 0), c.Position);
        Assert.Single(c.Actions);
        Assert.True(free.Position.X > 12);
        hold = false;
        f.Run(3);
        Assert.True(c.Position.X > 12);
    }

    [DataFact]
    public void TheHeartbeatIsHeldOnlyWhenAsked()
    {
        var f = Make(scripts: true);
        var c = Make(f, 1, new Vector3(10, 10, 0));
        var other = Make(f, 1, new Vector3(20, 10, 0));
        c.Scripts["ScriptHeartbeat"] = other.Scripts["ScriptHeartbeat"] = "gate_none";
        var hold = ActHold.Hold | ActHold.Heartbeat;
        f.W.ActGates.Add(o => o == c ? hold : ActHold.None);
        f.Run(1);
        Assert.True(c.NextHeartbeat < 0);
        Assert.True(other.NextHeartbeat >= 0);
        Assert.Equal(hold, f.W.ActGates.Now(c));
        hold = ActHold.Hold;
        f.Run(0.2);
        Assert.True(c.NextHeartbeat >= 0);
    }

    [DataFact]
    public void WithoutAGateNothingIsHeld()
    {
        var (f, a, t) = Fight();
        f.Combat.Attack(a, t);
        f.Run(6.2);
        Assert.Equal(4, f.Output.By(a));
        Assert.Equal(0, f.W.ActGates.Count);
        Assert.Equal(0, f.W.ActGates.Held(a));
        Assert.Equal(f.W.GameTime, f.W.ActionClock(a), 6);
    }

    [DataFact]
    public void EnteringAndLeavingCombatAreTold()
    {
        var (f, a, t) = Fight();
        var entered = new List<(Creature Who, GameObject? Foe)>();
        var left = new List<Creature>();
        f.Combat.CombatEntered += (who, foe) => entered.Add((who, foe));
        f.Combat.CombatLeft += left.Add;
        f.Combat.Attack(a, t);
        Assert.Equal([(a, (GameObject?)t)], entered);
        f.Run(1);
        Assert.Equal([(a, (GameObject?)t), (t, a)], entered);      // the one attacked, at the first swing
        f.Run(6);
        Assert.Equal(2, entered.Count);                              // once each
        f.Combat.Stop(a);
        Assert.Equal([a], left);
        Assert.False(a.InCombat);
        f.Run(12);                                                   // the hostility runs out for the other one
        Assert.Equal([a, t], left);

        // Scripted hostility (a harmful spell's event, scripted damage) counts too, for both sides.
        entered.Clear();
        f.Combat.RecordScriptHostility(a, t, f.W.Time);
        Assert.Equal([(a, (GameObject?)t), (t, a)], entered);
    }

    [DataFact]
    public void ADrivenCreaturesRoundsBeginAndEndOnlyWhenTold()
    {
        var (f, a, t) = Fight();
        f.Combat.RoundDriver = c => c == a;
        f.Combat.BeginRound(a);
        f.Combat.Attack(a, t);
        f.Combat.Attack(t, a);
        TurnEconomy.Note(f.W, a, TurnEconomy.Swift);       // after the order: going into combat renews the actions too
        f.Run(15);
        // One round of attacks and no more, its actions not renewed by the clock; the other one runs on the clock.
        Assert.Equal(3, f.Output.By(a));
        Assert.True(TurnEconomy.Used(a, TurnEconomy.Swift));
        Assert.True(f.Output.By(t) >= 2);

        // Between its rounds it does not swing.
        f.Combat.EndRound(a);
        f.Run(3);
        Assert.Equal(3, f.Output.By(a));
        f.Combat.BeginRound(a);
        Assert.False(TurnEconomy.Used(a, TurnEconomy.Swift));
        f.Run(6);
        Assert.Equal(6, f.Output.By(a));
    }

    [DataFact]
    public void EndingADrivenRoundDropsTheAttacksNotMade()
    {
        var (f, a, t) = Fight();
        f.Combat.RoundDriver = c => c == a;
        f.Combat.BeginRound(a);
        f.Combat.Attack(a, t);
        f.Run(1);
        Assert.Equal(1, f.Output.By(a));
        f.Combat.EndRound(a);
        f.Combat.BeginRound(a);
        f.Run(1);
        Assert.Equal(2, f.Output.By(a));       // the first swing of a new round, 0.15 s in: not the old round's second at 1.95
    }

    [DataFact]
    public void ASaveKeepsTheHeldTimeAndNotTheGates()
    {
        var (f, a, t) = Fight();
        f.W.ActGates.Add(o => o == a ? ActHold.Hold : ActHold.None);
        f.Combat.Attack(a, t);
        f.Run(5);
        Assert.Equal(5, f.W.ActGates.Held(a), 3);
        var snapshot = OpenWinter.Game.SaveGames.WorldSnapshot.Capture(f.W, out _);

        var g = Make();
        OpenWinter.Game.SaveGames.WorldSnapshot.Apply(g.W, snapshot);
        Assert.Equal(0, g.W.ActGates.Count);                       // a gate is code: whoever added it adds it again
        var b = Assert.IsType<Creature>(g.W.Get(a.Id));
        Assert.Equal(5, g.W.ActGates.Held(b), 3);                  // the clock of the held one does not jump
        g.Run(1);                                                  // and stepping does not trip over a gate that is gone
        Assert.Equal(5, g.W.ActGates.Held(b), 3);
        g.W.ActGates.Add(o => o == b ? ActHold.Hold : ActHold.None);
        g.Run(1);
        Assert.Equal(6, g.W.ActGates.Held(b), 3);
        Assert.Equal(1, f.W.ActGates.Count);                       // the world that was saved keeps its own
    }

    [DataFact]
    public void InitiativeIsDexterityAndTheFeats()
    {
        var f = Make();
        var plain = Make(f, 1, new Vector3(10, 10, 0));
        var quick = Make(f, 1, new Vector3(12, 10, 0), dex: 14, feats: ImprovedInitiative);
        Assert.Equal(0, f.Combat.Initiative(plain));
        Assert.Equal(6, f.Combat.Initiative(quick));
        Assert.Equal(6, f.Combat.InitiativeModifier(quick));
    }

    [DataFact]
    public void ABlowLandsInTheTurnWhileTheRuleClockIsHeld()
    {
        var (f, a, t) = Fight();
        int landed = 0;
        f.Combat.AttackResolved += o => { if (o.Context.Attacker == a) landed++; };
        bool rule = false, seen = false;
        f.W.RuleStep = _ => 0;
        f.W.After(0.3, () => rule = true);
        f.W.AfterAction(0.3, () => seen = true);
        f.Combat.Attack(a, t);
        f.Run(1.2);
        // The rule clock stands still: what waits on it does not come, what is only seen does.
        Assert.False(rule);
        Assert.True(seen);
        Assert.True(f.Output.By(a) >= 1);
        Assert.Equal(f.Output.By(a), landed);

        // What is still waiting when the hold ends comes on time all the same.
        bool later = false;
        f.W.AfterAction(2, () => later = true);
        f.W.RuleStep = null;
        f.Run(2.1);
        Assert.True(rule);
        Assert.True(later);
    }

    [DataFact]
    public void WithNoOneHoldingTheRulesWhatIsSeenWaitsLikeAnythingElse()
    {
        var f = Make();
        var order = new List<int>();
        f.W.After(0.5, () => order.Add(1));
        f.W.AfterAction(0.5, () => order.Add(2));
        f.W.After(0.5, () => order.Add(3));
        f.Run(1);
        Assert.Equal([3, 2, 1], order);      // delayed events due together run last queued first, whichever call queued them
    }

    [DataFact]
    public void EachSwingOfADrivenRoundIsAskedFor()
    {
        var (f, a, t) = Fight();
        var asked = new List<int>();
        f.Combat.RoundDriver = c => c == a;
        f.Combat.SwingGate = (c, n) => { asked.Add(n); return n < 2; };
        f.Combat.BeginRound(a);
        f.Combat.Attack(a, t);
        f.Run(6);
        // The first swing is let through, the second is not: the round's other attacks are dropped and the order stays.
        Assert.Equal([1, 2], asked);
        Assert.Equal(1, f.Output.By(a));
        Assert.Equal(t.Id, f.Combat.TargetOf(a));

        // The next round asks again from one.
        f.Combat.EndRound(a);
        f.Combat.BeginRound(a);
        f.Run(6);
        Assert.Equal([1, 2, 1, 2], asked);
        Assert.Equal(2, f.Output.By(a));

        // Without a gate, as before.
        f.Combat.SwingGate = null;
        f.Combat.EndRound(a);
        f.Combat.BeginRound(a);
        f.Run(6);
        Assert.Equal(5, f.Output.By(a));
    }
    static void Script(World world, string name, string source)
    {
        var bytes = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile(source, name, world.Scripts!.Definitions, _ => null, out var error);
        Assert.True(bytes != null, error);
        world.Scripts.Register(name, new OpenWinter.Game.Scripting.NcsProgram(name, bytes!));
    }

    [DataFact]
    public void WhatAStoppedCreatureWasToRunLaterWaitsAsLongAsItIsStopped()
    {
        var f = Make(scripts: true);
        var c = Make(f, 1, new Vector3(10, 10, 0));
        var other = Make(f, 1, new Vector3(20, 10, 0));
        Script(f.W, "gate_later", """
            void Mark(string k) { SetLocalInt(OBJECT_SELF, k, GetLocalInt(OBJECT_SELF, "n") + 1); SetLocalInt(OBJECT_SELF, "n", GetLocalInt(OBJECT_SELF, "n") + 1); }
            void main() { DelayCommand(0.5, Mark("late")); DelayCommand(0.3, Mark("early")); }
            """);
        Script(f.W, "gate_now", "void main() { AssignCommand(OBJECT_SELF, SetLocalInt(OBJECT_SELF, \"now\", 1)); }");
        f.W.Scripts!.Run("gate_later", c.Id);
        f.W.Scripts.Run("gate_later", other.Id);
        var hold = ActHold.Everything;
        f.W.ActGates.Add(o => o == c ? hold : ActHold.None);
        f.Run(0.1);
        f.W.Scripts.Run("gate_now", c.Id);
        f.Run(2);
        // The other one's ran on time; the stopped one's did not, nor what it was handed while stopped.
        Assert.Equal(2, other.Locals.Ints.GetValueOrDefault("late"));
        Assert.Equal(0, c.Locals.Ints.GetValueOrDefault("n"));
        Assert.Equal(0, c.Locals.Ints.GetValueOrDefault("now"));
        Assert.True(f.W.ActGates.HoldsCommands(c));
        hold = ActHold.None;
        f.Run(0.2);
        // Let go: what was handed to it runs at once, the rest after what was left of their wait and in their order.
        Assert.Equal(1, c.Locals.Ints.GetValueOrDefault("now"));
        Assert.Equal(0, c.Locals.Ints.GetValueOrDefault("n"));
        f.Run(0.6);
        Assert.Equal(1, c.Locals.Ints.GetValueOrDefault("early"));
        Assert.Equal(2, c.Locals.Ints.GetValueOrDefault("late"));
    }

    [DataFact]
    public void AStoppedPlayerIsRefusedWhatActsAtOnceButMayStillLook()
    {
        var f = Make();
        var pc = Make(f, 1, new Vector3(10, 10, 0));
        var hold = ActHold.Everything;
        f.W.ActGates.Add(o => o == pc ? hold : ActHold.None);
        f.Run(0.1);
        Assert.True(f.W.ActGates.HoldsRequests(pc));
        Assert.False(OpenWinter.Game.Requests.ClientRequests.Handle(f.W, pc, "rest", "{}"));
        Assert.Equal([OpenWinter.Game.Requests.ClientRequests.StoppedMessage], f.Output.Messages);
        Assert.True(OpenWinter.Game.Requests.ClientRequests.Handle(f.W, pc, "status", "{}"));
        Assert.Single(f.Output.Messages);
        // Every name in the list is a request there is.
        Assert.Empty(OpenWinter.Game.Requests.ClientRequests.ActsAtOnce.Except(OpenWinter.Game.Requests.ClientRequests.Kinds));
        // Only held, not stopped: asking is not refused here (the action it queues waits instead).
        hold = ActHold.Hold;
        f.Run(0.1);
        Assert.False(f.W.ActGates.HoldsRequests(pc));
    }
}
