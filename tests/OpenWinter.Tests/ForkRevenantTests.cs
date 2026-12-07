using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 533c: a ghost's rejuvenation (2d4 days, level check) and a lich's phylactery by data (fork_rebirth.2da).</summary>
public class ForkRevenantTests
{
    const string Rows = """
2DA V2.0

   Template Days DC Anchor Home
0 ghost 2d4 1 **** haunt
1 lich 1d10 **** {tag}_phylactery ****
""";

    static (World W, Area Area) Stage()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var source = new MemorySource("revenant");
        source.Set(ResKey.Of(ForkRebirth.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(Rows));
        rm.AddFirst(source);
        rm.ClearCaches();
        var w = new World(rm);
        w.Register(w.Module);
        var area = new Area { ResRef = "lich", Tag = "lich", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        float s = 4 * Area.TileSize;
        area.Walkmesh.Add(new(0, 0, 0), new(s, 0, 0), new(s, s, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(s, s, 0), new(0, s, 0), 4, true);
        return (w, area);
    }

    static Creature Spawn(World w, Area area, Vector3 at, string tag)
    {
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.AppearanceType = 6;
        c.Tag = tag;
        c.MaxHitPoints = c.CurrentHitPoints = 20;
        w.Register(c);
        w.AddToArea(c, area, at, 0);
        return c;
    }

    static int Alive(World w, string tag) => w.AllObjects.OfType<Creature>().Count(c => c.Tag == tag && !c.IsDead);

    [Fact]
    public void AGhostBoundWithoutAnObjectRisesWhereItHauntsAfterItsDays()
    {
        var (w, area) = Stage();
        var grave = new Placeable { Tag = "GRAVE" };
        w.Register(grave);
        w.AddToArea(grave, area, new(30, 30, 0), 0);
        var ghost = Spawn(w, area, new(5, 5, 0), "GHOST_A");
        Assert.Equal(ForkRebirth.Done, ForkRebirth.BindFree(w, ghost, "2d4", 1, "GRAVE"));      // the check can't fail at DC 1

        HitPoints.Die(w, ghost, GameObject.InvalidId);
        Assert.False(ghost.IsDestroyable);
        int hours = ForkRebirth.Hours(w, ghost);
        Assert.InRange(hours, 2 * 24, 8 * 24);                                                   // 2d4 days

        var rule = w.System<ForkRebirth>();
        w.Clock.AddHours(hours - 1);
        rule.Step(2f);
        Assert.Equal(0, Alive(w, "GHOST_A"));
        w.Clock.AddHours(2);
        rule.Step(2f);
        var fresh = Assert.Single(w.AllObjects.OfType<Creature>().Where(c => c.Tag == "GHOST_A" && !c.IsDead));
        Assert.True(Vector3.Distance(fresh.Position, grave.Position) < 1f);                       // at its haunt, not where it lay
        Assert.Equal(20, fresh.CurrentHitPoints);
        Assert.Equal(1, fresh.Locals.Ints[ForkRebirth.FreeLocal]);                               // still bound
        Assert.False(ghost.Locals.Ints.ContainsKey(ForkRebirth.FreeLocal));
        Assert.Equal(0, ForkRebirth.Hours(w, ghost));
    }

    [Fact]
    public void AFailedLevelCheckMeansAnOrdinaryDeath()
    {
        var (w, area) = Stage();
        var ghost = Spawn(w, area, new(5, 5, 0), "GHOST_B");
        ForkRebirth.BindFree(w, ghost, "2d4", 99);                                               // 1d20 + no Hit Dice never reaches 99
        HitPoints.Die(w, ghost, GameObject.InvalidId);
        Assert.Equal(0, ForkRebirth.Hours(w, ghost));
        Assert.False(ghost.Locals.Strings.ContainsKey(ForkRebirth.AtLocal));

        var noHome = Spawn(w, area, new(8, 8, 0), "GHOST_C");                                    // no home: where the corpse lies
        ForkRebirth.BindFree(w, noHome, "1", 0);
        HitPoints.Die(w, noHome, GameObject.InvalidId);
        w.Clock.AddHours(30);
        w.System<ForkRebirth>().Step(2f);
        var fresh = Assert.Single(w.AllObjects.OfType<Creature>().Where(c => c.Tag == "GHOST_C" && !c.IsDead));
        Assert.True(Vector3.Distance(fresh.Position, noHome.Position) < 3f);
    }

    [Fact]
    public void ATemplateRowBindsItsCarriers()
    {
        var (w, area) = Stage();
        var haunt = new Placeable { Tag = "haunt" };
        w.Register(haunt);
        w.AddToArea(haunt, area, new(20, 20, 0), 0);
        var ghost = Spawn(w, area, new(5, 5, 0), "GHOST_D");
        ghost.Locals.Strings[ForkTemplates.ListLocal] = "ghost";                                  // the row: 2d4 days, DC 1, home "haunt"
        HitPoints.Die(w, ghost, GameObject.InvalidId);
        Assert.InRange(ForkRebirth.Hours(w, ghost), 2 * 24, 8 * 24);
        w.Clock.AddHours(9 * 24);
        w.System<ForkRebirth>().Step(2f);
        var fresh = Assert.Single(w.AllObjects.OfType<Creature>().Where(c => c.Tag == "GHOST_D" && !c.IsDead));
        Assert.True(Vector3.Distance(fresh.Position, haunt.Position) < 1f);

        // The lich's row names the phylactery by the creature's own tag; with none in the world, it just dies.
        var lich = Spawn(w, area, new(8, 8, 0), "LICH_X");
        lich.Locals.Strings[ForkTemplates.ListLocal] = "lich";
        HitPoints.Die(w, lich, GameObject.InvalidId);
        Assert.Equal(0, ForkRebirth.Hours(w, lich));

        var lich2 = Spawn(w, area, new(10, 10, 0), "LICH_Y");
        lich2.Locals.Strings[ForkTemplates.ListLocal] = "lich";
        var phylactery = new Placeable { Tag = "LICH_Y_phylactery" };
        w.Register(phylactery);
        w.AddToArea(phylactery, area, new(35, 35, 0), 0);
        HitPoints.Die(w, lich2, GameObject.InvalidId);
        Assert.InRange(ForkRebirth.Hours(w, lich2), 1 * 24, 10 * 24);                            // 1d10 days
        w.Clock.AddHours(11 * 24);
        w.System<ForkRebirth>().Step(2f);
        var body = Assert.Single(w.AllObjects.OfType<Creature>().Where(c => c.Tag == "LICH_Y" && !c.IsDead));
        Assert.True(Vector3.Distance(body.Position, phylactery.Position) < 3f);
    }
}
