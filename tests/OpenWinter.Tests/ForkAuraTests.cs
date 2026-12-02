using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 156: auras kept by feat, the calmed condition, ranged true seeing, areas along a line (ForkAuras).</summary>
public class ForkAuraTests
{
    const int Alertness = 0, Dodge = 10;

    static (World W, OpenWinter.Game.Areas.Area Area, Creature C) Make(bool classic = false)
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var source = new MemorySource("aura");
        source.Set(ResKey.Of(ForkAuras.Table, ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n Feat Aoe Feet Enter Heartbeat Exit Pnp\n0 0 0 30 **** **** **** 0\n1 10 0 20 **** **** **** 1\n"));
        rm.AddFirst(source);
        var w = new World(rm);
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, BaseHitPoints = 30, Race = 6, Name = new LocString("Dragon") };
        for (int i = 0; i < 6; i++) c.Abilities[i] = 14;
        c.Classes.Add(new CreatureClass { Class = 4, Level = 3 });
        w.AddToArea(c, area, new(45, 15, 0), 0, exact: true, enterEvent: false);
        return (w, area, c);
    }

    [DataFact]
    public void AFeatKeepsAnAuraAtItsRadius()
    {
        var (w, _, c) = Make();
        ForkAuras.Poll(w);
        Assert.Null(ForkAuras.Aura(w, c, 0));                           // no feat yet

        c.Feats.Add(Alertness);
        ForkAuras.Poll(w);
        var aura = ForkAuras.Aura(w, c, 0);
        Assert.NotNull(aura);
        Assert.Equal(30 * CreatureRules.FeetToMeters, aura!.Radius, 3);
        Assert.Equal(30, ForkAuras.Feet(w, c, 0));
        ForkAuras.Poll(w);
        Assert.Same(aura, ForkAuras.Aura(w, c, 0));                    // kept, not laid again

        c.Locals.Ints[ForkAuras.FeetLocal + "0"] = 60;                  // the dragon widens its awe aura
        ForkAuras.Poll(w);
        var wide = ForkAuras.Aura(w, c, 0);
        Assert.NotNull(wide);
        Assert.NotSame(aura, wide);
        Assert.Equal(60 * CreatureRules.FeetToMeters, wide!.Radius, 3);
        Assert.Single(c.Effects, e => e.Tag.StartsWith(ForkAuras.TagPrefix + "0_", StringComparison.Ordinal));

        w.System<EffectSystem>().RemoveWhere(c, e => e.Tag.StartsWith(ForkAuras.TagPrefix, StringComparison.Ordinal)); // dispelled
        Assert.Null(ForkAuras.Aura(w, c, 0));
        ForkAuras.Poll(w);
        Assert.NotNull(ForkAuras.Aura(w, c, 0));                       // comes back

        c.Feats.Remove(Alertness);
        ForkAuras.Poll(w);
        Assert.Null(ForkAuras.Aura(w, c, 0));
        Assert.DoesNotContain(c.Effects, e => e.Tag.StartsWith(ForkAuras.TagPrefix, StringComparison.Ordinal));
    }

    [DataFact]
    public void APnpRowIsOffUnderTheClassicRules()
    {
        var (w, _, c) = Make(classic: true);
        c.Feats.Add(Alertness);
        c.Feats.Add(Dodge);
        ForkAuras.Poll(w);
        Assert.NotNull(ForkAuras.Aura(w, c, 0));
        Assert.Null(ForkAuras.Aura(w, c, 1));

        var (w2, _, c2) = Make();
        c2.Feats.Add(Dodge);
        ForkAuras.Poll(w2);
        Assert.Equal(20 * CreatureRules.FeetToMeters, ForkAuras.Aura(w2, c2, 1)!.Radius, 3);
    }

    static void Calm(World w, Creature c)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k["EFFECT_TYPE_VISUALEFFECT"], SubType = k.Magical, SpellId = -1 };
        w.System<EffectSystem>().Apply(ForkConditions.MarkEffect(e, ForkConditions.Calmed, 0, 0), k.Temporary, c, 60);
    }

    [DataFact]
    public void TheCalmedCantAttackUntilAttacked()
    {
        var (w, area, c) = Make(classic: true);
        var foe = new Creature { RulesInitialised = true, CurrentHitPoints = 20, MaxHitPoints = 20, Race = 6, Name = new LocString("Foe") };
        w.AddToArea(foe, area, new(47, 15, 0), 0, exact: true, enterEvent: false);
        Assert.True(CombatSystem.CanAttack(c));

        Calm(w, c);
        Assert.True(ForkConditions.Pacified(c));
        Assert.False(CombatSystem.CanAttack(c));
        Assert.True(CombatSystem.CanAttack(c, defending: true));       // still parries and deflects
        ForkConditions.Attacked(w, foe, c);
        Assert.False(ForkConditions.Pacified(c));
        Assert.True(CombatSystem.CanAttack(c));

        Calm(w, c);
        ForkConditions.TookDamage(w, c, foe);
        Assert.False(ForkConditions.Has(c, ForkConditions.Calmed));

        Calm(w, c);
        ForkConditions.SpellLanded(w, c, foe.Id, 107, harmful: false);
        Assert.True(ForkConditions.Pacified(c));
        ForkConditions.SpellLanded(w, c, foe.Id, 107, harmful: true);
        Assert.False(ForkConditions.Pacified(c));
    }

    [DataFact]
    public void ClearSightSeesTheInvisibleWithinItsRange()
    {
        var (w, area, c) = Make();
        var k = EffectConstants.Of(w);
        var sneak = new Creature { RulesInitialised = true, CurrentHitPoints = 20, MaxHitPoints = 20, Race = 6, Name = new LocString("Sneak") };
        w.AddToArea(sneak, area, new(45 + 6, 15, 0), 0, exact: true, enterEvent: false);   // 6 m ≈ 19.7 ft.
        w.System<EffectSystem>().Apply(new Effect { Type = CombatK.EffectInvisibility, SubType = k.Magical }, k.Permanent, sneak, 0);

        Assert.Equal(0, ForkAuras.TrueSightFeet(c));
        Assert.False(CombatVision.CanSee(w, c, sneak));
        Assert.False(ForkAuras.SeesTrueForm(c, sneak));

        c.Locals.Ints[ForkAuras.TrueSightName] = 10;                    // too short
        Assert.False(CombatVision.CanSee(w, c, sneak));
        Assert.False(ForkAuras.SeesTrueForm(c, sneak));
        c.Locals.Ints.Remove(ForkAuras.TrueSightName);

        var sight = new Effect { Type = k["EFFECT_TYPE_VISUALEFFECT"], SubType = k.Supernatural, Tag = ForkAuras.TrueSightName + "_30" };
        w.System<EffectSystem>().Apply(sight, k.Permanent, c, 0);
        Assert.Equal(30, ForkAuras.TrueSightFeet(c));
        Assert.True(CombatVision.CanSee(w, c, sneak));
        Assert.True(ForkAuras.SeesTrueForm(c, sneak));

        sneak.Position = new Vector3(45 + 12, 15, 0);                   // ≈ 39 ft.: out of reach
        Assert.False(CombatVision.CanSee(w, c, sneak));
        Assert.False(ForkAuras.SeesTrueForm(c, sneak));
    }

    [DataFact]
    public void TheWallsALineCrosses()
    {
        var (w, area, _) = Make();
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.AreaOfEffect, SubType = k.Magical };
        e.Ints[0] = 0;
        ForkAreaShapes.Shape(e, ForkAreaShapes.Rectangle, 1, 10, "");     // a wall 1 m thick across the x axis at x = 40
        w.System<EffectSystem>().ApplyAtLocation(e, k.Temporary, new Location(area.Id, new Vector3(40, 15, 0), 0), 60);
        var wall = area.Objects.OfType<AreaOfEffect>().Last();
        wall.Tag = "WALL_OF_FORCE";

        var hits = ForkAuras.Between(area, new Vector3(30, 15, 0), new Vector3(50, 15, 0));
        Assert.Contains(wall, hits);
        Assert.Contains(wall, ForkAuras.Between(area, new Vector3(30, 15, 0), new Vector3(50, 15, 0), "wall_of"));
        Assert.DoesNotContain(wall, ForkAuras.Between(area, new Vector3(30, 15, 0), new Vector3(50, 15, 0), "PRISMATIC"));
        Assert.DoesNotContain(wall, ForkAuras.Between(area, new Vector3(30, 15, 0), new Vector3(38, 15, 0)));   // stops short
        Assert.DoesNotContain(wall, ForkAuras.Between(area, new Vector3(30, 25, 0), new Vector3(50, 25, 0)));   // goes round
    }
}
