using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 126: feeling teleport and movement spells used nearby (ForkSenseSpells).</summary>
[Collection("ForkSenseSpells")]
public class ForkSenseSpellTests
{
    const int DimensionDoor = 891, Haste = 78, Fireball = 58;

    static Creature Add(World w, OpenWinter.Game.Areas.Area area, float x)
    {
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10, Race = 6, Name = new LocString("Someone") };
        w.AddToArea(c, area, new(x, 15, 0), 0, exact: true, enterEvent: false);
        return c;
    }

    [DataFact]
    public void TheDragonFeelsTeleportSpellsAndJumpsInReach()
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var source = new MemorySource(ForkSenseSpells.Table);
        source.Set(ResKey.Of(ForkSenseSpells.Table, ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Group    Spell\r\n0  TELEPORT 891\r\n1  TELEPORT 78\r\n2  TELEPORT -1\r\n"));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();

        var dragon = Add(w, area, 30);
        var mage = Add(w, area, 45);                                            // 15 m = 49 ft
        var felt = new List<(Creature, GameObject, int)>();
        void Note(World ww, Creature c, GameObject by, int spell) { if (ww == w) felt.Add((c, by, spell)); }
        ForkSenseSpells.Felt += Note;
        try
        {
            ForkSenseSpells.SpellUsed(w, mage, DimensionDoor);
            Assert.Empty(felt);                                                  // not a sensing creature yet
            dragon.Locals.Ints[ForkSenseSpells.RadiusLocal] = 40;
            ForkSenseSpells.SpellUsed(w, mage, DimensionDoor);
            Assert.Empty(felt);                                                  // 40 ft: out of reach
            dragon.Locals.Ints[ForkSenseSpells.RadiusLocal] = 100;
            ForkSenseSpells.SpellUsed(w, mage, Fireball);
            Assert.Empty(felt);                                                  // not of its group
            ForkSenseSpells.SpellUsed(w, mage, Haste);
            Assert.Equal(new[] { (dragon, (GameObject)mage, Haste) }, felt);
            Assert.Equal(mage.Id, dragon.Locals.Objects[ForkSenseSpells.ByLocal]);
            Assert.Equal("东", ForkSenseSpells.Direction(dragon, dragon.Locals.Locations[ForkSenseSpells.AtLocal].Position));

            // A jump: a short one isn't felt, a long one is.
            felt.Clear();
            w.Jump(mage, new Location(area.Id, new(46, 15, 0), 0));
            Assert.Empty(felt);
            w.Jump(mage, new Location(area.Id, new(60, 15, 0), 0));
            Assert.Equal(ForkSenseSpells.Jump, Assert.Single(felt).Item3);
            ForkSenseSpells.SpellUsed(w, dragon, Haste);                         // not its own
            Assert.Single(felt);
            // Walking through a door or transition moves as far, but is not a jump.
            felt.Clear();
            w.Jump(mage, new Location(area.Id, new(46, 15, 0), 0), teleport: false);
            Assert.Empty(felt);
        }
        finally { ForkSenseSpells.Felt -= Note; }
    }
}
