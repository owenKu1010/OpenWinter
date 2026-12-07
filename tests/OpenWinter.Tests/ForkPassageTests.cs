using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 92: passages through walls (passwall, phase door) and the way to a place (find the path).</summary>
public class ForkPassageTests
{
    /// <summary>A 40 m square floor cut in two by a wall from x 10 to 12.</summary>
    static (World W, Area Area) Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        var area = new Area { ResRef = "passage", Tag = "passage", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        float s = 4 * Area.TileSize;
        area.Walkmesh.Add(new(0, 0, 0), new(s, 0, 0), new(s, s, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(s, s, 0), new(0, s, 0), 4, true);
        area.Walkmesh.Add(new(10, 0, 0), new(12, 0, 0), new(12, s, 0), 2, false);
        area.Walkmesh.Add(new(10, 0, 0), new(12, s, 0), new(10, s, 0), 2, false);
        return (w, area);
    }

    static Creature Spawn(World w, Area area, Vector3 at)
    {
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.AppearanceType = 6;
        w.Register(c);
        w.AddToArea(c, area, at, 0);
        return c;
    }

    static bool Through(Area area) => area.Walkmesh.Trace(new(5, 5, 0), new(20, 5, 0)) >= 0.999f;

    [Fact]
    public void APassageGoesThroughTheWallUntilItClosesAndPutsOutWhoeverIsInside()
    {
        var (w, area) = Make();
        var rule = w.System<ForkPassage>();
        Assert.False(Through(area));
        Assert.Null(area.Pathfinder.FindPath(new(5, 5, 0), new(20, 5, 0)));
        Assert.Equal(0, rule.Open(area, new(8, 5, 0), 0, 0));

        int id = rule.Open(area, new(8, 5, 0), 0, 6);
        Assert.True(id > 0);
        Assert.True(Through(area));
        Assert.NotNull(area.Pathfinder.FindPath(new(5, 5, 0), new(20, 5, 0)));
        Assert.Equal(id, rule.At(area, new(11, 5, 0)));
        Assert.Equal(0, rule.At(area, new(11, 15, 0)));
        Assert.Contains(ForkPassage.Prefix + id, area.Locals.Strings.Keys);

        // A tile rebuild (or a load) loses the ground: the next look puts it back.
        area.Walkmesh.RemoveOwner(-0x20000000 - id);
        Assert.False(Through(area));
        rule.Step(5f);
        Assert.True(Through(area));

        var walker = Spawn(w, area, new(11.5f, 5, 0));
        Assert.True(rule.Close(id));
        Assert.False(Through(area));
        Assert.True(walker.Position.X > 12, $"put out at {walker.Position}");
        Assert.DoesNotContain(ForkPassage.Prefix + id, area.Locals.Strings.Keys);
        Assert.False(rule.Close(id));
    }

    [Fact]
    public void ATimedPassageCloses()
    {
        var (w, area) = Make();
        var rule = w.System<ForkPassage>();
        int id = rule.Open(area, new(8, 5, 0), 0, 6, seconds: 1);
        for (int i = 0; i < 3; i++) rule.Step(0.3f);
        Assert.True(Through(area));
        for (int i = 0; i < 3; i++) rule.Step(0.3f);
        Assert.False(Through(area));
        Assert.Equal(-1, rule.Left(id));
    }

    [Fact]
    public void APhaseDoorIsThereOnlyWhileOneWhoMayUseItIsNear()
    {
        var (w, area) = Make();
        var rule = w.System<ForkPassage>();
        var mage = Spawn(w, area, new(3, 30, 0));
        int id = rule.Open(area, new(8, 5, 0), 0, 6, only: [mage.Id]);
        Assert.False(Through(area));
        w.Jump(mage, new Location(area.Id, new(7, 5, 0), 0));
        rule.Step(0.3f);
        Assert.True(Through(area));
        w.Jump(mage, new Location(area.Id, new(3, 30, 0), 0));
        rule.Step(0.3f);
        Assert.False(Through(area));
        var friend = Spawn(w, area, new(7, 5, 0));
        Assert.True(rule.Allow(id, friend.Id));
        Assert.True(Through(area));
    }

    [Fact]
    public void ARouteGoesRoundADifficultPatchWhenTheWayAroundIsCheaper()
    {
        var (w, area) = Make();
        var start = new System.Numerics.Vector3(5, 5, 0);
        var goal = new System.Numerics.Vector3(5, 30, 0);
        bool Mud(float x, float y) => x is > 3 and < 8 && y is > 15 and < 20;
        var straight = area.Pathfinder.FindPath(start, goal);
        Assert.Single(straight!);
        var round = area.Pathfinder.FindPath(start, goal, 60000, null, 0, (x, y) => Mud(x, y) ? 1 : 0);
        Assert.NotNull(round);
        Assert.True(round!.Count > 1);
        var from = start;
        foreach (var to in round)
        {
            for (int i = 0; i <= 40; i++) Assert.False(Mud(from.X + (to.X - from.X) * i / 40f, from.Y + (to.Y - from.Y) * i / 40f));
            from = to;
        }
        Assert.Single(area.Pathfinder.FindPath(start, goal, 60000, null, 0, null)!);          // nothing marked: as before
    }

    [Fact]
    public void FindThePathPointsTheWayAndTellsTheTrapsOnIt()
    {
        var (w, area) = Make();
        var c = Spawn(w, area, new(5, 5, 0));
        var target = new Location(area.Id, new(5, 30, 0), 0);
        Assert.Equal(target, ForkFindPath.Next(w, c, target, out var via, out int transitions));
        Assert.Null(via);
        Assert.Equal(0, transitions);
        Assert.InRange(ForkFindPath.Direction(w, c, target)!.Value, 85f, 95f);

        // Beyond the wall there is no way, until a passage opens one.
        var beyond = new Location(area.Id, new(20, 5, 0), 0);
        Assert.Null(ForkFindPath.Direction(w, c, beyond));
        w.System<ForkPassage>().Open(area, new(8, 5, 0), 0, 6);
        Assert.InRange(ForkFindPath.Direction(w, c, beyond)!.Value, 0f, 5f);

        var trap = new Trigger { TriggerType = Trigger.TypeTrap };
        trap.Geometry.AddRange([new(4, 15, 0), new(6, 15, 0), new(6, 17, 0), new(4, 17, 0)]);
        ((ITrappable)trap).IsTrapped = true;
        w.Register(trap);
        w.AddToArea(trap, area, new(5, 16, 0), 0);
        Assert.Same(trap, Assert.Single(ForkFindPath.Traps(w, c, target)));
        Assert.Empty(ForkFindPath.Traps(w, c, beyond));
        trap.Trap.Active = false;
        Assert.Empty(ForkFindPath.Traps(w, c, target));
    }

    [Fact]
    public void FindThePathTellsWhatTheNextStepTakes()                                   // 接口 546
    {
        var (w, area) = Make();
        var c = Spawn(w, area, new(5, 5, 0));
        var target = new Location(area.Id, new(5, 30, 0), 0);
        Assert.Equal(ForkFindPath.Walk, ForkFindPath.Action(w, c, target, out var at));
        Assert.Null(at);
        var beyond = new Location(area.Id, new(20, 5, 0), 0);
        Assert.Equal(ForkFindPath.NoWay, ForkFindPath.Action(w, c, beyond, out _));            // the wall
        w.System<ForkPassage>().Open(area, new(8, 5, 0), 0, 6);
        Assert.Equal(ForkFindPath.Walk, ForkFindPath.Action(w, c, beyond, out _));
    }
}
