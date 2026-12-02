using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>A spell's costly material and XP components (fork_spellcomp), for crafting prices (DMG 3.5 p.286-287).</summary>
public class SpellComponentTests
{
    [Fact]
    public void TheTableGivesGoldAndXpAndNothingElseCosts()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("spellcomp");
        src.Set(ResKey.Of(SpellTable.ComponentTable, ResType.TwoDA),
            Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n  Spell Gold XP\r\n0 52 0 0\r\n1 151 1000 0\r\n2 64 0 500\r\n"));
        rm.AddFirst(src);
        var w = new World(rm);
        Assert.Equal((0, 0), (SpellTable.ComponentGold(w, 52), SpellTable.ComponentXp(w, 52)));
        Assert.Equal((1000, 0), (SpellTable.ComponentGold(w, 151), SpellTable.ComponentXp(w, 151)));
        Assert.Equal((0, 500), (SpellTable.ComponentGold(w, 64), SpellTable.ComponentXp(w, 64)));
        Assert.Equal(0, SpellTable.ComponentGold(w, 7));
    }
}
