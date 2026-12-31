using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// A creature boxed in by busy creatures: ActionMoveToObject used to charge the crowd, fail on OnBlocked and lose the
/// order (a cook taken hostage in the 冒泡锅炉 tavern stayed behind while the kobolds were destroyed and the quest
/// journal claimed she was rescued). Measured on the original (parity suite cook_blocked, lanes D vs G): for an
/// object target the original keeps the move alive and plans again once the way opens; a bare-point move gives up.
/// </summary>
public sealed class SurroundedMoveTests
{
    static (World World, Area Area) MakeWorld()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var world = new World(rm);
        world.Register(world.Module);
        var area = new Area { ResRef = "surround_test", Tag = "surround_test", Width = 4, Height = 4 };
        world.Register(area);
        world.Areas.Add(area);
        float s = 4 * Area.TileSize;
        area.Walkmesh.Add(new(0, 0, 0), new(s, 0, 0), new(s, s, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(s, s, 0), new(0, s, 0), 4, true);
        return (world, area);
    }

    static Creature Add(World world, Area area, float x, float y, string tag = "")
    {
        var c = world.Creatures.FromTemplate(new GffStruct());
        c.Tag = tag;
        c.AppearanceType = 1; // human: CREPERSPACE 0.4, PERSPACE 0.3
        c.WalkRate = 1.75f;
        c.RunRate = 3.5f;
        c.MaxHitPoints = c.CurrentHitPoints = 10;
        world.Register(c);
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

    /// <summary>Six busy goblins in a ring of 1.05 m round (14, 22): inside each one's planning circle, so the start
    /// cell is covered and no route exists. The same hexagon as cook_blocked lane D.</summary>
    static (Creature[] Ring, Creature Walker) Surrounded(World world, Area area, float y)
    {
        var walker = Add(world, area, 14f, y, "walker");
        var ring = new[]
        {
            Add(world, area, 15.05f, y, "r1"), Add(world, area, 14.525f, y + 0.909f, "r2"),
            Add(world, area, 13.475f, y + 0.909f, "r3"), Add(world, area, 12.95f, y, "r4"),
            Add(world, area, 13.475f, y - 0.909f, "r5"), Add(world, area, 14.525f, y - 0.909f, "r6"),
        };
        Perceive(ring.Append(walker).ToArray());
        foreach (var r in ring) r.Actions.Add(new WaitAction { Remaining = 120f });
        return (ring, walker);
    }

    [DataFact]
    public void AMoveToObjectSurroundedByBusyCreaturesWaitsAndWalksOutWhenTheRingOpens()
    {
        var (world, area) = MakeWorld();
        var (ring, walker) = Surrounded(world, area, 22f);
        var goal = new Waypoint { Tag = "goal" };
        world.Register(goal);
        world.AddToArea(goal, area, new Vector3(34f, 22f, 0), 0);
        var move = new MoveAction { TargetObject = goal.Id, Run = true, Range = 1f };
        walker.Actions.Add(move);
        Run(world, 1f);
        Assert.Contains(move, walker.Actions);                       // still in its move action (not failed, not lost)
        // It creeps up against the ring (the original's walker did 14.0 -> 14.20 in cook_blocked lane D) but never
        // passes through it.
        Assert.InRange(walker.Position.X, 14f, 14.35f);
        Assert.Equal(22f, walker.Position.Y, 2);
        // The ring opens (the kobolds leave): the move plans again and reaches the goal.
        foreach (var r in ring) r.Actions.Clear();
        world.Destroy(ring[0]);
        Run(world, 12f);
        Assert.Empty(walker.Actions);
        Assert.True(Vector3.Distance(walker.Position, goal.Position) < 2f, $"stopped at {walker.Position}");
    }

    [DataFact]
    public void AMoveToALocationSurroundedByBusyCreaturesStillGivesUp()
    {
        // Measured control (cook_blocked lane G): ActionMoveToLocation to a bare point fails against the ring at once;
        // only an object move (lane D) waits for the way out.
        var (world, area) = MakeWorld();
        var (_, walker) = Surrounded(world, area, 34f);
        var move = new MoveAction { Target = new Vector3(34f, 34f, 0), Run = true, Range = 1f };
        walker.Actions.Add(move);
        Run(world, 1f);
        Assert.Empty(walker.Actions);
        Assert.True(walker.Position.X < 14.5f, $"charged to {walker.Position}");
    }
}
