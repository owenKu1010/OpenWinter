using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Game.Society;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Party control (request 78): who a player drives and whose character it is are two questions.</summary>
public class PartyControlTests
{
    static Creature Companion(World w, Creature master, int type = AssociateService.Henchman)
    {
        var c = w.Creatures.FromBlueprint("nw_fm_bat01")!;
        c.Scripts.Clear(); w.AddToArea(c, master.Area!, master.Position, 0);
        AssociateService.Add(w, master, c, type); return c;
    }

    [DataFact]
    public void TheCharacterStaysThePlayerCharacterWhileACompanionIsDriven()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, _) = f.Join("Alice");
        var w = f.Server.World; var master = s.Creature!; w.SetTag(master, "master");
        var a = Companion(w, master); w.SetTag(a, "comp");
        var b = Companion(w, master);
        var control = w.System<FamiliarPossession>();

        Assert.True(control.ControlCompanion(s, a));
        Assert.Same(a, s.Creature); Assert.Same(master, s.PlayerCreature); Assert.Same(a, FamiliarPossession.Companion(s));
        Assert.True(master.IsPC); Assert.False(master.IsControlled); Assert.True(master.HasPlayer);
        Assert.False(a.IsPC); Assert.True(a.IsControlled); Assert.True(a.HasPlayer);
        Assert.Contains(master, w.ConnectedPCs); Assert.DoesNotContain(a, w.ConnectedPCs);

        var code = NssCompiler.Compile("void main(){object m=GetObjectByTag(\"master\"); object c=GetObjectByTag(\"comp\");"
            + "SetLocalInt(OBJECT_SELF,\"m\",GetIsPC(m)); SetLocalInt(OBJECT_SELF,\"c\",GetIsPC(c)); SetLocalInt(OBJECT_SELF,\"p\",GetIsPossessedFamiliar(c));"
            + "SetLocalInt(OBJECT_SELF,\"first\",GetFirstPC()==m);}", "pc_probe", w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register("pc_probe", new NcsProgram("pc_probe", code!)); w.Scripts.Run("pc_probe", w.Module.Id);
        Assert.Equal(1, w.Module.Locals.Ints["m"]); Assert.Equal(0, w.Module.Locals.Ints["c"]);
        Assert.Equal(0, w.Module.Locals.Ints["p"]); Assert.Equal(1, w.Module.Locals.Ints["first"]);

        // Straight from one companion to another.
        Assert.True(control.ControlCompanion(s, b));
        Assert.Same(b, s.Creature); Assert.Null(a.Player); Assert.False(a.HasPlayer); Assert.True(master.IsPC);

        control.Release(s);
        Assert.Same(master, s.Creature); Assert.True(master.IsPC); Assert.True(master.IsControlled);
        Assert.False(b.IsPC); Assert.False(b.HasPlayer); Assert.False(s.PartyControl); Assert.Null(FamiliarPossession.Companion(s));
    }

    [DataFact]
    public void TheCharacterBeingHurtDoesNotTakeControlBack()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, _) = f.Join("Alice");
        var w = f.Server.World; var master = s.Creature!; var a = Companion(w, master);
        master.MaxHitPoints = master.CurrentHitPoints = 40;
        Assert.True(w.System<FamiliarPossession>().ControlCompanion(s, a));
        HitPoints.Damage(w, master, a.Id, 5, 1);
        Assert.Same(a, s.Creature); Assert.True(master.IsPC);
        Assert.Equal(35, master.CurrentHitPoints);
    }

    [DataFact]
    public void TheCompanionsInventoryOpensAndAFamiliarsStillDoesNot()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, client) = f.Join("Alice");
        var w = f.Server.World; var master = s.Creature!; var a = Companion(w, master);
        var control = w.System<FamiliarPossession>();
        List<string> Kinds()
        {
            ModuleTransitionTests.Fixture.Drain(client);
            ClientRequests.Handle(w, s.Creature!, "inventory", "{}");
            return ModuleTransitionTests.Fixture.Drain(client).Select(x => new MessageReader(x)).Where(r => r.Type == MessageType.Notify).Select(NotifyMessage.Read).Select(n => n.Kind).ToList();
        }
        Assert.True(control.ControlCompanion(s, a));
        var kinds = Kinds();
        Assert.Contains("inventory-open", kinds); Assert.DoesNotContain("inventory-denied", kinds);
        control.Release(s);

        var familiar = Companion(w, master, AssociateService.Familiar);
        Assert.True(control.Possess(s, familiar));
        Assert.True(familiar.IsPC); Assert.False(master.IsPC);
        Assert.Contains("inventory-denied", Kinds());
        // A possessed familiar is not left for a companion without going home first.
        Assert.False(control.ControlCompanion(s, a));
    }

    [DataFact]
    public void ADrivenCompanionRunsNoneOfItsOwnAiEvents()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, _) = f.Join("Alice");
        var w = f.Server.World; var master = s.Creature!; var a = Companion(w, master);
        var code = NssCompiler.Compile("void main(){SetLocalInt(GetModule(),\"ran\",GetLocalInt(GetModule(),\"ran\")+1);}", "ai_probe", w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register("ai_probe", new NcsProgram("ai_probe", code!));
        a.Scripts["ScriptHeartbeat"] = "ai_probe"; a.Scripts["ScriptDeath"] = "ai_probe";
        int Ran() => w.Module.Locals.Ints.GetValueOrDefault("ran");
        w.RunEvent(a, "ScriptHeartbeat", new EventContext()); Assert.Equal(1, Ran());
        Assert.True(w.System<FamiliarPossession>().ControlCompanion(s, a));
        w.RunEvent(a, "ScriptHeartbeat", new EventContext()); Assert.Equal(1, Ran());
        w.RunEvent(a, "ScriptDeath", new EventContext()); Assert.Equal(2, Ran());
        w.System<FamiliarPossession>().Release(s);
        w.RunEvent(a, "ScriptHeartbeat", new EventContext()); Assert.Equal(3, Ran());
    }

    [DataFact]
    public void OnlyAnotherLivingCreatureThatNobodyDrivesCanBeTaken()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, _) = f.Join("Alice"); var (t, _) = f.Join("Bob");
        var w = f.Server.World; var master = s.Creature!; var a = Companion(w, master);
        var control = w.System<FamiliarPossession>();
        Assert.False(control.ControlCompanion(s, master));
        Assert.False(control.ControlCompanion(s, t.Creature!));
        Assert.True(control.ControlCompanion(t, a));
        Assert.False(control.ControlCompanion(s, a));
        control.Release(t);
        a.IsDead = true;
        Assert.False(control.ControlCompanion(s, a));
    }

    [DataFact]
    public void TheCharacterLeftBehindFollowsAndAnswersAFight()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, _) = f.Join("Alice");
        var w = f.Server.World; var master = s.Creature!; var a = Companion(w, master);
        var stand = w.System<ForkStandIn>();
        master.MaxHitPoints = master.CurrentHitPoints = 200;

        // Nothing while the player drives it.
        stand.Set(master, a);
        f.Server.Tick(1f);
        Assert.Empty(master.Actions);

        Assert.True(w.System<FamiliarPossession>().ControlCompanion(s, a));
        a.Position = master.Position + new System.Numerics.Vector3(9, 0, 0);
        f.Server.Tick(1f);
        Assert.Equal(35, master.Actions.FirstOrDefault()?.ActionType);          // ACTION_FOLLOW
        Assert.Equal((a.Id, StandInMode.Follow, true, 3f), stand.Of(master));

        // Told to stay, it stops following.
        stand.Set(master, a, StandInMode.Stay);
        f.Server.Tick(1f);
        Assert.Empty(master.Actions);

        // A fight near it: an ordinary attack on the enemy.
        var goblin = w.Creatures.FromBlueprint("nw_goblina")!; goblin.Scripts.Clear();
        goblin.MaxHitPoints = goblin.CurrentHitPoints = 500;
        w.AddToArea(goblin, master.Area!, master.Position + new System.Numerics.Vector3(2, 0, 0), 0);
        Assert.True(w.Factions.IsEnemyOf(master, goblin));
        f.Server.Tick(1f);
        Assert.Empty(master.Actions);                                           // nobody is fighting yet
        w.System<OpenWinter.Game.Combat.CombatSystem>().EnterCombat(a, goblin);
        f.Server.Tick(1f);
        Assert.True(master.Actions.FirstOrDefault() is OpenWinter.Game.Combat.AttackAction { } attack && attack.Target == goblin.Id);

        // Not when it is told not to fight back, and not once the player is back.
        OpenWinter.Game.ActionQueues.Clear(w, master);
        stand.Set(master, a, StandInMode.Stay, attack: false);
        f.Server.Tick(1f);
        Assert.Empty(master.Actions);
        stand.Clear(master);
        Assert.False(stand.Has(master));
    }

    [DataFact]
    public void TheRosterSaysWhoCanBeDrivenAndWhoDrives()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, client) = f.Join("Alice");
        var w = f.Server.World; var master = s.Creature!; var a = Companion(w, master); var b = Companion(w, master);
        var control = w.System<FamiliarPossession>();
        ForkPartyControl.Choose(w, true);                           // G6 hooks its rules into ControlGate; they need party control on
        System.Text.Json.JsonElement Member(Creature c)
        {
            ModuleTransitionTests.Fixture.Drain(client);
            PartyService.Of(w).Refresh(master);
            var roster = ModuleTransitionTests.Fixture.Drain(client).Select(x => new MessageReader(x)).Where(r => r.Type == MessageType.Notify)
                .Select(NotifyMessage.Read).Last(n => n.Kind == "party");
            return System.Text.Json.JsonDocument.Parse(roster.Json).RootElement.GetProperty("members").EnumerateArray().Single(m => m.GetProperty("id").GetUInt32() == c.Id);
        }
        (bool Can, string By, bool Me) Of(Creature c) { var m = Member(c); return (m.GetProperty("canControl").GetBoolean(), m.GetProperty("controlledBy").GetString()!, m.GetProperty("byMe").GetBoolean()); }

        Assert.Equal((true, "", false), Of(a));
        Assert.Equal((false, s.PlayerName, true), Of(master));
        Assert.True(control.ControlCompanion(s, a));
        Assert.Equal((false, s.PlayerName, true), Of(a));
        Assert.Equal((true, "", false), Of(b));
        Assert.Equal((false, "", false), Of(master));             // left to the stand-in
        control.Release(s);
        control.ControlGate = (_, c) => c != b;                     // the line that owns the rules says no
        Assert.Equal((false, "", false), Of(b));
        Assert.Equal((true, "", false), Of(a));
    }

    [DataFact]
    public void ACompanionKeepsItsOwnQuickbar()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, client) = f.Join("Alice");
        var w = f.Server.World; var master = s.Creature!; var a = Companion(w, master);
        var control = w.System<FamiliarPossession>();
        Assert.True(control.ControlCompanion(s, a));
        ClientRequests.Handle(w, s.Creature!, "quickbar-set", """{"index":3,"slot":{"Kind":"mode","Id":1}}""");
        Assert.Equal("mode", a.QuickbarEdits[3]!.Kind);
        Assert.Empty(master.QuickbarEdits);
        control.Release(s);
        // It is written with the creature, and read back from what was written.
        var saved = OpenWinter.Game.Persistence.ObjectSerializer.Serialize(w, a, saveObjectState: true)!;
        var entries = OpenWinter.Aurora.Formats.BicQuickbar.Read(saved)!;
        Assert.Equal((10, 1), (entries[3].Type, entries[3].Parameter));
        var back = (Creature)OpenWinter.Game.Persistence.ObjectSerializer.FromBytes(w, OpenWinter.Game.Persistence.ObjectSerializer.ToBytes(w, a, true)!,
            new Location(master.Area!.Id, master.Position, 0), null, true)!;
        Assert.Equal("mode", QuickbarRequests.Read(w, back, _ => { })![3]!.Kind);
    }

    [DataFact]
    public void ASystemTellsAPlayerTheirOwnStateAndOnlyWhenItChanges()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, client) = f.Join("Alice");
        var w = f.Server.World; var pc = s.Creature!;
        var status = w.System<ForkStatus>();
        int heat = 30, pressed = 0;
        status.Add((_, c) => c == pc ? [new StatusRow { Id = "heat", Icon = "heat", Severity = StatusSeverity.Warning, Title = "Heat", Value = heat + " C" }] : []);
        status.AddShared((_, _) => [new StatusRow { Id = "turn", Title = "Round", Value = "1", Act = "end-turn", Kind = StatusKind.Action }]);
        status.OnAction("end-turn", (c, id, arg) => pressed += arg);
        List<System.Text.Json.JsonElement> Got() => ModuleTransitionTests.Fixture.Drain(client).Select(x => new MessageReader(x)).Where(r => r.Type == MessageType.Notify)
            .Select(NotifyMessage.Read).Where(n => n.Kind == "status").Select(n => System.Text.Json.JsonDocument.Parse(n.Json).RootElement).ToList();
        void Run(double seconds) { for (int i = 0; i < (int)(seconds * 10); i++) w.Step(0.1f); }

        // Nothing is sent to a client that has not asked.
        Run(2);
        Assert.Empty(Got());
        Assert.True(ClientRequests.Handle(w, pc, "status", "{}"));
        var first = Assert.Single(Got());
        var row = Assert.Single(first.GetProperty("rows").EnumerateArray());
        Assert.Equal("heat", row.GetProperty("id").GetString());
        Assert.Equal("30 C", row.GetProperty("value").GetString());
        Assert.Equal(1, row.GetProperty("severity").GetInt32());
        Assert.Equal("end-turn", Assert.Single(first.GetProperty("shared").EnumerateArray()).GetProperty("act").GetString());

        // The same rows are not sent again; a change is.
        Run(3);
        Assert.Empty(Got());
        heat = 41;
        Run(1.5);
        Assert.Equal("41 C", Assert.Single(Got()).GetProperty("rows")[0].GetProperty("value").GetString());

        // A script's row lasts as long as it said, then goes by itself.
        status.Tell(pc, new StatusRow { Id = "told", Title = "Told", Kind = StatusKind.Countdown, Until = w.GameTime + 2 });
        Run(0.5);
        Assert.Equal(2, Assert.Single(Got()).GetProperty("rows").GetArrayLength());
        Run(3);
        Assert.Equal(1, Got().Last().GetProperty("rows").GetArrayLength());

        // A press reaches whoever took the act, and only for a row the player is shown.
        Assert.True(ClientRequests.Handle(w, pc, "status-act", "{\"act\":\"end-turn\",\"id\":\"turn\",\"arg\":3}"));
        ClientRequests.Handle(w, pc, "status-act", "{\"act\":\"end-turn\",\"id\":\"heat\",\"arg\":5}");
        Assert.Equal(3, pressed);
    }
}
