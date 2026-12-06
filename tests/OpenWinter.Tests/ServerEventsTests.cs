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
    sealed class Client
    {
        public required LoopbackConnection Connection;
        public readonly List<ChatMessage> Chat = new();
        public uint Me;
        public void Pump()
        {
            while (Connection.TryReceive(out var data))
            {
                var r = new MessageReader(data);
                if (r.Type == MessageType.Chat) Chat.Add(ChatMessage.Read(r));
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
}
