using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;
using Scene = OpenWinter.Tests.ForkManeuversTests.Scene;

namespace OpenWinter.Tests;

/// <summary>Request 165: dancing weapons (DMG p.225) and incorporeal creatures passing through walls (MM p.310).</summary>
public class ForkDancingIncorporealTests
{
    const int Longsword = 1;

    [DataFact]
    public void ADancingWeaponFightsByItselfForItsRoundsAndComesBack()
    {
        using var s = new Scene();
        var foe = s.Foe(3f, 0);
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        Assert.Equal(CombatSystem.DanceNotDancing, s.Combat.DanceStart(s.Pc, sword));       // no OW_DANCING
        sword.Locals.Ints[CombatSystem.DancingLocal] = 2;
        s.Fight(s.Pc, foe);
        Assert.Equal(CombatSystem.DanceStarted, s.Combat.DanceStart(s.Pc, sword));
        Assert.NotEqual(sword, s.Pc.Equipment.GetValueOrDefault(EquipSlot.RightHand));      // the hand is free
        Assert.True(CombatSystem.IsDancing(sword));
        Assert.Equal(CombatSystem.DanceAlready, s.Combat.DanceStart(s.Pc, sword));

        int hp = foe.CurrentHitPoints;
        s.Roll(20, 20, 20);
        var o = s.Combat.DanceRound(sword);
        Assert.NotNull(o);
        Assert.True(o!.Hit);
        Assert.True(foe.CurrentHitPoints < hp);                                             // it struck on its own
        Assert.True(CombatSystem.IsDancing(sword));                                         // one round left
        s.Roll(20, 20, 20);
        s.Combat.DanceRound(sword);
        Assert.False(CombatSystem.IsDancing(sword));
        // Back with the wielder: in the hand when it may wield it (this test fighter has no proficiency), else the pack.
        Assert.True(s.Pc.Equipment.GetValueOrDefault(EquipSlot.RightHand) == sword || s.Pc.Inventory.Contains(sword));
        Assert.Equal(s.Pc.Id, sword.Possessor);
        Assert.Null(s.Combat.DanceRound(sword));                                            // over
    }

    [DataFact]
    public void ADancingWeaponStopsWhenItsWielderDiesAndIsPnpOnly()
    {
        using var s = new Scene();
        var foe = s.Foe(3f, 0);
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        sword.Locals.Ints[CombatSystem.DancingLocal] = 4;
        s.Fight(s.Pc, foe);
        Assert.Equal(CombatSystem.DanceStarted, s.Combat.DanceStart(s.Pc, sword));
        s.Pc.IsDead = true;                                                                 // the wielder dies
        Assert.Null(s.Combat.DanceRound(sword));
        Assert.False(CombatSystem.IsDancing(sword));                                        // it stops where it lies
        Assert.NotNull(sword.Area);

        using var c = new Scene();
        c.Classic();
        var blade = c.Give(c.Pc, EquipSlot.RightHand, c.Make(Longsword));
        blade.Locals.Ints[CombatSystem.DancingLocal] = 4;
        Assert.Equal(CombatSystem.DanceOldRules, c.Combat.DanceStart(c.Pc, blade));
    }

    static (World W, OpenWinter.Game.Areas.Area Area) Make()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var w = new World(rm);
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        return (w, area);
    }

    [DataFact]
    public void AnIncorporealCreatureCrossesWallsButMayNotStopInOne()
    {
        var (w, area) = Make();
        var ghost = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, BaseHitPoints = 30, Race = 6, Name = new LocString("Ghost") };
        for (int i = 0; i < 6; i++) ghost.Abilities[i] = 14;
        w.AddToArea(ghost, area, new Vector3(30, 15, 0), 0, exact: true, enterEvent: false);
        Assert.NotSame(ForkPlaneLayer.EtherealGround(w, area), CreatureRules.GroundFor(w, ghost));
        ghost.Locals.Ints[ForkIncorporeal.Local] = 1;
        Assert.True(ForkPlaneLayer.CrossesWalls(w, ghost));
        Assert.Same(ForkPlaneLayer.EtherealGround(w, area), CreatureRules.GroundFor(w, ghost));

        // A wall between two open spots: the walker stops, the incorporeal goes on.
        var land = area.Walkmesh;
        var ground = ForkPlaneLayer.EtherealGround(w, area);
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
        Assert.True(ground.Trace(wall!.Value.From, wall.Value.To, CreatureRules.FlyStep) >= 0.999f);

        // Stopped inside a wall it is put on open ground.
        Vector3? inside = null;
        for (float x = 1; x < area.Width * 10 - 1 && inside == null; x += 0.5f)
            for (float y = 1; y < area.Height * 10 - 1 && inside == null; y += 0.5f)
                if (ForkIncorporeal.InWall(w, area, new Vector3(x, y, wall.Value.From.Z))) inside = new Vector3(x, y, wall.Value.From.Z);
        Assert.NotNull(inside);
        ghost.Position = wall.Value.From;
        Assert.False(ForkIncorporeal.Settle(w, ghost));                                    // open ground: stays, and is remembered
        ghost.Position = inside!.Value;
        Assert.True(ForkIncorporeal.Settle(w, ghost));
        Assert.False(ForkIncorporeal.InWall(w, area, ghost.Position));

        // A force object still stops it.
        var force = new Placeable();
        w.AddToArea(force, area, wall.Value.From, 0, exact: true, enterEvent: false);
        ForkPlaneLayer.Set(w, force, ForkPlaneLayer.Force);
        Assert.True(area.Walkmesh.SolidToEthereal!((int)force.Id));

        // Never-incorporeal and classic rules are as ever.
        ghost.Locals.Ints[ForkIncorporeal.Local] = -1;
        Assert.False(ForkPlaneLayer.CrossesWalls(w, ghost));
        ghost.Locals.Ints[ForkIncorporeal.Local] = 1;
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.False(ForkPlaneLayer.CrossesWalls(w, ghost));
        Assert.False(ForkIncorporeal.Settle(w, ghost));
    }
}
