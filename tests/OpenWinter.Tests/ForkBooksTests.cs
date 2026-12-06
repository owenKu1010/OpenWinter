using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 547: spells and domains by the book they come from, books on or off.</summary>
public class ForkBooksTests
{
    const string Books = """
2DA V2.0

   Book NameStrRef Default
0 PHB **** 1
1 SPC **** 0
""";

    const string List = """
2DA V2.0

   Kind Row Book Page
0 spell 5 SPC 10
1 spell 6 SPC 11
2 spell 6 PHB 12
3 domain 3 SPC 20
""";

    static World Stage()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var source = new MemorySource("books");
        source.Set(ResKey.Of(ForkBooks.BooksTable, ResType.TwoDA), Encoding.UTF8.GetBytes(Books));
        source.Set(ResKey.Of(ForkBooks.ListTable, ResType.TwoDA), Encoding.UTF8.GetBytes(List));
        rm.AddFirst(source);
        rm.ClearCaches();
        var w = new World(rm);
        w.Register(w.Module);
        return w;
    }

    [Fact]
    public void ABookOffByDefaultKeepsItsOwnSpellsAndDomainsOutUntilTurnedOn()
    {
        var w = Stage();
        Assert.False(ForkBooks.SpellOpen(w, 5));
        Assert.True(ForkBooks.SpellOpen(w, 6));    // also in the core book
        Assert.True(ForkBooks.SpellOpen(w, 7));    // in no list
        Assert.False(ForkBooks.DomainOpen(w, 3));
        w.ChooseBook("spc", true);
        Assert.True(ForkBooks.SpellOpen(w, 5));
        Assert.True(ForkBooks.DomainOpen(w, 3));
        w.ChooseBook("SPC", false);
        Assert.False(ForkBooks.SpellOpen(w, 5));
        Assert.Equal(2, ForkBooks.All(w).Count);
    }

    [Fact]
    public void ATurnedOffCoreBookTakesItsSpellsAway()
    {
        var w = Stage();
        w.ChooseBook("PHB", false);
        w.ChooseBook("SPC", true);
        Assert.True(ForkBooks.SpellOpen(w, 6));    // the other book prints it
        w.ChooseBook("SPC", false);
        Assert.False(ForkBooks.SpellOpen(w, 6));
    }

    [Fact]
    public void ADomainSpellOfAClosedBookIsNotOfferedButStillGranted()
    {
        var w = Stage();
        int domain = -1, spell = -1;
        for (int d = 0; d < w.Resources.TwoDA("domains").RowCount && spell < 0; d++)
            if (OpenWinter.Game.Spells.ForkDomainSpells.Raw(w, d, 1) is >= 0 and var s) { domain = d; spell = s; }
        Assert.True(spell >= 0);
        var src = new MemorySource("books2");
        src.Set(ResKey.Of(ForkBooks.ListTable, ResType.TwoDA), Encoding.UTF8.GetBytes($"2DA V2.0\n\n   Kind Row Book Page\n0 spell {spell} SPC 1\n"));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        Assert.Equal(-1, OpenWinter.Game.Spells.ForkDomainSpells.Spell(w, domain, 1));
        Assert.Equal(spell, OpenWinter.Game.Spells.ForkDomainSpells.Raw(w, domain, 1));
        Assert.True(OpenWinter.Game.Spells.ForkDomainSpells.Grants(w, domain, -1, 1, spell));   // one already held is cast as before
        w.ChooseBook("SPC", true);
        Assert.Equal(spell, OpenWinter.Game.Spells.ForkDomainSpells.Spell(w, domain, 1));
    }
}
