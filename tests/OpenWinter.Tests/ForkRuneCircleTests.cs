using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 534: rune circles (Craft Rune Circle, Races of Stone p.168).</summary>
public class ForkRuneCircleTests
{
    static (World W, Area A) Stage()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var src = new MemorySource("runecircle");
        src.Set(ResKey.Of(ForkRuneCircle.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(
            "2DA V2.0\n\n   Label Name Radius Races Maker HP Attack ACDeflect SaveAll SkillMod Immune\n" +
            "0 dwarfhold Hold 10 Dwarf **** 60 2 2 2 **** ****\n" +
            "1 gnomesong Song 20 **** Gnome 30 0 0 0 Perform:5 ****\n"));
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        w.Register(w.Module);
        var a = new Area { ResRef = "rc", Tag = "RC", Width = 3, Height = 3 };
        w.Register(a);
        w.Areas.Add(a);
        float s = 3 * Area.TileSize;
        a.Walkmesh.Add(new(0, 0, 0), new(s, 0, 0), new(s, s, 0), 4, true);
        a.Walkmesh.Add(new(0, 0, 0), new(s, s, 0), new(0, s, 0), 4, true);
        return (w, a);
    }

    static Creature Spawn(World w, Area a, Vector2 at, int race)
    {
        var c = new Creature { Tag = "RC" + race, Race = (ushort)race, AILevel = 2 };
        w.AddToArea(c, a, new Vector3(at, 0), 0);
        return c;
    }

    static int Count(Creature c, string label) => c.Effects.Count(e => e.Tag == ForkRuneCircle.EffectTagPrefix + label.ToUpperInvariant());

    [Fact]
    public void ACircleGivesItsEffectToTheRightRacesInsideItAndTakesItAwayOutside()
    {
        var (w, a) = Stage();
        int dwarf = 0;
        var races = w.Resources.TwoDA("racialtypes");
        for (int r = 0; r < races.RowCount; r++) if (races.Get(r, "Label").Equals("Dwarf", StringComparison.OrdinalIgnoreCase)) dwarf = r;
        int human = dwarf == 6 ? 0 : 6;
        var inside = Spawn(w, a, new(12, 10), dwarf);
        var elf = Spawn(w, a, new(12, 12), human);
        var far = Spawn(w, a, new(25, 25), dwarf);
        var circle = ForkRuneCircle.Create(w, new Location(a.Id, new Vector3(10, 10, 0), 0), "dwarfhold", inside);
        Assert.NotNull(circle);
        Assert.Equal("dwarfhold", ForkRuneCircle.Circles(a).Single().Locals.Strings[ForkRuneCircle.LabelLocal]);
        var sys = w.System<ForkRuneCircle>();
        sys.Step(1.1f);
        Assert.Equal(3, Count(inside, "dwarfhold"));            // attack, deflection, saves
        Assert.Equal(0, Count(elf, "dwarfhold"));               // the circle is for dwarves
        Assert.Equal(0, Count(far, "dwarfhold"));               // out of its reach
        Assert.Equal(1, ForkRuneCircle.Inside(w, inside).Count);

        inside.Position = new Vector3(25, 10, 0);               // steps out
        sys.Step(1.1f);
        Assert.Equal(0, Count(inside, "dwarfhold"));

        inside.Position = new Vector3(10, 11, 0);               // and in again, then the stone is broken
        sys.Step(1.1f);
        Assert.Equal(3, Count(inside, "dwarfhold"));
        circle!.CurrentHitPoints = 0;
        sys.Step(1.1f);
        Assert.Equal(0, Count(inside, "dwarfhold"));
    }

    [Fact]
    public void ACircleStandsFacingTheWayItsLocationSays()
    {
        var (w, a) = Stage();
        var dwarf = new Creature { Tag = "RDw", Race = 0 };
        var races = w.Resources.TwoDA("racialtypes");
        for (int r = 0; r < races.RowCount; r++) if (races.Get(r, "Label").Equals("Dwarf", StringComparison.OrdinalIgnoreCase)) dwarf.Race = (ushort)r;
        w.AddToArea(dwarf, a, new Vector3(5, 5, 0), 0);
        var circle = ForkRuneCircle.Create(w, new Location(a.Id, new Vector3(10, 10, 0), 90), "dwarfhold", dwarf)!;
        Assert.Equal(90f, circle.FacingDegrees, 1);
    }

    [Fact]
    public void OnlyTheKindOfCreatureTheCircleNeedsMayCutIt()
    {
        var (w, a) = Stage();
        var human = Spawn(w, a, new(5, 5), 6);
        Assert.Null(ForkRuneCircle.Create(w, new Location(a.Id, new Vector3(10, 10, 0), 0), "gnomesong", human));   // Maker: Gnome
        Assert.Null(ForkRuneCircle.Create(w, new Location(a.Id, new Vector3(10, 10, 0), 0), "nosuch", human));
        Assert.Empty(ForkRuneCircle.Circles(a));
    }
}
