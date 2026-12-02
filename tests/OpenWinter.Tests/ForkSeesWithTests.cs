using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Society;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Seeing through a companion's eyes (OW_SEES_WITH): what it perceives is shown to the player, nothing else changes.</summary>
public class ForkSeesWithTests
{
    [DataFact]
    public void APlayerIsShownWhatTheCreatureWhoseEyesItSharesPerceives()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var world = new World(rm);
        var area = new Area(); world.Register(area); world.Areas.Add(area);
        Creature Add(Vector3 at) { var c = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10, Faction = 1 }; world.AddToArea(c, area, at, 0, exact: true, enterEvent: false); return c; }
        var pc = Add(default);
        var dragon = Add(new(200, 0, 0));
        var foe = Add(new(202, 0, 0));
        var server = new GameServer(world);
        var (_, endpoint) = LoopbackConnection.CreatePair();
        pc.Player = server.Accept(endpoint);
        pc.Player.Creature = pc; pc.Player.Area = area;
        var perception = world.System<PerceptionSystem>();
        perception.Update(pc);
        perception.Update(dragon);
        Assert.Equal(new CreatureVisibilityFeed.Visibility(false, false), CreatureVisibilityFeed.Read(world, pc, foe));

        pc.Locals.Objects[ForkSeesWith.Local] = dragon.Id;
        Assert.Same(dragon, ForkSeesWith.Eyes(world, pc));
        Assert.True(CreatureVisibilityFeed.Read(world, pc, foe)!.seen);
        Assert.DoesNotContain(foe.Id, pc.Society.Seen);                       // the character itself still doesn't see it

        dragon.IsDead = true;                                                  // dead eyes show nothing
        Assert.Null(ForkSeesWith.Eyes(world, pc));
        dragon.IsDead = false;
        pc.Locals.Objects.Remove(ForkSeesWith.Local);
        Assert.False(CreatureVisibilityFeed.Read(world, pc, foe)!.seen);
    }
}
