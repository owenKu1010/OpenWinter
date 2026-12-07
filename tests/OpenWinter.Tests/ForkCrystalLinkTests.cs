using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 548: a master goes to its psicrystal while the two are linked.</summary>
public class ForkCrystalLinkTests
{
    static (World W, Area Area, Creature Master, Creature Crystal) Stage()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        var area = new Area { ResRef = "link", Tag = "link", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        float s = 4 * Area.TileSize;
        area.Walkmesh.Add(new(0, 0, 0), new(s, 0, 0), new(s, s, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(s, s, 0), new(0, s, 0), 4, true);
        Creature Spawn(Vector3 at, string tag)
        {
            var c = w.Creatures.FromTemplate(new GffStruct());
            c.AppearanceType = 6;
            c.Tag = tag;
            c.MaxHitPoints = c.CurrentHitPoints = 20;
            w.Register(c);
            w.AddToArea(c, area, at, 0);
            return c;
        }
        var master = Spawn(new(5, 5, 0), "master");
        var crystal = Spawn(new(30, 30, 0), "crystal");
        ForkPsicrystal.Bond(w, crystal, master);
        return (w, area, master, crystal);
    }

    [Fact]
    public void AMasterGoesToItsCrystalWhileTheyAreLinkedAndNotBeyondTheRange()
    {
        var (w, _, master, crystal) = Stage();
        Assert.Same(crystal, ForkPsicrystal.Linked(w, master));
        crystal.Locals.Ints[ForkSpellEmitter.LinkRangeLocal] = 10;      // too short for the 35 metres between them
        Assert.Null(ForkPsicrystal.Linked(w, master));
        Assert.Equal(0, ForkPsicrystal.JumpToLinked(w, master));
        crystal.Locals.Ints.Remove(ForkSpellEmitter.LinkRangeLocal);
        crystal.Locals.Ints[ForkStay.Local] = 1;                         // it stays elsewhere and is still linked
        Assert.Equal(1, ForkPsicrystal.JumpToLinked(w, master));
        Assert.True(Vector2.Distance(new(master.Position.X, master.Position.Y), new(30, 30)) < 3);
    }
}
