using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 11: turn-based combat as scripts see it (queries, event scripts, one area barred).</summary>
public class ForkTurnScriptTests
{
    const int Fighter = 4;

    static (World W, CombatSystem Combat, ForkTurnBased Turns, Area Area, Creature A, Creature T) Fight()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm) { Output = new Quiet() };
        w.EnableScripts();
        w.Register(w.Module);
        var area = new Area { ResRef = "turn_area", Tag = "turn_area" };
        w.Register(area);
        w.Areas.Add(area);
        w.Factions.SetFactionReputation(FactionTable.Hostile, FactionTable.Defender, 0);
        w.Factions.SetFactionReputation(FactionTable.Defender, FactionTable.Hostile, 0);
        w.Module.Locals.Ints[ForkTurnBased.Switch] = 1;
        Creature Make(string tag, Vector3 pos, int faction)
        {
            var c = w.Creatures.FromTemplate(new GffStruct());
            c.Tag = tag;
            c.Classes.Add(new CreatureClass { Class = Fighter, Level = 3 });
            c.Race = 6;
            c.MaxHitPoints = c.CurrentHitPoints = 5000;
            c.Faction = faction;
            w.Register(c);
            CreatureRules.EnsureInit(w, c);
            c.Size = 3;
            w.AddToArea(c, area, pos, 0);
            var sword = new Item { BaseItem = 1, StackSize = 1, ResRef = "turn_sword", Tag = "turn_sword" };
            w.Register(sword);
            c.Equipment[EquipSlot.RightHand] = sword;
            sword.Possessor = c.Id;
            return c;
        }
        var a = Make("a", new Vector3(10, 10, 0), FactionTable.Defender);
        var t = Make("t", new Vector3(11, 10, 0), FactionTable.Hostile);
        return (w, w.System<CombatSystem>(), w.System<ForkTurnBased>(), area, a, t);
    }

    sealed class Quiet : IWorldOutput
    {
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) { }
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null) { }
    }

    static void Script(World w, string name, string body)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "tools", "nwscript", "ow_inc.nss"))) dir = dir.Parent;
        string include = File.ReadAllText(Path.Combine(dir!.FullName, "tools", "nwscript", "ow_inc.nss"));
        var code = NssCompiler.Compile("#include \"ow_inc\"\nvoid main(){" + body + "}", name, w.Scripts!.Definitions,
            n => n == "ow_inc" ? include : null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register(name, new NcsProgram(name, code!));
    }

    static void Events(World w)
    {
        foreach (var (variable, name, mark) in new[]
        {
            (ForkTurnBased.BeginScript, "tb_begin", "B"), (ForkTurnBased.EndScript, "tb_end", "E"),
            (ForkTurnBased.TurnBeginScript, "tb_turn", "+"), (ForkTurnBased.TurnEndScript, "tb_done", "-"),
        })
        {
            Script(w, name, $"object m = GetModule(); SetLocalString(m, \"log\", GetLocalString(m, \"log\") + \"{mark}\" + GetTag(OBJECT_SELF) + \";\");");
            w.Module.Locals.Strings[variable] = name;
        }
    }

    static string Log(World w) => w.Module.Locals.Strings.GetValueOrDefault("log", "");
    static int Int(World w, string name) => w.Module.Locals.Ints.GetValueOrDefault(name);
    static void Run(World w, double seconds) { for (int i = 0; i < (int)Math.Round(seconds * 10); i++) w.Step(0.1f); }

    static void Start(World w, ForkTurnBased turns, Creature a, Creature t)
    {
        // both aware: Begin(a, t) before any perception step leaves t unaware, and after a surprise round
        // the first full round may go to the same creature again, depending on the initiative dice
        Assert.True(turns.Begin(new[] { (a, true), (t, true) }));
        w.Step(0.1f);                       // the first turn opens
        Assert.NotNull(turns.Order);
    }

    const string Ask = """
        object m = GetModule(); object c = OW_TurnCurrent();
        SetLocalInt(m, "in", OW_TurnInEncounter(GetObjectByTag("a")));
        SetLocalInt(m, "area", OW_TurnInEncounter(GetObjectByTag("turn_area")));
        SetLocalString(m, "who", GetTag(c));
        SetLocalInt(m, "round", OW_TurnRound());
        SetLocalInt(m, "left", OW_TurnActionsLeft(c));
        SetLocalInt(m, "skill", OW_TurnCheck(c, OW_TURN_SKILL));
        SetLocalInt(m, "other", OW_TurnCheck(GetObjectByTag(GetTag(c) == "a" ? "t" : "a"), OW_TURN_SKILL));
        SetLocalInt(m, "bad", OW_TurnCheck(c, 99));
        SetLocalInt(m, "feet", FloatToInt(OW_TurnFeetLeft(c)));
        SetLocalInt(m, "seconds", FloatToInt(OW_TurnSecondsLeft()));
        """;

    [DataFact]
    public void ScriptsAskAboutTheEncounterAndHearItsTurns()
    {
        var (w, _, turns, _, a, t) = Fight(); using var res = w.Resources;
        Events(w);
        Script(w, "tb_ask", Ask);
        w.Scripts!.Run("tb_ask", w.Module.Id);
        Assert.Equal((2, 2, "", -1, 0), (Int(w, "in"), Int(w, "area"), w.Module.Locals.Strings.GetValueOrDefault("who", ""), Int(w, "round"), Int(w, "seconds")));

        Start(w, turns, a, t);
        var first = w.Get<Creature>(turns.Order!.Current)!;
        var second = first == a ? t : a;
        Assert.Equal($"Bturn_area;+{first.Tag};", Log(w));
        w.Scripts.Run("tb_ask", w.Module.Id);
        Assert.Equal((1, 1, first.Tag), (Int(w, "in"), Int(w, "area"), w.Module.Locals.Strings["who"]));
        Assert.Equal(turns.Order.Round, Int(w, "round"));
        Assert.True((Int(w, "left") & 1) != 0);
        Assert.Equal(0, Int(w, "skill"));
        Assert.Equal((int)TurnRefusal.NotYourTurn, Int(w, "other"));
        Assert.Equal(-1, Int(w, "bad"));
        Assert.True(Int(w, "feet") > 0);
        Assert.True(Int(w, "seconds") > 0);

        Script(w, "tb_pass", "SetLocalInt(GetModule(), \"passed\", OW_TurnEnd(OW_TurnCurrent())); SetLocalInt(GetModule(), \"again\", OW_TurnEnd(GetModule()));");
        w.Scripts.Run("tb_pass", w.Module.Id);
        Assert.Equal((1, 2), (Int(w, "passed"), Int(w, "again")));
        Assert.Equal(second.Id, turns.Order!.Current);
        Assert.Equal($"Bturn_area;+{first.Tag};-{first.Tag};+{second.Tag};", Log(w));

        Script(w, "tb_stop", "SetLocalInt(GetModule(), \"stopped\", OW_TurnEncounterEnd()); SetLocalInt(GetModule(), \"twice\", OW_TurnEncounterEnd());");
        w.Scripts.Run("tb_stop", w.Module.Id);
        Assert.Equal((1, 2), (Int(w, "stopped"), Int(w, "twice")));
        Assert.Null(turns.Order);
        Assert.EndsWith($"+{second.Tag};-{second.Tag};Eturn_area;", Log(w));
        Run(w, 1);
        Assert.Null(turns.Order);           // still fighting, but nobody entered combat anew
    }

    [DataFact]
    public void ABarredAreaHoldsNoEncounter()
    {
        var (open, openCombat, openTurns, _, x, y) = Fight(); using var kept = open.Resources;
        openCombat.Attack(x, y);
        openCombat.Attack(y, x);
        Run(open, 0.3);
        Assert.NotNull(openTurns.Order);     // elsewhere an attack starts one

        var (w, combat, turns, area, a, t) = Fight(); using var res = w.Resources;
        area.Locals.Ints[ForkTurnBased.NoTurnBased] = 1;
        combat.Attack(a, t);
        combat.Attack(t, a);
        Run(w, 1);
        Assert.Null(turns.Order);
        Assert.False(turns.Begin(a, t));

        area.Locals.Ints.Remove(ForkTurnBased.NoTurnBased);
        Assert.True(turns.Begin(a, t));
        Run(w, 0.2);
        area.Locals.Ints[ForkTurnBased.NoTurnBased] = 1;
        Run(w, 0.2);
        Assert.Null(turns.Order);
    }

    [DataFact]
    public void ATurnScriptMayEndTurnsOrTheEncounter()
    {
        var (w, _, turns, _, a, t) = Fight(); using var res = w.Resources;
        // Every turn is ended as soon as it begins, the fifth ends it all: no recursion, no turn lost.
        Script(w, "tb_skip", "object m = GetModule(); int n = GetLocalInt(m, \"n\") + 1; SetLocalInt(m, \"n\", n); if (n < 5) OW_TurnEnd(OBJECT_SELF); else OW_TurnEncounterEnd();");
        w.Module.Locals.Strings[ForkTurnBased.TurnBeginScript] = "tb_skip";
        Assert.True(turns.Begin(a, t));
        Run(w, 0.2);
        Assert.Equal(5, Int(w, "n"));
        Assert.Null(turns.Order);
    }
}
