using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Society;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>What stops a detection spell (ForkDetection; PHB 3.5: a foot of stone, not a thin wall or a door).</summary>
public class ForkDetectionTests
{
    const int Stone = 4, Wall = 2;

    /// <summary>A strip of floor along x from 0 to 20 (y 0 to 4), cut by a wall from x = 10 to 10 + thickness.</summary>
    static (World, Area) Make(float thickness)
    {
        var w = new World(new ResMan(new GamePaths("", "")));
        var area = new Area { ResRef = "detect", Tag = "detect", Width = 2, Height = 1 };
        var wm = area.Walkmesh;
        void Floor(float x0, float x1)
        {
            wm.Add(new(x0, 0, 0), new(x1, 0, 0), new(x1, 4, 0), Stone, true);
            wm.Add(new(x0, 0, 0), new(x1, 4, 0), new(x0, 4, 0), Stone, true);
        }
        void Face(float x)
        {
            wm.Add(new(x, 0, 0), new(x, 4, 0), new(x, 4, 5), Wall, false);
            wm.Add(new(x, 0, 0), new(x, 4, 5), new(x, 0, 5), Wall, false);
        }
        Floor(0, 10);
        Floor(10 + thickness, 20);
        Face(10);
        Face(10 + thickness);
        w.Areas.Add(area);
        return (w, area);
    }

    static readonly Vector3 Near = new(5, 2, 0), Far = new(15, 2, 0);

    [Fact]
    public void AThinWallLetsItThroughAndAFootOfStoneStopsIt()
    {
        var (w, thin) = Make(0.15f);
        Assert.False(LineOfSight.Clear(w, thin, Near, Far));
        Assert.Equal(2, LineOfSight.Barriers(w, thin, Near, Far).Count);
        Assert.False(ForkDetection.Blocked(w, thin, Near, Far));

        var (w2, thick) = Make(1f);
        Assert.True(ForkDetection.Blocked(w2, thick, Near, Far));
        // Nothing in the way on the same side.
        Assert.False(ForkDetection.Blocked(w2, thick, Near, new(8, 3, 0)));
    }

    [Fact]
    public void TheAreaSaysHowMuchWallStopsIt()
    {
        var (w, thin) = Make(0.15f);
        thin.Locals.Floats[ForkDetection.LocalThickness] = 0f;      // lead-lined
        Assert.True(ForkDetection.Blocked(w, thin, Near, Far));
        var (w2, thick) = Make(1f);
        thick.Locals.Floats[ForkDetection.LocalThickness] = 3f;
        Assert.False(ForkDetection.Blocked(w2, thick, Near, Far));
        thick.Locals.Floats.Remove(ForkDetection.LocalThickness);
        w2.Module.Locals.Floats[ForkDetection.LocalThickness] = 3f;
        Assert.False(ForkDetection.Blocked(w2, thick, Near, Far));
    }

    [Fact]
    public void TheClassicRulesKeepLineOfSight()
    {
        var (w, thin) = Make(0.15f);
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.True(ForkDetection.Blocked(w, thin, Near, Far));
    }

    [Fact]
    public void AMarkedPlaceableStopsIt()
    {
        var (w, area) = Make(0.15f);
        var sheet = new Placeable { ResRef = "lead", Tag = "lead" };
        w.Register(sheet);
        area.Walkmesh.Add(new(7, 0, 0), new(7, 4, 0), new(7, 4, 5), Stone, false, (int)sheet.Id);
        area.Walkmesh.Add(new(7, 0, 0), new(7, 4, 5), new(7, 0, 5), Stone, false, (int)sheet.Id);
        Assert.False(ForkDetection.Blocked(w, area, Near, Far));
        sheet.Locals.Ints[ForkDetection.LocalBlock] = 1;
        Assert.True(ForkDetection.Blocked(w, area, Near, Far));
        Assert.False(ForkDetection.Blocked(w, area, new(8, 2, 0), new(9, 2, 0)));
    }
}
