using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Rules;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>A player who attacks a neutral creature makes an enemy of it (repadjust.2da).</summary>
public class AttackReputationTests
{
    const int Commoner = FactionTable.Commoner, Merchant = FactionTable.Merchant;

    static (World World, Func<string, int, float, bool, Creature> Spawn) FlatArea()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var world = new World(rm);
        world.EnableScripts();
        world.Register(world.Module);
        world.Factions.LoadStandard();
        var area = new Area { ResRef = "rep_test", Tag = "rep_test", Width = 4, Height = 4 };
        world.Register(area);
        world.Areas.Add(area);
        area.Walkmesh.Add(new(0, 0, 0), new(40, 0, 0), new(40, 40, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(40, 40, 0), new(0, 40, 0), 4, true);
        return (world, (tag, faction, x, pc) =>
        {
            var c = new Creature { Tag = tag, Faction = faction, Race = 6, CurrentHitPoints = 200, MaxHitPoints = 200, PerceptionRange = 9, Name = new LocString(tag) };
            if (pc) c.Player = new PlayerSession { Connection = LoopbackConnection.CreatePair().Server, PlayerName = tag, Creature = c };
            world.AddToArea(c, area, new Vector3(x, 10, 0), 0);
            CreatureRules.EnsureInit(world, c);
            return c;
        });
    }

    static void Tick(World world, float seconds) { for (float t = 0; t < seconds; t += 0.1f) world.Step(0.1f); }

    [DataFact]
    public void AttackingANeutralTurnsItAndItsFriendsHostile()
    {
        var (world, spawn) = FlatArea();
        var pc = spawn("pc", FactionTable.PlayerFaction, 10, true);
        var victim = spawn("victim", Commoner, 11, false);
        var friend = spawn("friend", Commoner, 12, false);
        var stranger = spawn("stranger", Merchant, 13, false);
        world.Factions.SetFactionReputation(Merchant, Commoner, 50);
        Tick(world, 7);
        var feed = world.System<ReactionFeed>();
        Assert.Equal(ReactionFeed.Neutral, feed.Of(victim, pc));

        victim.Actions.Clear();
        pc.Actions.Add(new Game.Combat.AttackAction { Target = victim.Id });
        Tick(world, 4);

        Assert.Equal(ReactionFeed.Hostile, feed.Of(victim, pc));
        Assert.Equal(ReactionFeed.Hostile, feed.Of(friend, pc));
        Assert.Equal(ReactionFeed.Neutral, feed.Of(stranger, pc));
    }

    [DataFact]
    public void AnNpcsAttackChangesNoReputation()
    {
        var (world, spawn) = FlatArea();
        var bully = spawn("bully", Merchant, 10, false);
        var victim = spawn("victim", Commoner, 11, false);
        world.Factions.SetFactionReputation(Commoner, Merchant, 50);
        Tick(world, 7);
        bully.Actions.Add(new Game.Combat.AttackAction { Target = victim.Id });
        Tick(world, 4);
        Assert.Equal(50, world.Factions.ReputationOf(victim, bully));
    }
}
