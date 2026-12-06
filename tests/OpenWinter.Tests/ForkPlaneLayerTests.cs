using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Society;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 330: the ethereal and shadow layers of an area (ForkPlaneLayer).</summary>
public class ForkPlaneLayerTests
{
    static (World W, OpenWinter.Game.Areas.Area Area) Make()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var w = new World(rm);
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        return (w, area);
    }

    static Creature Person(World w, OpenWinter.Game.Areas.Area area, string name, float x)
    {
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, BaseHitPoints = 30, Race = 6, Name = new LocString(name) };
        for (int i = 0; i < 6; i++) c.Abilities[i] = 14;
        w.AddToArea(c, area, new Vector3(x, 15, 0), 0, exact: true, enterEvent: false);
        return c;
    }

    [DataFact]
    public void LayersSeeAndTouchByTheDungeonMastersGuide()
    {
        var (w, area) = Make();
        var walker = Person(w, area, "Walker", 30);
        var ghost = Person(w, area, "Ghost", 31);
        var shade = Person(w, area, "Shade", 32);
        var seer = Person(w, area, "Seer", 33);
        seer.Locals.Ints[CreatureRules.SeeEtherealLocal] = 1;
        Assert.True(ForkPlaneLayer.Set(w, ghost, ForkPlaneLayer.Ethereal));
        Assert.True(ForkPlaneLayer.Set(w, shade, ForkPlaneLayer.Shadow));
        Assert.False(ForkPlaneLayer.Set(w, walker, 7));
        Assert.Equal(ForkPlaneLayer.Ethereal, ForkPlaneLayer.Of(w, ghost));
        Assert.Equal(ForkPlaneLayer.Material, ForkPlaneLayer.Of(w, walker));

        Assert.True(ForkPlaneLayer.Sees(w, ghost, walker));                     // the ethereal see the material
        Assert.True(ForkPlaneLayer.Sees(w, shade, walker));
        Assert.False(ForkPlaneLayer.Sees(w, walker, ghost));                    // not the other way round
        Assert.False(ForkPlaneLayer.Sees(w, walker, shade));
        Assert.True(ForkPlaneLayer.Sees(w, seer, ghost));                       // unless it sees the ethereal
        Assert.False(ForkPlaneLayer.Sees(w, seer, shade));
        Assert.False(ForkPlaneLayer.Sees(w, ghost, shade));
        Assert.False(ForkPlaneLayer.Touches(w, ghost, walker));
        Assert.True(ForkPlaneLayer.Touches(w, walker, seer));

        var perception = w.System<PerceptionSystem>();
        foreach (var c in new[] { walker, ghost, shade, seer }) perception.Update(c);
        Assert.DoesNotContain(ghost.Id, walker.Society.Seen);
        Assert.DoesNotContain(ghost.Id, walker.Society.Heard);
        Assert.Contains(walker.Id, ghost.Society.Seen);
        Assert.Contains(ghost.Id, seer.Society.Seen);
        Assert.False(CombatVision.CanSee(w, walker, ghost));

        // Classic rules: one layer for all, whatever was set.
        w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(ForkPlaneLayer.Material, ForkPlaneLayer.Of(w, ghost));
        Assert.True(ForkPlaneLayer.Touches(w, ghost, walker));
        Assert.True(ForkPlaneLayer.Sees(w, walker, shade));
        w.Module.Locals.Ints.Remove(OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable);
        Assert.True(ForkPlaneLayer.Set(w, ghost, ForkPlaneLayer.Material));
        Assert.False(ghost.Locals.Ints.ContainsKey(ForkPlaneLayer.Local));
    }

    [DataFact]
    public void NoBlowOrPickUpCrossesTheLayers()
    {
        var (w, area) = Make();
        var walker = Person(w, area, "Walker", 30);
        var ghost = Person(w, area, "Ghost", 30.8f);
        ForkPlaneLayer.Set(w, ghost, ForkPlaneLayer.Ethereal);
        var item = new Item { UseableOnGround = true };
        w.AddToArea(item, area, new Vector3(30.5f, 15, 0), 0, exact: true, enterEvent: false);
        var pick = new OpenWinter.Game.Inventory.PickUpItemAction { ItemId = item.Id };
        Assert.Equal(ActionStatus.Failed, pick.Step(w, ghost, 0.1f));
        Assert.Equal(GameObject.InvalidId, item.Possessor);
    }

    [DataFact]
    public void TheEtherealPassWallsAndFarSightEndsAtSixtyFeet()
    {
        var (w, area) = Make();
        var ghost = Person(w, area, "Ghost", 30);
        ForkPlaneLayer.Set(w, ghost, ForkPlaneLayer.Ethereal);
        var land = area.Walkmesh;
        var ground = ForkPlaneLayer.EtherealGround(w, area);
        Assert.Same(ground, OpenWinter.Game.Rules.CreatureRules.GroundFor(w, ghost));
        // Somewhere a wall stands between two spots one can stand on: the walker stops, the ethereal goes on.
        (Vector3 From, Vector3 To)? wall = null;
        for (float x = 1; x < area.Width * 10 - 4 && wall == null; x += 1)
            for (float y = 1; y < area.Height * 10 && wall == null; y += 1)
            {
                if (land.GroundHeight(x, y, 0, 2f) is not { } z0 || land.GroundHeight(x + 3, y, z0, 0.9f) is not { } z1) continue;
                var a = new Vector3(x, y, z0);
                var b = new Vector3(x + 3, y, z1);
                if (land.Trace(a, b, 0.9f) < 0.999f) wall = (a, b);
            }
        Assert.NotNull(wall);
        Assert.True(ground.Trace(wall!.Value.From, wall.Value.To, OpenWinter.Game.Rules.CreatureRules.FlyStep) >= 0.999f);

        var near = Person(w, area, "Near", 40);                                   // 10 m: within 60 feet
        var far = Person(w, area, "Far", 30);
        far.Position = new Vector3(52, 15, 0);                                    // 22 m: beyond
        Assert.True(ForkPlaneLayer.Sees(w, ghost, near));
        Assert.False(ForkPlaneLayer.Sees(w, ghost, far));
        Assert.True(ForkPlaneLayer.Sees(w, near, near));
    }

    [DataFact]
    public void ForceIsOnEveryLayerAndForceSpellsReachTheEthereal()
    {
        var (w, area) = Make();
        var walker = Person(w, area, "Walker", 30);
        var ghost = Person(w, area, "Ghost", 31);
        ForkPlaneLayer.Set(w, ghost, ForkPlaneLayer.Ethereal);
        Assert.False(ForkPlaneLayer.Set(w, ghost, ForkPlaneLayer.Force));          // creatures aren't force
        var wall = new Placeable();
        w.AddToArea(wall, area, new Vector3(32, 15, 0), 0, exact: true, enterEvent: false);
        Assert.True(ForkPlaneLayer.Set(w, wall, ForkPlaneLayer.Force));
        Assert.True(ForkPlaneLayer.Touches(w, ghost, wall));
        Assert.True(ForkPlaneLayer.Touches(w, walker, wall));
        Assert.True(ForkPlaneLayer.Sees(w, ghost, wall));
        ForkPlaneLayer.EtherealGround(w, area);
        Assert.True(area.Walkmesh.SolidToEthereal!((int)wall.Id));
        Assert.False(area.Walkmesh.SolidToEthereal!((int)walker.Id));

        const int fire = 1;                                                       // no force descriptor here
        Assert.False(ForkPlaneLayer.SpellReaches(w, walker, ghost, fire));
        walker.Locals.Ints["PRC_Descriptor"] = 0x800;                             // a force effect, as PRC marks it
        Assert.True(ForkPlaneLayer.SpellReaches(w, walker, ghost, fire));
        Assert.False(ForkPlaneLayer.SpellReaches(w, ghost, walker, fire));        // not out of the Ethereal Plane
    }
}
