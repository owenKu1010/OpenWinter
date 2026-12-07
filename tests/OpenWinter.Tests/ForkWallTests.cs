using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Society;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 241: a script's wall (astral wall), a placeable that blocks walking and sight, has hit points and runs out.</summary>
public class ForkWallTests
{
    static (World W, Area Area) Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        var area = new Area { ResRef = "wall", Tag = "wall", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        float s = 4 * Area.TileSize;
        area.Walkmesh.Add(new(0, 0, 0), new(s, 0, 0), new(s, s, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(s, s, 0), new(0, s, 0), 4, true);
        return (w, area);
    }

    static bool Through(Area area) => area.Walkmesh.Trace(new(5, 10, 0), new(30, 10, 0)) >= 0.999f;

    [Fact]
    public void AWallBlocksWalkingAndSightUntilItsTimeRunsOut()
    {
        var (w, area) = Make();
        var rule = w.System<ForkWall>();
        var p = new Placeable { Static = true };
        w.Register(p);
        w.AddToArea(p, area, new Vector3(20, 10, 0), 0);
        p.FacingDegrees = 90;                                   // lying along y, across the way from x 5 to 30
        Assert.True(Through(area));
        Assert.True(LineOfSight.Clear(w, area, new(15, 10, 0), new(25, 10, 0)));
        Assert.False(rule.Make(p, 0, 3, 0.1f, 30, 0));

        Assert.True(rule.Make(p, 6, 3, 0.05f, 30, 2));
        Assert.False(Through(area));
        Assert.Null(area.Walkmesh.GroundHeight(20, 10, 0));
        Assert.NotNull(area.Walkmesh.GroundHeight(20, 14, 0));      // past its end
        Assert.False(LineOfSight.Clear(w, area, new(15, 10, 0), new(25, 10, 0)));
        Assert.True(LineOfSight.Clear(w, area, new(15, 15, 0), new(25, 15, 0)));
        Assert.Equal((false, 30, 30), (p.Static, p.HitPoints, p.CurrentHitPoints));
        Assert.Equal(1, area.Locals.Ints[ForkWall.AreaLocal]);

        // a load or a tile rebuild finds it again by its local
        area.Walkmesh.RemoveOwner((int)p.Id);
        Assert.True(Through(area));
        WalkmeshBuilder.Refresh(w, p);
        Assert.False(Through(area));

        rule.Step(0.5f);                                        // finds it; not a second yet
        rule.Step(1f);
        Assert.False(p.IsDestroyed);
        Assert.Equal(0.5f, ForkWall.Of(p)!.Value.Left, 2);
        rule.Step(1f);
        Assert.True(p.IsDestroyed);
        Assert.True(Through(area));
    }

    /// <summary>接口 291: a wall may stop only walking or only sight, and says so in its local.</summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void AWallMayStopOnlyOneOfWalkingAndSight(bool movement, bool sight)
    {
        var (w, area) = Make();
        var rule = w.System<ForkWall>();
        var p = new Placeable();
        w.Register(p);
        w.AddToArea(p, area, new Vector3(20, 10, 0), 0);
        p.FacingDegrees = 90;
        Assert.False(rule.Blocking(p, movement, sight));        // not a wall yet
        Assert.True(rule.Make(p, 6, 3, 0.05f, 10, 20));
        Assert.True(rule.Blocking(p, movement, sight));
        void Check()
        {
            Assert.Equal(!movement, Through(area));
            Assert.Equal(!movement, area.Walkmesh.GroundHeight(20, 10, 0) != null);
            Assert.Equal(!sight, LineOfSight.Clear(w, area, new(15, 10, 0), new(25, 10, 0)));
        }
        Check();
        rule.Step(0.5f);
        rule.Step(1f);                                          // the time counted down keeps what it stops
        area.Walkmesh.RemoveOwner((int)p.Id);                   // and so does a load or a rebuild
        WalkmeshBuilder.Refresh(w, p);
        Check();
        Assert.Equal((movement, sight), (ForkWall.Of(p)!.Value.BlocksMovement, ForkWall.Of(p)!.Value.BlocksSight));
        Assert.True(rule.Blocking(p, true, true));
        Assert.False(Through(area));
    }

    [Fact]
    public void ABrokenWallLeavesTheWayOpen()
    {
        var (w, area) = Make();
        var p = new Placeable();
        w.Register(p);
        w.AddToArea(p, area, new Vector3(20, 10, 0), 0);
        p.FacingDegrees = 90;
        Assert.True(w.System<ForkWall>().Make(p, 6, 3, 0.05f, 10, 0));
        Assert.False(Through(area));
        w.Destroy(p);
        Assert.True(Through(area));
        Assert.True(LineOfSight.Clear(w, area, new(15, 10, 0), new(25, 10, 0)));
    }

    [DataFact]
    public void PlayersSeeAWallAsABoxOfItsSize()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, client) = f.Join("Wall watcher");
        var w = f.Server.World;
        var pc = session.Creature!;
        f.Server.Tick(.01f); ModuleTransitionTests.Fixture.Drain(client);
        var p = new Placeable();
        w.Register(p);
        w.AddToArea(p, pc.Area!, pc.Position + new Vector3(3, 0, 0), 0);
        f.Server.Tick(.01f);
        List<OpenWinter.Net.SpawnMessage> Spawns() => ModuleTransitionTests.Fixture.Drain(client)
            .Select(b => new OpenWinter.Net.MessageReader(b)).Where(r => r.Type == OpenWinter.Net.MessageType.Spawn)
            .Select(OpenWinter.Net.SpawnMessage.Read).Where(s => s.ObjectId == p.Id).ToList();
        Assert.Equal("", Assert.Single(Spawns()).Extra);           // an ordinary placeable first

        Assert.True(w.System<ForkWall>().Make(p, 3, 2.5f, 0.1f, 10, 0));
        f.Server.Tick(.01f);
        var wall = Assert.Single(Spawns());                         // sent again, now as a wall (thin walls drawn at least 0.5 m)
        Assert.Equal("{\"wall\":[3,2.5,0.1]}", wall.Extra);

        Assert.True(w.System<ForkWall>().Blocking(p, false, true));    // 接口 291: now walked through
        f.Server.Tick(.01f);
        Assert.Equal("{\"wall\":[3,2.5,0.1,1]}", Assert.Single(Spawns()).Extra);
    }

    /// <summary>677 C: whatever takes a wall away is told, with why.</summary>
    [Fact]
    public void AWallSaysHowItEnded()
    {
        var (w, area) = Make();
        var rule = w.System<ForkWall>();
        var seen = new List<(ForkWall.End, int)>();
        rule.Ended += (_, why, spell) => seen.Add((why, spell));
        Placeable Wall(float seconds)
        {
            var p = new Placeable();
            w.Register(p);
            w.AddToArea(p, area, new Vector3(20, 10, 0), 0);
            Assert.True(rule.Make(p, 6, 3, 0.05f, 30, seconds));
            return p;
        }
        var broken = Wall(0);
        Assert.True(rule.SetBreakers(broken, "41"));
        Assert.True(rule.BreakBy(broken, 41));
        w.Destroy(Wall(0));
        Wall(1);
        for (int i = 0; i < 10; i++) rule.Step(0.5f);
        Assert.Equal([(ForkWall.End.Broken, 41), (ForkWall.End.Destroyed, -1), (ForkWall.End.Expired, -1)], seen);
    }
}
