using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>A domain slot is only known by SpellDomain on its entry: writing the list again keeps the mark.</summary>
public class DomainSlotSaveTests
{
    [Fact]
    public void SavingKeepsTheDomainMark()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("domain slot save");
        src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Name Label MemorizesSpells SpellbookRestricted SpellCaster SpellGainTable SpellcastingAbil SpellTableColumn SpellKnownTable PickDomains
0   -1 A 0 **** **** **** **** **** **** ****
1   -1 B 0 **** **** **** **** **** **** ****
2   0 Cleric 1 0 1 **** WIS Cleric **** 1
"""));
        rm.Add(src);
        var w = new World(rm);
        var c = new Creature();
        c.Classes.Add(new CreatureClass { Class = 2, Level = 3 });
        c.Classes[0].Memorized[1].AddRange([(1, 0, true), (5, 0, true), (2, 0, false)]);
        c.DomainSlots.Add((0, 1, 1));
        var mem = ObjectSerializer.CreatureGff(w, c, uint.MaxValue, asCharacter: true).GetList("ClassList")[0].GetList("MemorizedList1");
        Assert.Equal([0, 1, 0], mem.Select(m => (int)m.GetInt("SpellDomain")));
        Assert.Equal([1, 5, 2], mem.Select(m => (int)m.GetInt("Spell")));
    }
}
