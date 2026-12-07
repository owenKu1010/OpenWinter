using System.Numerics;
using OpenWinter.Game.Combat;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 766: a wind wall that stops gaseous creatures.</summary>
public class ForkWindWall766RaceTests
{
    [DataFact]
    public void AGaseousCreatureDoesNotCrossABlockingWindWall()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Mist").Item1.Creature!;
        var wall = f.Join("Wall").Item1.Creature!;
        var area = pc.Area!;
        wall.Position = pc.Position + new Vector3(1, 0, 0);
        wall.Locals.Floats[ForkRangedWind.ZoneLengthLocal] = 6;
        wall.Facing = MathF.PI / 2;
        var beyond = pc.Position + new Vector3(2, 0, 0);
        Assert.Null(ForkRangedWind.WallBetween(area, pc.Position, beyond));   // not a blocking wall
        wall.Locals.Ints[ForkRangedWind.ZoneBlocksLocal] = 1;
        Assert.Equal(wall, ForkRangedWind.WallBetween(area, pc.Position, beyond));
        Assert.Null(ForkRangedWind.BarsMove(pc, beyond));                      // a walker passes
        pc.Locals.Ints["OW_WIND_BLOWN"] = 1;
        Assert.Equal(wall, ForkRangedWind.BarsMove(pc, beyond));
    }
}
