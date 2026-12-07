using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.WorldObjects;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 415 item 6: Command Plants' second use (ForkPlantsSystem): plants act as commanded creatures for a while.</summary>
public class Request415PlantsTests
{
    const string Blueprint = "nw_goblina";

    static (World W, Area Area, ForkPlantsSystem Rule, Creature Master) Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        var area = new Area { ResRef = "r415p", Tag = "r415p", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        float s = 4 * Area.TileSize;
        area.Walkmesh.Add(new(0, 0, 0), new(s, 0, 0), new(s, s, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(s, s, 0), new(0, s, 0), 4, true);
        typeof(World).GetProperty("Loader")!.SetValue(w, new AreaLoader(w));
        var master = w.Creatures.FromTemplate(new GffStruct());
        master.MaxHitPoints = master.CurrentHitPoints = 50;
        w.Register(master);
        w.AddToArea(master, area, new Vector3(10, 10, 0), 0);
        return (w, area, w.System<ForkPlantsSystem>(), master);
    }

    static Placeable Tree(World w, Area area, Vector3 at)
    {
        var p = new AreaLoader(w).CreatePlaceable(area, w.Resources.ReadGff("plc_chest1", ResType.Utp)!, at, 0);
        w.AddToArea(p, area, at, 0);
        w.SetTag(p, "OAK");
        p.Locals.Ints["OW_PLANT"] = 1;
        return p;
    }

    static void Run(ForkPlantsSystem rule, float seconds)
    {
        for (float t = 0; t < seconds; t += 0.5f) rule.Step(0.5f);
    }

    [DataFact]
    public void ATreeBecomesACommandedCreatureThenStandsAgainWhereItWalkedTo()
    {
        var (w, area, rule, master) = Make();
        var tree = Tree(w, area, new Vector3(20, 20, 0));
        Assert.Equal((ForkPlantsSystem.NoBlueprint, null), rule.Animate(tree, 10, master, "", 0, 0));
        Assert.False(tree.IsDestroyed);

        var (status, plant) = rule.Animate(tree, 6, master, Blueprint, 0, 0);
        Assert.Equal(ForkPlantsSystem.Done, status);
        Assert.NotNull(plant);
        Assert.True(tree.IsDestroyed);
        Assert.Equal(master.Id, plant!.Master);
        Assert.Equal(6f, ForkPlantsSystem.Left(plant));
        Assert.Empty(w.ByTag("OAK").OfType<Placeable>());

        plant.Position = new Vector3(24, 20, 0);                    // it walked
        Run(rule, 3);
        Assert.InRange(ForkPlantsSystem.Left(plant), 2f, 3.5f);
        Assert.False(plant.IsDestroyed);

        Run(rule, 4);
        Assert.True(plant.IsDestroyed);
        var back = Assert.Single(w.ByTag("OAK").OfType<Placeable>());
        Assert.Equal(24f, back.Position.X, 1);                      // planted again where it stood
        Assert.Equal(GameObject.InvalidId, plant.Master);
    }

    [DataFact]
    public void ARestEndsItEarlyAndADeadPlantIsNotRestored()
    {
        var (w, area, rule, master) = Make();
        var (_, a) = rule.Animate(Tree(w, area, new Vector3(20, 20, 0)), 60, master, Blueprint, 0, 0);
        Assert.True(rule.End(a));
        Assert.False(rule.End(a));                                  // no longer animated
        Assert.Single(w.ByTag("OAK").OfType<Placeable>());

        var (_, b) = rule.Animate(w.ByTag("OAK").OfType<Placeable>().First(), 60, master, Blueprint, 0, 0);
        b!.CurrentHitPoints = -5;
        b.IsDead = true;
        Run(rule, 1);
        Assert.Empty(w.ByTag("OAK").OfType<Placeable>());
    }

    [DataFact]
    public void ARootedPlantIsHeldByItsLeashAndTheHitDiceLimitIsKept()
    {
        var (w, area, rule, master) = Make();
        var (status, plant) = rule.Animate(Tree(w, area, new Vector3(20, 20, 0)), 30, master, Blueprint, 2f, 0);
        Assert.Equal(ForkPlantsSystem.Done, status);
        plant!.Position = new Vector3(30, 20, 0);
        Run(rule, 1);
        Assert.InRange(plant.Position.X, 21.9f, 22.1f);             // pulled back to the leash

        var big = Tree(w, area, new Vector3(5, 5, 0));
        var elder = w.Creatures.FromBlueprint(Blueprint)!;
        elder.Classes.Clear();
        elder.Classes.Add(new CreatureClass { Class = 4, Level = 8 });
        elder.Locals.Ints["OW_PLANT"] = 1;
        w.AddToArea(elder, area, new Vector3(15, 5, 0), 0);
        Assert.Equal(ForkPlantsSystem.TooBig, rule.Animate(elder, 10, master, "", 0, 5).Status);
        Assert.Equal(ForkPlantsSystem.Done, rule.Animate(elder, 10, master, "", 0, 8).Status);
        Assert.False(big.IsDestroyed);
    }

    [DataFact]
    public void NotEveryPlaceableIsAPlantAndAPlantCreatureIsCommandedInPlace()
    {
        var (w, area, rule, master) = Make();
        var chest = new Placeable { Tag = "CHEST" };
        w.Register(chest);
        w.AddToArea(chest, area, new Vector3(8, 8, 0), 0);
        Assert.Equal(ForkPlantsSystem.NotPlant, rule.Animate(chest, 10, master, Blueprint, 0, 0).Status);

        var mound = w.Creatures.FromBlueprint(Blueprint)!;
        mound.Locals.Ints["OW_PLANT"] = 1;
        w.AddToArea(mound, area, new Vector3(12, 12, 0), 0);
        var (status, same) = rule.Animate(mound, 5, master, "", 0, 0);
        Assert.Equal(ForkPlantsSystem.Done, status);
        Assert.Same(mound, same);
        Assert.Equal(master.Id, mound.Master);
        Run(rule, 6);
        Assert.False(mound.IsDestroyed);                            // a creature is let go, not removed
        Assert.Equal(GameObject.InvalidId, mound.Master);
        Assert.Equal(0f, ForkPlantsSystem.Left(mound));
    }
}
