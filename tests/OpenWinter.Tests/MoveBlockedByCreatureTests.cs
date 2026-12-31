using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// ActionMoveToObject walking into a busy creature: the original bumps (OnBlocked runs), keeps the order and walks
/// on once the way is clear; a bare-point ActionMoveToLocation fails instead (parity suite cook_blocked lanes C/D
/// vs G; coll_move late/far).
/// </summary>
public sealed class MoveBlockedByCreatureTests
{
    // Same fixture as PersonalSpaceTests.WalkingIntoABusyCreatureStopsTheWalker: the path is planned while the
    // other goblin is idle, it turns busy on the way, and the walker walks straight into it.
    static (World World, Area Area) MakeWorld()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var world = new World(rm);
        world.Register(world.Module);
        var area = new Area { ResRef = "bump_test", Tag = "bump_test", Width = 4, Height = 4 };
        world.Register(area);
        world.Areas.Add(area);
        area.Walkmesh.Add(new(0, 0, 0), new(40, 0, 0), new(40, 40, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(40, 40, 0), new(0, 40, 0), 4, true);
        return (world, area);
    }

    static Creature Add(World world, Area area, float x, float y)
    {
        var c = new Creature { AppearanceType = 86, CurrentHitPoints = 10, MaxHitPoints = 10 }; // goblin
        world.AddToArea(c, area, new Vector3(x, y, 0), 0);
        return c;
    }

    static void Perceive(params Creature[] all)
    {
        foreach (var a in all)
            foreach (var b in all)
                if (a != b) a.Society.Seen.Add(b.Id);
    }

    static void Run(World world, float seconds)
    {
        for (float t = 0; t < seconds; t += 1 / 30f) world.Step(1 / 30f);
    }

    [DataFact]
    public void AnObjectMoveBlockedByABusyCreatureKeepsTheOrder()
    {
        var (world, area) = MakeWorld();
        var walker = Add(world, area, 14, 5);
        var blocker = Add(world, area, 20, 5);
        Perceive(walker, blocker);
        var goal = new Waypoint { Tag = "goal" };
        world.AddToArea(goal, area, new Vector3(28, 5, 0), 0);
        var move = new MoveAction { TargetObject = goal.Id, Run = true, Range = 1f };
        walker.Actions.Add(move);
        Run(world, 0.2f);
        blocker.Actions.Add(new WaitAction { Remaining = 60 }); // busy after the walker planned its straight path
        Run(world, 4f);
        // The bump ran OnBlocked naming the blocker, and the order is still there: not failed, not lost.
        Assert.Contains(move, walker.Actions);
        Assert.Equal(blocker.Id, walker.LastBlockingDoor);
        Assert.True(walker.Position.X < 20f, $"passed the blocker: {walker.Position}");
        // The blocker steps out of the way: the move plans again and reaches the goal.
        world.Destroy(blocker);
        Run(world, 8f);
        Assert.Empty(walker.Actions);
        Assert.True(Vector3.Distance(walker.Position, goal.Position) < 2f, $"stopped at {walker.Position}");
    }

    [DataFact]
    public void APointMoveBlockedByABusyCreatureStillFails()
    {
        // Measured control (cook_blocked lane G, coll_move late/far): ActionMoveToLocation to a bare point fails
        // when it bumps a busy creature; only an object move keeps the order.
        var (world, area) = MakeWorld();
        var walker = Add(world, area, 14, 14);
        var blocker = Add(world, area, 20, 14);
        Perceive(walker, blocker);
        walker.Actions.Add(new MoveAction { Target = new Vector3(28, 14, 0), Run = true, Range = 1f });
        Run(world, 0.2f);
        blocker.Actions.Add(new WaitAction { Remaining = 60 }); // same late-busy setup as the object move
        Run(world, 4f);
        Assert.Empty(walker.Actions);
        Assert.Equal(blocker.Id, walker.LastBlockingDoor);
        Assert.True(walker.Position.X < 20f, $"charged through to {walker.Position}");
    }
}
