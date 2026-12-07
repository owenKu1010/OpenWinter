using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Sculpt Spell on a spell that leaves an area behind: the cloud takes the chosen shape.</summary>
public class SculptedAreaTests
{
    const float Feet = .3048f;
    static readonly Vector3 Caster = new(30, 15, 0), Aim = new(40, 15, 0);

    static World _world = null!;

    static AreaOfEffect Cast(int meta)
    {
        var w = _world = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var caster = new Creature();
        w.Register(caster);
        w.AddToArea(caster, area, Caster, 0);
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.AreaOfEffect, SubType = k.Magical, Creator = caster.Id };
        e.Ints[0] = 0;   // AOE_PER_FOGACID, a 5 m circle in the table
        var spells = w.System<SpellSystem>();
        spells.ImpactMeta = meta;
        w.System<EffectSystem>().ApplyAtLocation(e, k.Temporary, new Location(area.Id, Aim, 0), 60);
        spells.ImpactMeta = 0;
        return area.Objects.OfType<AreaOfEffect>().Last();
    }

    /// <summary>What the area's own script finds when it looks 5 m round itself, with a creature standing at each spot.</summary>
    static bool[] Search(AreaOfEffect a, params Vector3[] spots)
    {
        var w = _world;
        var there = spots.Select(p => { var c = new Creature(); w.Register(c); w.AddToArea(c, a.Area!, p, 0, exact: true); return c.Id; }).ToArray();
        var list = typeof(World).Assembly.GetType("OpenWinter.Game.Scripting.Functions.ObjectFunctions")!
            .GetMethod("ShapeList", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        var found = (List<uint>)list.Invoke(null, [w, a, 4, 5f, new Location(a.Area!.Id, a.Position, 0), 1, Vector3.Zero])!;
        return there.Select(found.Contains).ToArray();
    }

    [DataFact]
    public void TheAreasOwnSearchFollowsTheSculptedShape() =>
        Assert.Equal(new[] { true, false }, Search(Cast(ForkMetaMagic.SculptMeta(5)), new Vector3(64, 15, 0), new Vector3(52, 18, 0)));

    [DataFact]
    public void TheAreasOwnSearchIsWidened()
    {
        var a = Cast(0);
        ForkMetaMagic.WidenArea(a);
        Assert.Equal(10f, a.Radius);
        Assert.Equal(new[] { true, false }, Search(a, new Vector3(48, 15, 0), new Vector3(51, 15, 0)));
    }

    static bool In(AreaOfEffect a, float x, float y) => a.Contains(new Vector3(x, y, 0));

    [DataFact]
    public void WithoutSculptTheTableSizeStays() => Assert.Equal(5f, Cast(0).Radius);

    [DataFact]
    public void CylinderAndBallChangeTheRadius()
    {
        Assert.Equal(10 * Feet, Cast(ForkMetaMagic.SculptMeta(1)).Radius, 2);
        Assert.Equal(20 * Feet, Cast(ForkMetaMagic.SculptMeta(4)).Radius, 2);
    }

    [DataFact]
    public void FourCubesAreASquare()
    {
        var a = Cast(ForkMetaMagic.SculptMeta(3));
        Assert.True(In(a, 40 + 3, 15 + 3));
        Assert.False(In(a, 40 + 3.2f, 15));
    }

    [DataFact]
    public void TheLineRunsFromTheCaster()
    {
        var a = Cast(ForkMetaMagic.SculptMeta(5));
        Assert.True(In(a, 30.5f, 15));
        Assert.True(In(a, 30 + 36, 15));
        Assert.False(In(a, 29, 15));
        Assert.False(In(a, 40, 17));
    }

    [DataFact]
    public void TheConeOpensFromTheCaster()
    {
        var a = Cast(ForkMetaMagic.SculptMeta(2));
        Assert.True(In(a, 31, 15));
        Assert.True(In(a, 41, 15));
        Assert.True(In(a, 40, 19));        // 10 m out, 4 m aside: inside the 30 degrees
        Assert.False(In(a, 33, 19));       // beside the caster
        Assert.False(In(a, 29, 15));       // behind
        Assert.False(In(a, 44, 15));       // past 40 ft
    }
}
