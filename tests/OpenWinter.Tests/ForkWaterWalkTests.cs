using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 302: walking on water (XPH body equilibrium).</summary>
public class ForkWaterWalkTests
{
    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheMarkedCreatureWalksOverDeepWaterAndNeverSwims(bool classic)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        w.Register(w.Module);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var area = new Area { ResRef = "pond", Width = 4, Height = 4 };
        w.Register(area); w.Areas.Add(area);
        // Ground to the west of x = 20, water too deep to walk in to the east of it (its bed 2 m down).
        area.Walkmesh.Add(new(0, 0, 0), new(20, 0, 0), new(20, 40, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(20, 40, 0), new(0, 40, 0), 4, true);
        area.Walkmesh.Add(new(20, 0, 0), new(40, 0, -2), new(40, 40, -2), 11, false, swimmable: true);
        area.Walkmesh.Add(new(20, 0, 0), new(40, 40, -2), new(20, 40, 0), 11, false, swimmable: true);
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 50, MaxHitPoints = 50, Race = 6 };
        Array.Fill(c.Abilities, 10);
        w.AddToArea(c, area, new Vector3(10, 20, 0), 0, exact: true, enterEvent: false);

        Assert.False(ForkWaterWalk.Crosses(w, c));
        Assert.Same(area.Walkmesh, CreatureRules.GroundFor(w, c));

        var k = EffectConstants.Of(w);
        var plain = new Effect { Type = k.VisualEffect, SubType = k.Magical };
        var walk = ForkWaterWalk.Mark(plain, true);
        Assert.False(plain.WaterWalk);                                         // a copy
        w.System<EffectSystem>().Apply(walk, k.Permanent, c, 0);
        Assert.True(ForkWaterWalk.Crosses(w, c));
        Assert.Same(area.Walkmesh.Swimming, CreatureRules.GroundFor(w, c));
        Assert.False(ForkWaterWalk.OnWater(w, c));                             // still ashore

        c.Position = new Vector3(30, 20, -1);
        Assert.True(ForkWaterWalk.OnWater(w, c));
        Assert.False(CreatureRules.IsSwimming(w, c));
        Assert.Equal(1f, CreatureRules.SwimSpeedFactor(w, c));
        Assert.Equal(OpenWinter.Net.Appearance.MotionNone, CreatureRules.Motion(w, c));

        c.Locals.Ints["OW_SWIM"] = 30;                                         // a swimmer walks on it too
        Assert.False(CreatureRules.IsSwimming(w, c));
        c.Locals.Ints.Remove("OW_SWIM");

        var back = NativeEffects.Read(w, NativeEffects.Write(w, walk), out _);  // kept in a save
        Assert.True(back!.WaterWalk);

        foreach (var e in c.Effects.Where(e => e.WaterWalk).ToList()) w.System<EffectSystem>().RemoveOnly(c, e);
        Assert.False(ForkWaterWalk.Of(c));
        Assert.NotNull(area.Walkmesh.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z));   // put ashore

        c.Locals.Ints[ForkWaterWalk.Local] = 1;
        Assert.True(ForkWaterWalk.Of(c));
    }
}
