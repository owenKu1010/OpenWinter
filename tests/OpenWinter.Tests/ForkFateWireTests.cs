using System.Numerics;
using System.Text.Json;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 100 over the real wire (GameServer and a loopback client, no module needed): the asked player's client gets fate-ask and its answer counts.</summary>
public class ForkFateWireTests
{
    [DataFact]
    public void FatesProofAskReachesThePlayersClientAndItsAnswerCounts()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var world = new World(rm);
        world.Register(world.Module);
        world.Factions.LoadStandard();
        var area = new Area { ResRef = "wire_test", Tag = "wire_test", Width = 4, Height = 4 };
        world.Register(area);
        world.Areas.Add(area);
        area.Walkmesh.Add(new(0, 0, 0), new(40, 0, 0), new(40, 40, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(40, 40, 0), new(0, 40, 0), 4, true);
        var server = new GameServer(world, new ServerOptions());
        var (client, serverEnd) = LoopbackConnection.CreatePair();
        var session = server.Accept(serverEnd);

        Creature Make(string tag, bool pc, float x)
        {
            var c = world.Creatures.FromTemplate(new GffStruct());
            c.Tag = tag; c.Race = 6; c.Name = new LocString(tag);
            c.Classes.Add(new CreatureClass { Class = 4, Level = 5 });
            c.MaxHitPoints = c.CurrentHitPoints = 500;
            c.Faction = pc ? FactionTable.PlayerFaction : FactionTable.Hostile;
            world.Register(c);
            world.AddToArea(c, area, new Vector3(x, 10, 0), 0);
            CreatureRules.EnsureInit(world, c);
            return c;
        }
        var me = Make("me", true, 10);
        var foe = Make("foe", false, 11);
        session.Creature = me; session.HelloReceived = true; me.Player = session;
        me.Locals.Ints[ForkLuck.Fate] = 2;
        me.Locals.Ints[ForkLuck.FateKinds] = ForkLuck.FateAttack;
        me.Locals.Ints[ForkLuck.FateWhen] = 3;

        var notes = new List<(string Kind, string Json)>();
        void Pump() { while (client.TryReceive(out var m)) { var r = new MessageReader(m); if (r.Type == MessageType.Notify) { var n = NotifyMessage.Read(r); notes.Add((n.Kind, n.Json)); } } }
        void Tick(int frames) { for (int i = 0; i < frames; i++) server.Tick(1f / 30); Pump(); }
        void Request(string kind, object data) { client.Send(new ClientRequestMessage { Kind = kind, Json = JsonSerializer.Serialize(data) }.Write()); Tick(2); }

        var combat = world.System<CombatSystem>();
        combat.Dice = new ScriptedDice(7, 20, 5, 5, 5, 5, 5, 5, 5, 5);
        var rules = (CreatureCombatRules)combat.Rules;
        var (main, _, _) = rules.Weapons(foe);
        int hp = me.CurrentHitPoints;
        var o = combat.Resolve(rules.Context(foe, me, main, false, combat.Dice), 1f, 0.5f);
        Assert.True(o.Hit);
        Tick(3);
        var ask = Assert.Single(notes, n => n.Kind == "fate-ask");
        Assert.Contains(foe.Id.ToString(), ask.Json);
        Tick(60);                                                   // two seconds: the blow is still held
        Assert.Equal(hp, me.CurrentHitPoints);
        Request("fate-answer", new { use = true });
        Tick(60);
        Assert.Equal(1, me.Locals.Ints[ForkLuck.Fate]);
        Assert.True(me.CurrentHitPoints < hp);

        Request("fate-save", new { use = false });
        Assert.Equal(0, me.Locals.Ints[ForkLuck.FateSaveUse]);
        Request("fate-save", new { use = true });
        Assert.Equal(1, me.Locals.Ints[ForkLuck.FateSaveUse]);
        Request("fate-save", new { use = true, maxMiss = 3, minDc = 16 });
        Assert.Equal(3, me.Locals.Ints[ForkLuck.FateSaveMaxMiss]);
        Assert.Equal(16, me.Locals.Ints[ForkLuck.FateSaveMinDc]);
    }
}
