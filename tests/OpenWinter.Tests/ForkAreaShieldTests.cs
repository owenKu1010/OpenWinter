using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 153: an area of effect with one shared pool against damage from outside (ForkAreaShields).</summary>
public class ForkAreaShieldTests
{
    const int Fire = 256;

    [DataFact]
    public void ItSoaksUpDamageFromOutsideOutOfOneSharedPool()
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        Creature Make(float x, int faction) =>
            new Creature { RulesInitialised = true, CurrentHitPoints = 40, MaxHitPoints = 40, Race = 6, Faction = faction, Name = new LocString("C") };
        var guardian = Make(0, 1);
        var friend = Make(0, 1);
        var foe = Make(0, 2);
        w.AddToArea(guardian, area, new(30, 15, 0), 0, exact: true, enterEvent: false);
        w.AddToArea(friend, area, new(31, 15, 0), 0, exact: true, enterEvent: false);
        w.AddToArea(foe, area, new(50, 15, 0), 0, exact: true, enterEvent: false);

        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.AreaOfEffect, SubType = k.Magical, Creator = guardian.Id };
        e.Ints[0] = 0;   // AOE_PER_FOGACID
        Assert.Null(ForkAreaShields.Shield(e, 0));
        Assert.NotNull(ForkAreaShields.Shield(e, 20));
        Assert.NotNull(ForkAreaShapes.Shape(e, ForkAreaShapes.Circle, 9.144f, 0, ""));   // 30 ft
        w.System<EffectSystem>().Apply(e, k.Temporary, guardian, 600);
        var shield = area.Objects.OfType<AreaOfEffect>().Last();
        Assert.Equal(20, shield.AbsorbLeft);

        Assert.Equal(0, HitPoints.Damage(w, guardian, foe.Id, 12, Fire));      // from outside: soaked up
        Assert.Equal(40, guardian.CurrentHitPoints);
        Assert.Equal(8, shield.AbsorbLeft);
        Assert.Equal(5, HitPoints.Damage(w, friend, guardian.Id, 5, Fire));    // from inside: passes
        Assert.Equal(8, shield.AbsorbLeft);
        Assert.Equal(5, HitPoints.Damage(w, foe, guardian.Id, 5, Fire));       // striking out: unchanged
        Assert.True(guardian.Effects.Any(x => x.Type == k.AreaOfEffect && x.Strings[3].Contains(ForkAreaShields.Mark + "8")));

        Assert.Equal(4, HitPoints.Damage(w, friend, foe.Id, 12, Fire));        // the last 8 shared, 4 through
        Assert.Equal(0, shield.AbsorbLeft);
        Assert.True(shield.IsDestroyed);
        Assert.DoesNotContain(guardian.Effects, x => x.Type == k.AreaOfEffect);
        Assert.Equal(12, HitPoints.Damage(w, guardian, foe.Id, 12, Fire));     // gone
    }

    /// <summary>A shield placed at a location saves with its area and comes back with what it still soaks up.</summary>
    [DataFact]
    public void AShieldAtALocationSavesWithItsArea()
    {
        World Fresh() => new(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        var w = Fresh();
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.AreaOfEffect, SubType = k.Magical, Creator = w.Module.Id };
        e.Ints[0] = 0;   // AOE_PER_FOGACID
        ForkAreaShields.Shield(e, 20);
        ForkAreaShapes.Shape(e, ForkAreaShapes.Circle, 9.144f, 0, "");
        w.System<EffectSystem>().ApplyAtLocation(e, k.Temporary, new Location(area.Id, new Vector3(30, 15, 0), 90), 600);
        var shield = area.Objects.OfType<AreaOfEffect>().Last();
        ForkAreaShields.Spend(w, shield, 5);
        Assert.Equal(15, shield.AbsorbLeft);

        var caf = OpenWinter.Game.Persistence.ObjectSerializer.AreaCaf(w, area);
        var w2 = Fresh();
        w2.Register(w2.Module);
        var area2 = new OpenWinter.Game.Areas.AreaLoader(w2).Load("m0q1b", caf.GetStruct("ARE")!, caf.GetStruct("GIT")!);
        var back = Assert.Single(area2.Objects.OfType<AreaOfEffect>());
        Assert.Equal(15, back.AbsorbLeft);
        Assert.Equal(9.144f, back.Radius, 3);
        Assert.Equal(30, back.Position.X, 2);
        Assert.InRange(back.ExpiresAt - w2.RuleTime, 590, 600);
        Assert.NotNull(back.PlacedBy);
    }

    /// <summary>Request 715: a shield put on an unattended object goes where the object goes (Draconomicon: a willing creature or an object).</summary>
    [DataFact]
    public void AShieldOnAnObjectFollowsIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Keeper").Item1.Creature!;
        var area = pc.Area!;
        var k = EffectConstants.Of(w);
        var chest = new OpenWinter.Game.Areas.AreaLoader(w).CreatePlaceable(area, w.Resources.ReadGff("plc_chest1", ResType.Utp)!, pc.Position, 0);
        var sword = w.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        Assert.True(w.Inventory.Drop(sword, new Location(area.Id, pc.Position, 0)));
        foreach (GameObject host in new GameObject[] { chest, sword })
        {
            var e = new Effect { Type = k.AreaOfEffect, SubType = k.Magical, Creator = pc.Id };
            e.Ints[0] = 0;
            ForkAreaShields.Shield(e, 20);
            w.System<EffectSystem>().Apply(e, k.Temporary, host, 600);
            var shield = area.Objects.OfType<AreaOfEffect>().Single(a => a.AttachedTo == host.Id);
            host.Position += new Vector3(2, 0, 0);
            for (int i = 0; i < GameServer.TickRate; i++) f.Server.Tick(1f / GameServer.TickRate);
            Assert.False(shield.IsDestroyed);
            Assert.Equal(host.Position, shield.Position);
        }
        // somebody takes the object along into a pack: there is nothing in the area to be centred on any more
        var onSword = area.Objects.OfType<AreaOfEffect>().Single(a => a.AttachedTo == sword.Id);
        Assert.NotNull(w.Inventory.MoveTo(sword, pc));
        for (int i = 0; i < GameServer.TickRate; i++) f.Server.Tick(1f / GameServer.TickRate);
        Assert.True(onSword.IsDestroyed);
    }
}
