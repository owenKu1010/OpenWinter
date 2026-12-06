using System.Numerics;
using System.Text.Json;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 487 (a DM's <c>say</c>) and 489 (the server-side chat and area events), on a bare area with the base game's blueprints.</summary>
public sealed class ServerEventsTests
{
    /// <summary>A server-side system that keeps its own notes in plain fields (request 492: they go with a saved game).</summary>
    public sealed class NotesSystem : IWorldSystem
    {
        public NotesSystem(World w) { }
        public string Campaign = "";
        public Dictionary<string, string> Cards = new();
        public void Step(float dt) { }
    }

    sealed class Client
    {
        public required LoopbackConnection Connection;
        public readonly List<ChatMessage> Chat = new();
        public uint Me;
        public readonly List<NotifyMessage> Notifies = new();
        public void Pump()
        {
            while (Connection.TryReceive(out var data))
            {
                var r = new MessageReader(data);
                if (r.Type == MessageType.Chat) Chat.Add(ChatMessage.Read(r));
                else if (r.Type == MessageType.Notify) Notifies.Add(NotifyMessage.Read(r));
                else if (r.Type == MessageType.ControlObject) Me = ControlObjectMessage.Read(r).ObjectId;
            }
        }
        public void Say(ChatChannel channel, string text) => Connection.Send(new ChatSendMessage { Channel = channel, Text = text }.Write());
        public void Request(string kind, object data) => Connection.Send(new ClientRequestMessage { Kind = kind, Json = JsonSerializer.Serialize(data) }.Write());
    }

    sealed class Fixture : IDisposable
    {
        public readonly World World;
        public readonly GameServer Server;
        public readonly Area Home, Elsewhere;
        readonly List<Client> _clients = new();
        public Fixture()
        {
            var resources = new ResMan(TestData.Paths); resources.AddBaseGame(includeUserOverride: false);
            World = new World(resources); World.Register(World.Module); World.EnableScripts();
            Home = new Area { ResRef = "ev_home", Width = 1, Height = 1 };
            Elsewhere = new Area { ResRef = "ev_else", Width = 1, Height = 1 };
            foreach (var a in new[] { Home, Elsewhere }) { World.Register(a); World.Areas.Add(a); }
            Server = new GameServer(World, new ServerOptions { StartArea = "ev_home", Vault = VaultMode.Local, DMPassword = "secret" });
        }
        public Client Join(string name, bool dm = false)
        {
            var (client, serverEnd) = LoopbackConnection.CreatePair();
            Server.Accept(serverEnd);
            client.Send(new HelloMessage { PlayerName = name, DM = dm, DMPassword = dm ? "secret" : "" }.Write());
            var c = new Client { Connection = client };
            _clients.Add(c);
            Tick();
            return c;
        }
        public void Tick(int n = 3)
        {
            for (int i = 0; i < n; i++) Server.Tick(1f / 30);
            foreach (var c in _clients) c.Pump();
        }
        public Creature Pc(Client c) => World.Get<Creature>(c.Me)!;
        public Creature Npc(Vector3 at)
        {
            var c = World.Creatures.FromBlueprint("nw_goblina")!;
            World.AddToArea(c, Home, at, 0);
            c.Plot = false; c.IsImmortal = false;
            return c;
        }
        public void Dispose()
        {
            World.System<OpenWinter.Game.Persistence.PersistenceSystem>().Dispose();
            foreach (var source in World.Resources.Sources.OfType<IDisposable>().Distinct()) source.Dispose();
        }
    }

    [DataFact]
    public void SayMakesANonPlayerSpeakWithoutPossession()
    {
        using var f = new Fixture();
        var alice = f.Join("Alice");
        var dm = f.Join("Dana", dm: true);
        var avatar = f.Pc(dm);
        var npc = f.Npc(f.Pc(alice).Position + new Vector3(1, 0, 0));
        void Say(object data) { dm.Request("dm-action", data); f.Tick(); }

        Say(new { action = "say", target = npc.Id, text = "Halt!", volume = 0 });
        var line = Assert.Single(alice.Chat, c => c.Text == "Halt!");
        Assert.Equal(npc.Id, line.Speaker);
        Assert.Equal(ChatChannel.Talk, line.Channel);
        Assert.False(avatar.IsDMPossessed);

        alice.Chat.Clear();
        Say(new { action = "say", target = npc.Id, text = "psst", volume = 1 });
        Say(new { action = "say", target = npc.Id, text = "HEY", volume = 2 });
        Assert.Contains(alice.Chat, c => c.Text == "psst" && c.Channel == ChatChannel.Whisper);
        Assert.Contains(alice.Chat, c => c.Text == "HEY" && c.Channel == ChatChannel.Shout);

        alice.Chat.Clear();
        Say(new { action = "say", target = alice.Me, text = "puppet", volume = 0 });          // a player's mouth is theirs
        Say(new { action = "say", target = avatar.Id, text = "me too", volume = 0 });        // nor a DM's avatar
        Say(new { action = "say", target = npc.Id, text = "   ", volume = 0 });
        Say(new { action = "say", target = npc.Id, text = "loud", volume = 5 });
        Assert.DoesNotContain(alice.Chat, c => c.Text is "puppet" or "me too" or "   " or "loud");

        // Players cannot make anyone say anything.
        alice.Request("dm-action", new { action = "say", target = npc.Id, text = "forged", volume = 0 });
        f.Tick();
        Assert.DoesNotContain(alice.Chat, c => c.Text == "forged");

        OpenWinter.Game.Rules.HitPoints.Kill(f.World, npc, GameObject.InvalidId);
        Say(new { action = "say", target = npc.Id, text = "from the grave", volume = 0 });
        Assert.DoesNotContain(alice.Chat, c => c.Text == "from the grave");
    }

    [DataFact]
    public void PlayerChattedFiresOnlyForMessagesThatWereSent()
    {
        using var f = new Fixture();
        var alice = f.Join("Alice");
        var dm = f.Join("Dana", dm: true);
        var heard = new List<(uint Who, ChatChannel Channel, string Text)>();
        f.World.Events.PlayerChatted += (pc, ch, text) => heard.Add((pc.Id, ch, text));

        alice.Say(ChatChannel.Talk, "hello"); f.Tick();
        Assert.Equal((alice.Me, ChatChannel.Talk, "hello"), Assert.Single(heard));

        // A muted player's line is not sent, so it is not raised.
        dm.Request("dm-action", new { action = "mute", target = alice.Me }); f.Tick();
        alice.Say(ChatChannel.Talk, "muted words"); f.Tick();
        Assert.DoesNotContain(heard, h => h.Text == "muted words");
        dm.Request("dm-action", new { action = "unmute", target = alice.Me }); f.Tick();

        // The module's OnPlayerChat swallowing the line (an empty message) stops it too.
        f.World.Module.Scripts["Mod_OnPlrChat"] = "swallow";
        var code = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile("void main(){SetPCChatMessage(\"\");}", "swallow", f.World.Scripts!.Definitions, _ => null, out var error);
        Assert.True(code != null, error);
        f.World.Scripts.Register("swallow", new OpenWinter.Game.Scripting.NcsProgram("swallow", code!));
        alice.Say(ChatChannel.Talk, "swallowed"); f.Tick();
        Assert.DoesNotContain(heard, h => h.Text == "swallowed");
        f.World.Module.Scripts.Remove("Mod_OnPlrChat");

        // A handler that throws does not stop the line or the other handlers.
        f.World.Events.PlayerChatted += (_, _, _) => throw new InvalidOperationException("boom");
        var second = new List<string>();
        f.World.Events.PlayerChatted += (_, _, t) => second.Add(t);
        alice.Say(ChatChannel.Shout, "after the throw"); f.Tick();
        Assert.Contains(heard, h => h.Text == "after the throw" && h.Channel == ChatChannel.Shout);
        Assert.Contains("after the throw", second);
    }

    [DataFact]
    public void PlayerEnteredAreaTellsTheFirstVisit()
    {
        using var f = new Fixture();
        var entered = new List<(uint Who, string Area, bool First)>();
        f.World.Events.PlayerEnteredArea += (pc, area, first) => entered.Add((pc.Id, area.ResRef, first));
        var alice = f.Join("Alice");
        Assert.Equal((alice.Me, "ev_home", true), Assert.Single(entered));

        var pc = f.Pc(alice);
        void Go(Area area) { f.World.Jump(pc, new Location(area.Id, Vector3.Zero, 0)); f.World.Step(0.1f); }
        Go(f.Elsewhere);
        Assert.Contains(("ev_else", true), entered.Select(e => (e.Area, e.First)));
        Go(f.Home);
        Go(f.Elsewhere);
        Assert.Equal(1, entered.Count(e => e.Area == "ev_else" && e.First));
        Assert.Contains(entered, e => e.Area == "ev_else" && !e.First);
        Assert.Contains("|ev_else|", pc.Locals.Strings[ServerEvents.SeenLocal]);

        int before = entered.Count;                              // a DM and its avatar are not players here
        f.Join("Dana", dm: true);
        Assert.Equal(before, entered.Count);
    }

    [DataFact]
    public void NpcCommandsReplaceWhatTheCreatureWasDoing()
    {
        using var f = new Fixture();
        var alice = f.Join("Alice");
        var dm = f.Join("Dana", dm: true);
        var npc = f.Npc(f.Pc(alice).Position + new Vector3(5, 0, 0));
        var other = f.Npc(f.Pc(alice).Position + new Vector3(-5, 0, 0));
        void Do(object data) { dm.Request("dm-action", data); f.Tick(1); }

        Do(new { action = "move-to", target = npc.Id, pos = new[] { 1f, 2f, 0f }, value = 1 });
        var move = Assert.IsType<MoveAction>(Assert.Single(npc.Actions));
        Assert.True(move.Run);
        Assert.Equal(1f, move.Target.X, 2);

        Do(new { action = "emote", target = npc.Id, value = 6, amount = 3 });        // replaces the move
        var anim = Assert.IsType<AnimationAction>(Assert.Single(npc.Actions));
        Assert.Equal((6, 3f), (anim.Animation, anim.Duration));

        Do(new { action = "follow", target = npc.Id, item = f.Pc(alice).Id });
        Assert.Equal(35, Assert.Single(npc.Actions).ActionType);                         // ACTION_FOLLOW
        Do(new { action = "follow", target = npc.Id, item = npc.Id });                  // not itself
        Assert.Equal(35, Assert.Single(npc.Actions).ActionType);

        Do(new { action = "attack", target = npc.Id, item = f.Pc(alice).Id });
        Assert.True(f.World.System<OpenWinter.Game.Combat.CombatSystem>().IsInCombat(npc));

        Do(new { action = "stop", target = npc.Id });
        Assert.Empty(npc.Actions);

        // Not a player, not a DM's avatar, not dead, not for a player to order.
        Do(new { action = "stop", target = alice.Me });
        Do(new { action = "emote", target = alice.Me, value = 6 });
        Assert.DoesNotContain(f.Pc(alice).Actions, a => a is AnimationAction);
        alice.Request("dm-action", new { action = "emote", target = npc.Id, value = 6 }); f.Tick(1);
        Assert.Empty(npc.Actions);
        OpenWinter.Game.Rules.HitPoints.Kill(f.World, npc, GameObject.InvalidId);
        Do(new { action = "emote", target = npc.Id, value = 6 });
        Assert.Empty(npc.Actions);
    }

    /// <summary>Requests 489 and 498: death, falling, rest and the fight's start and end reach the events.</summary>
    [DataFact]
    public void FightsDeathsAndRestsAreRaised()
    {
        using var f = new Fixture();
        var alice = f.Join("Alice");
        var pc = f.Pc(alice);
        var npc = f.Npc(pc.Position + new Vector3(2, 0, 0));
        var log = new List<string>();
        var ev = f.World.Events;
        ev.CombatStarted += (a, players) => log.Add($"start:{a.ResRef}:{players.Count}");
        ev.CombatEnded += (a, players) => log.Add($"end:{a.ResRef}:{players.Count}");
        ev.CreatureDied += (dead, killer) => log.Add($"died:{dead.Id == npc.Id}:{killer?.Id == pc.Id}");
        ev.PlayerDowned += (who, _) => log.Add($"down:{who.Id == pc.Id}");

        f.World.System<OpenWinter.Game.Combat.CombatSystem>().EnterCombat(pc, npc);
        f.World.Step(1.1f);
        Assert.Equal("start:ev_home:1", Assert.Single(log));
        f.World.Step(1.1f);
        Assert.Single(log);                                            // still the same fight
        OpenWinter.Game.Rules.HitPoints.Kill(f.World, npc, pc.Id);
        Assert.Equal("died:True:True", log[^1]);
        for (int i = 0; i < 6; i++) f.World.Step(1.1f);                // not over yet: under a round of quiet
        Assert.DoesNotContain(log, l => l.StartsWith("end"));
        for (int i = 0; i < 6; i++) f.World.Step(1.1f);
        Assert.Equal("end:ev_home:1", log[^1]);

        // A player at -3 hit points is down but not dead.
        int hp = OpenWinter.Game.Rules.HitPoints.Current(pc);
        OpenWinter.Game.Rules.HitPoints.Damage(f.World, pc, GameObject.InvalidId, hp + 3, 0);
        f.World.Step(0.1f);
        Assert.Contains("down:True", log);
        Assert.DoesNotContain(log, l => l.StartsWith("died:False"));
    }

    [DataFact]
    public void AnAlarmRunsWhenTheGameClockReachesIt()
    {
        using var f = new Fixture();
        var ev = f.World.Events;
        int rang = 0, early = 0;
        ev.AfterGameHours(0.5, () => rang++);
        ev.At(ev.GameHours + 5, () => early++);
        f.World.Step(30f);                                              // 2 real minutes per game hour: a quarter of an hour
        Assert.Equal(0, rang);
        f.World.Step(40f);
        Assert.Equal(1, rang);
        f.World.Step(5f);
        Assert.Equal(1, rang);                                          // once
        f.World.Clock.AddHours(6);                                      // SetTime forward runs what it passes
        f.World.Step(1f);
        Assert.Equal(1, early);
    }

    [DataFact]
    public void ARestingPlayerRaisesStartAndFinish()
    {
        using var f = new Fixture();
        var alice = f.Join("Alice");
        var pc = f.Pc(alice);
        var log = new List<string>();
        f.World.Events.PlayerRestStarted += c => log.Add("start");
        f.World.Events.PlayerRested += c => log.Add("done");
        f.World.Events.PlayerRestCancelled += c => log.Add("cancel");
        pc.Actions.Add(new OpenWinter.Game.Spells.RestAction());
        for (int i = 0; i < 40; i++) f.World.Step(1f);
        Assert.Equal(new[] { "start", "done" }, log);
    }

    /// <summary>Request 486: a server-side system without a connection runs the DM actions through a <see cref="OpenWinter.Game.DungeonMaster.DmActor"/>.</summary>
    [DataFact]
    public void ASystemWithoutAConnectionDoesTheDmActions()
    {
        using var f = new Fixture();
        var alice = f.Join("Alice");
        var pc = f.Pc(alice);
        var npc = f.Npc(pc.Position + new Vector3(1, 0, 0));
        var ai = new OpenWinter.Game.DungeonMaster.DmActor("AI dungeon master");
        var w = f.World;

        Assert.True(OpenWinter.Game.DungeonMaster.DMActions.Say(w, ai, npc, "Who goes there?", 0));
        f.Tick();
        Assert.Contains(alice.Chat, c => c.Text == "Who goes there?" && c.Speaker == npc.Id);

        var spawned = OpenWinter.Game.DungeonMaster.DMCreator.Spawn(w, ai, "creature", "nw_goblina", f.Home, pc.Position + new Vector3(3, 0, 0), 0);
        Assert.IsType<Creature>(spawned);
        Assert.True(OpenWinter.Game.DungeonMaster.DMActions.GiveGold(w, ai, pc, 25));
        Assert.True(OpenWinter.Game.DungeonMaster.DMActions.Emote(w, ai, npc, 6, 2));

        // No body: no one to jump or to take items into. With a body they work.
        Assert.False(OpenWinter.Game.DungeonMaster.DMActions.JumpTo(w, ai, npc));
        ai.Body = f.Npc(pc.Position + new Vector3(-4, 0, 0));
        Assert.True(OpenWinter.Game.DungeonMaster.DMActions.JumpTo(w, ai, npc));

        Assert.True(OpenWinter.Game.DungeonMaster.DMActions.Kill(w, ai, npc));
        Assert.True(npc.IsDead);

        // A connection that is not a DM's is refused, as before.
        var session = f.Server.Sessions.First(s => s.Creature == pc);
        Assert.False(OpenWinter.Game.DungeonMaster.DMActions.Heal(w, session, npc));
        Assert.False(OpenWinter.Game.DungeonMaster.DMActions.Say(w, session, f.Npc(pc.Position), "me too", 0));
    }

    /// <summary>Request 488: narration reaches one player, an area, or everyone, with its style and the chat line.</summary>
    [DataFact]
    public void NarrationReachesTheRightPlayers()
    {
        using var f = new Fixture();
        var alice = f.Join("Alice");
        var bob = f.Join("Bob");
        var carol = f.Join("Carol");
        f.World.Jump(f.Pc(carol), new Location(f.Elsewhere.Id, Vector3.Zero, 0));
        f.Tick();
        foreach (var c in new[] { alice, bob, carol }) { c.Notifies.Clear(); c.Chat.Clear(); }
        static bool Told(Client c, string text) => c.Notifies.Any(n => n.Kind == "narrate" && n.Json.Contains(text));

        Assert.Equal(1, f.World.Narrate("just you", NarrateScope.Of(f.Pc(alice)), 2, "Ghost"));
        f.Tick();
        Assert.True(Told(alice, "just you"));
        Assert.True(alice.Notifies.First(n => n.Kind == "narrate").Json.Contains("\"style\":2"));
        Assert.True(alice.Notifies.First(n => n.Kind == "narrate").Json.Contains("Ghost"));
        Assert.False(Told(bob, "just you"));

        Assert.Equal(2, f.World.Narrate("the room", NarrateScope.Of(f.Home)));
        f.Tick();
        Assert.True(Told(alice, "the room") && Told(bob, "the room") && !Told(carol, "the room"));

        Assert.Equal(3, f.World.Narrate("  everyone  ", NarrateScope.All, 9));
        f.Tick();
        Assert.True(Told(carol, "everyone"));
        Assert.Equal("城主", JsonDocument.Parse(carol.Notifies.Last(n => n.Kind == "narrate").Json).RootElement.GetProperty("from").GetString());
        Assert.Contains(carol.Chat, c => c.Text == "everyone");
        Assert.Equal(0, f.World.Narrate("   ", NarrateScope.All));

        // The DM's action: aimed at a player, at the DM's own area by default, and refused for an empty text or a plain object.
        var dm = f.Join("Dana", dm: true);
        foreach (var c in new[] { alice, bob, carol }) c.Notifies.Clear();
        dm.Request("dm-action", new { action = "narrate", text = "to bob", target = bob.Me, value = 1 }); f.Tick();
        Assert.True(Told(bob, "to bob") && !Told(alice, "to bob"));
        dm.Request("dm-action", new { action = "narrate", text = "to the area" }); f.Tick();
        Assert.True(Told(alice, "to the area") && !Told(carol, "to the area"));
        Assert.False(OpenWinter.Game.DungeonMaster.DMActions.Narrate(f.World, new OpenWinter.Game.DungeonMaster.DmActor("AI"), "x", f.Npc(Vector3.Zero), 0));
        Assert.True(OpenWinter.Game.DungeonMaster.DMActions.Narrate(f.World, new OpenWinter.Game.DungeonMaster.DmActor("AI"), "from the AI", null, 0, "Narrator"));
        f.Tick();
        Assert.True(Told(carol, "from the AI"));
    }

    /// <summary>Request 490: dynamic quests live in the journal, are kept in the character's locals, and are raised as QuestChanged.</summary>
    [DataFact]
    public void DynamicQuestsAreKeptAndShown()
    {
        using var f = new Fixture();
        var alice = f.Join("Alice");
        var pc = f.Pc(alice);
        var journal = f.World.System<OpenWinter.Game.Players.JournalService>();
        var changes = new List<string>();
        f.World.Events.QuestChanged += (who, tag, state, removed) => changes.Add($"{tag}:{state}:{removed}");
        alice.Notifies.Clear();

        Assert.Equal(1, journal.SetDynamic(pc, "wolves", "The wolves", "Clear the pack.", 0, "Elder Mara"));
        f.Tick();
        var note = alice.Notifies.Single(n => n.Kind == "journal");
        var json = JsonDocument.Parse(note.Json).RootElement;
        Assert.Equal("dyn:wolves", json.GetProperty("tag").GetString());
        Assert.Equal("The wolves", json.GetProperty("name").GetString());
        Assert.Equal("Elder Mara", json.GetProperty("source").GetString());
        Assert.False(json.GetProperty("end").GetBoolean());

        var first = journal.Dynamic(pc, "wolves")!;
        f.World.Clock.AddHours(3);
        journal.SetDynamic(pc, "wolves", "The wolves", "Done.", OpenWinter.Game.Players.JournalService.DynamicDone, "Elder Mara");
        var again = Assert.Single(journal.ListDynamic(pc));
        Assert.Equal((1, "Done.", first.Day, first.Time), (again.State, again.Text, again.Day, again.Time));   // keeps when it was first written
        Assert.Equal(new[] { "wolves:0:False", "wolves:1:False" }, changes);

        // It is a local string of the character, so it goes with the save; the whole list goes to a window that opens.
        Assert.Contains(OpenWinter.Game.Players.JournalService.DynamicPrefix + "wolves", pc.Locals.Strings.Keys);
        alice.Notifies.Clear();
        journal.SendAll(pc);
        f.Tick();
        Assert.Contains(alice.Notifies, n => n.Kind == "journal" && n.Json.Contains("dyn:wolves"));

        Assert.Equal(0, journal.SetDynamic(pc, "  ", "no id", "x"));
        Assert.Equal(0, journal.SetDynamic(pc, "x", "   ", "x"));
        Assert.Equal(1, journal.RemoveDynamic(pc, "wolves"));
        Assert.Empty(journal.ListDynamic(pc));
        Assert.Equal(0, journal.RemoveDynamic(pc, "wolves"));
        Assert.Equal("wolves:0:True", changes[^1]);
    }

    /// <summary>Request 491: a requested check gives its numbers back and shows up in the combat log with the reason.</summary>
    [DataFact]
    public void ARequestedCheckGivesTheNumbersBack()
    {
        using var f = new Fixture();
        var alice = f.Join("Alice");
        var pc = f.Pc(alice);
        OpenWinter.Game.Rules.CheckResult? got = null;

        // An impossible DC fails, a DC of 0 passes (a skill check has no automatic result either way); the total is the die plus the bonus.
        var hard = OpenWinter.Game.Rules.ForkChecks.Request(f.World, pc, OpenWinter.Game.Rules.ForkChecks.Skill, 0, 200, "to hear the whisper", r => got = r)!.Value;
        Assert.Equal(hard, got);
        Assert.False(hard.Success);
        Assert.Equal(hard.Roll + hard.Bonus, hard.Total);
        Assert.Equal("to hear the whisper", hard.Reason);
        var easy = OpenWinter.Game.Rules.ForkChecks.Request(f.World, pc, OpenWinter.Game.Rules.ForkChecks.Skill, 0, 0)!.Value;
        Assert.True(easy.Success);

        // An ability check: die + the ability's modifier, no automatic result.
        var str = OpenWinter.Game.Rules.ForkChecks.Request(f.World, pc, OpenWinter.Game.Rules.ForkChecks.Ability, 0, 200)!.Value;
        Assert.False(str.Success);
        Assert.InRange(str.Roll, 1, 20);

        // A save: a natural 20 always succeeds and a natural 1 always fails, whatever the DC.
        int wins = 0, losses = 0;
        for (int i = 0; i < 200 && (wins == 0 || losses == 0); i++)
        {
            var save = OpenWinter.Game.Rules.ForkChecks.Request(f.World, pc, OpenWinter.Game.Rules.ForkChecks.Save, 1, 1000)!.Value;
            if (save.Roll == 20) { Assert.True(save.Success); wins++; }
            else Assert.False(save.Success);
            var cheap = OpenWinter.Game.Rules.ForkChecks.Request(f.World, pc, OpenWinter.Game.Rules.ForkChecks.Save, 1, 1)!.Value;
            if (cheap.Roll == 1) { Assert.False(cheap.Success); losses++; }
        }
        Assert.True(wins > 0 && losses > 0);

        // Nothing that is not a check.
        Assert.Null(OpenWinter.Game.Rules.ForkChecks.Request(f.World, pc, 7, 0, 10));
        Assert.Null(OpenWinter.Game.Rules.ForkChecks.Request(f.World, pc, OpenWinter.Game.Rules.ForkChecks.Save, 4, 10));

        // The player was told, in the log and as a notify.
        alice.Notifies.Clear();
        OpenWinter.Game.Rules.ForkChecks.Request(f.World, pc, OpenWinter.Game.Rules.ForkChecks.Ability, 2, 10, "to hold his breath");
        f.Tick();
        Assert.Contains(alice.Notifies, n => n.Kind == "check-result" && n.Json.Contains("to hold his breath"));

        // The DM's request.
        var dm = f.Join("Dana", dm: true);
        dm.Request("dm-action", new { action = "check", target = alice.Me, type = "save", value = 2, amount = 12, text = "the trap" });
        f.Tick();
        Assert.Contains(alice.Notifies, n => n.Kind == "check-result" && n.Json.Contains("the trap"));
    }

    /// <summary>Request 492: the fields of a system go into a saved game by themselves, so a system keeps its notes in fields.</summary>
    [DataFact]
    public void ASystemsFieldsGoWithTheSavedGame()
    {
        using var f = new Fixture();
        using var g = new Fixture();
        var mine = new NotesSystem(f.World) { Campaign = "The wolves of Saltmarsh" };
        mine.Cards["Mara"] = "gruff, honest";
        f.World.Systems.Add(mine);
        f.World.Events.At(f.World.Events.GameHours + 1, () => { });          // an alarm is not saved, and must not trouble the save
        f.World.Events.PlayerChatted += (_, _, _) => { };
        var theirs = new NotesSystem(g.World);
        g.World.Systems.Add(theirs);

        var snapshot = OpenWinter.Game.SaveGames.WorldSnapshot.Capture(f.World, out var lost);
        Assert.Empty(lost);
        var restored = OpenWinter.Game.SaveGames.WorldSnapshot.Apply(g.World, (System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse(snapshot.ToJsonString())!);
        Assert.DoesNotContain(restored.Warnings, w => w.Contains("NotesSystem"));
        Assert.Equal("The wolves of Saltmarsh", theirs.Campaign);
        Assert.Equal("gruff, honest", theirs.Cards["Mara"]);
    }
}
