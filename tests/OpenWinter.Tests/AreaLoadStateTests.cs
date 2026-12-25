using System.Numerics;
using System.Text.Json;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Society;
using OpenWinter.Game.WorldObjects;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// A save load (already-placed entry) must give the client the same script-made area state an area transition
/// gives: the area message carries the GIT's music values, so a track a heartbeat script changed is lost unless
/// the state is sent again. Reproduce with the apprentice-quarters save: the room's heartbeat switched the music
/// (from the GIT's 25 to 38), and loading the save played 25 again.
/// A creature already in her area never went through AddToArea, so the hooks that run there have to be run for her
/// by EnterArea too: the area's default UI discovery mask, her party, and the lasting areas of effect and forced
/// daylight her client's area load drops.
/// </summary>
public sealed class AreaLoadStateTests
{
    sealed class Harness
    {
        public required World World;
        public required Area Area;
        public required Creature Pc;
        public required GameServer Server;
        public required PlayerSession Session;
        public required LoopbackConnection Client;
    }

    static Harness Make()
    {
        var resources = new ResMan(TestData.Paths);
        resources.AddBaseGame(includeUserOverride: false);
        var world = new World(resources);
        world.Register(world.Module);
        var area = new Area { ResRef = "areasync", Name = new LocString("Sync Hall"), Width = 4, Height = 4, MusicDay = 25, MusicNight = 25, MusicBattle = 40 };
        world.Register(area); world.Areas.Add(area);
        var env = AreaSettings.Of(world, area);
        env.MusicDay = 38; env.MusicNight = 38;   // what a MusicBackgroundChangeDay script did
        var pc = new Creature { Tag = "pc", Name = new LocString("Tester") };
        world.Register(pc);
        world.AddToArea(pc, area, new Vector3(20, 20, 0), 0);

        var server = new GameServer(world, new ServerOptions { StartArea = area.ResRef, DefaultAppearance = 1, Vault = VaultMode.Local });
        var pair = LoopbackConnection.CreatePair();
        server.Accept(pair.Server);
        var session = server.Sessions.Single();
        session.Creature = pc;
        session.Area = area;
        pc.Player = session;
        // Drain what the session setup sent (the area picture, clock, spawns...).
        while (pair.Client.TryReceive(out _)) { }
        return new Harness { World = world, Area = area, Pc = pc, Server = server, Session = session, Client = pair.Client };
    }

    static List<NotifyMessage> EnterAgain(World world, Area area, GameServer server, PlayerSession session, LoopbackConnection client)
    {
        session.Area = area;
        server.EnterArea(session, area, session.Creature!.Position, 0, alreadyPlaced: true);
        var notes = new List<NotifyMessage>();
        while (client.TryReceive(out var bytes))
        {
            var r = new MessageReader(bytes);
            if (r.Type == MessageType.Notify) notes.Add(NotifyMessage.Read(r));
        }
        return notes;
    }

    [DataFact]
    public void EnterAreaSendsScriptChangedMusicForAnAlreadyPlacedPlayer()
    {
        var h = Make();
        h.Session.Area = h.Area;
        h.Server.EnterArea(h.Session, h.Area, h.Pc.Position, 0, alreadyPlaced: true);

        var audio = new List<string>();
        var kinds = new List<string>();
        while (h.Client.TryReceive(out var bytes))
        {
            var r = new MessageReader(bytes);
            if (r.Type != MessageType.Notify) continue;
            var n = NotifyMessage.Read(r);
            kinds.Add(n.Kind);
            if (n.Kind == "area-audio") audio.Add(n.Json);
        }
        Assert.Single(audio);
        using var doc = JsonDocument.Parse(audio[0]);
        Assert.Equal(38, doc.RootElement.GetProperty("musicDay").GetInt32());
        Assert.Equal(38, doc.RootElement.GetProperty("musicNight").GetInt32());
        Assert.Contains("weather", kinds);
    }

    [DataFact]
    public void EnterAreaGivesAnAlreadyPlacedPlayerTheAreasDefaultUiDiscoveryMask()
    {
        var h = Make();
        h.World.System<UiDiscoveryDefaults>().Set(h.Area.Id, 1, 2, false);   // creatures: masks off the area
        var notes = EnterAgain(h.World, h.Area, h.Server, h.Session, h.Client);
        Assert.Equal(2, h.Pc.UiDiscoveryMask);
        Assert.Contains(notes, n => n.Kind == "ui-discovery" && n.Subject == h.Pc.Id);
    }

    [DataFact]
    public void EnterAreaPutsAnAlreadyPlacedPlayerInAParty()
    {
        var h = Make();
        h.Pc.Faction = FactionTable.PlayerFaction;   // as a load leaves her: no party faction yet
        Assert.False(FactionTable.IsPartyFaction(h.Pc.Faction));
        EnterAgain(h.World, h.Area, h.Server, h.Session, h.Client);
        Assert.True(FactionTable.IsPartyFaction(h.Pc.Faction));
        Assert.Contains(h.Pc.Id, h.World.System<PartyService>().PartyOf(h.Pc).Select(c => c.Id));
    }

    [DataFact]
    public void EnterAreaSendsTheAreasLastingAreasOfEffectAgain()
    {
        var h = Make();
        var effects = h.World.System<EffectSystem>();
        var e = new Effect { Type = 34, SubType = 0, Creator = h.Pc.Id, SpellId = 362, CasterLevel = 5 };
        e.Ints[0] = 0;   // vfx_persistent.2da row 0
        var aoe = effects.CreateAreaOfEffect(e, h.Area, new Vector3(24, 24, 0), 0, null, h.World.Time + 600);
        Assert.NotNull(aoe);
        while (h.Client.TryReceive(out _)) { }

        var notes = EnterAgain(h.World, h.Area, h.Server, h.Session, h.Client);
        var created = notes.Where(n => n.Kind == "aoe-created" && n.Subject == h.Area.Id).ToList();
        Assert.Single(created);
        using var doc = JsonDocument.Parse(created[0].Json);
        Assert.Equal(aoe!.Id, doc.RootElement.GetProperty("id").GetUInt32());
        Assert.Equal(0, doc.RootElement.GetProperty("aoe").GetInt32());
    }

    [DataFact]
    public void EnterAreaSendsTheForcedDaylightAgain()
    {
        var h = Make();
        h.Pc.ForcedDaylight = 0;   // DayToNight on her, before the save was loaded
        h.Pc.ForcedDaylightArea = h.Area.Id;
        var notes = EnterAgain(h.World, h.Area, h.Server, h.Session, h.Client);
        var night = notes.Where(n => n.Kind == "day-night").ToList();
        var one = Assert.Single(night);
        using var doc = JsonDocument.Parse(one.Json);
        Assert.True(doc.RootElement.GetProperty("night").GetBoolean());
    }
}
