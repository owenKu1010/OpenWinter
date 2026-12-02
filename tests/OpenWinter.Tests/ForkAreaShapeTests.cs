using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 140: areas of effect sized by the script (ForkAreaShapes).</summary>
public class ForkAreaShapeTests
{
    const float Feet = .3048f;

    static (World W, OpenWinter.Game.Areas.Area A) Make(bool classic = false)
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        return (w, area);
    }

    /// <summary>An acid fog (a 5 m circle in the table) given the size, laid at (40, 15) facing east.</summary>
    static AreaOfEffect Lay(World w, OpenWinter.Game.Areas.Area area, int shape, float a, float b = 0, string cells = "")
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.AreaOfEffect, SubType = k.Magical };
        e.Ints[0] = 0;   // AOE_PER_FOGACID
        Assert.NotNull(ForkAreaShapes.Shape(e, shape, a, b, cells));
        w.System<EffectSystem>().ApplyAtLocation(e, k.Temporary, new Location(area.Id, new Vector3(40, 15, 0), 0), 60);
        return area.Objects.OfType<AreaOfEffect>().Last();
    }

    [DataFact]
    public void TheScriptGivesTheSize()
    {
        var (w, area) = Make();
        var mass = Lay(w, area, ForkAreaShapes.Circle, 180 * Feet);           // mass invisibility: 180-ft. spread
        Assert.Equal('C', mass.Shape);
        Assert.True(mass.Contains(new Vector3(40 + 50, 15, 0)));
        Assert.False(mass.Contains(new Vector3(40 + 56, 15, 0)));

        var wall = Lay(w, area, ForkAreaShapes.Rectangle, 10, 2);
        Assert.True(wall.Contains(new Vector3(44.9f, 15.9f, 0)));
        Assert.False(wall.Contains(new Vector3(44.9f, 16.1f, 0)));

        // Spike stones at 3rd level: three 20-ft. squares, an L.
        float side = 20 * Feet;
        var stones = Lay(w, area, ForkAreaShapes.Cells, side, 0, "0,0; 1,0; 1,1");
        Assert.Equal('G', stones.Shape);
        Assert.True(stones.Contains(new Vector3(40 + side, 15 + side, 0)));      // the third square
        Assert.True(stones.Contains(new Vector3(40 - side * .49f, 15, 0)));
        Assert.False(stones.Contains(new Vector3(40, 15 + side, 0)));            // the corner the L leaves out
        Assert.False(stones.Contains(new Vector3(40 + side * 2, 15, 0)));

        // No size, no cell: nothing marked.
        var k = EffectConstants.Of(w);
        Assert.Null(ForkAreaShapes.Shape(new Effect { Type = k.AreaOfEffect }, ForkAreaShapes.Cells, side, 0, "x"));
        Assert.Null(ForkAreaShapes.Shape(new Effect { Type = k.AreaOfEffect }, ForkAreaShapes.Rectangle, 3, 0, ""));
    }

    [DataFact]
    public void TheClassicRulesKeepTheTableSize()
    {
        var (w, area) = Make(classic: true);
        var fog = Lay(w, area, ForkAreaShapes.Circle, 30);
        Assert.Equal(5f, fog.Radius);
    }
}
