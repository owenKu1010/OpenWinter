using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 501: which spells are the original game's, PRC8's or this game's own (the bazaar's scroll shelves).</summary>
public class ForkSpellOriginTests
{
    static World Make() => new(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));

    static void Put(World w, string name, string body)
    {
        var src = new MemorySource(name);
        src.Set(ResKey.Of(name.Split(' ')[0], ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\r\n\r\n" + body));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
    }

    [DataFact]
    public void ARowOfTheBaseGameIsNwnAndASpellScrollNamesItsSpell()
    {
        var w = Make(); using var _ = w.Resources;
        Assert.Equal(ForkSpellOrigin.Nwn, ForkSpellOrigin.Of(w, 0));
        Assert.Equal(ForkSpellOrigin.Nwn, ForkSpellOrigin.Of(w, 59));                  // Fireball
        Assert.Equal("", ForkSpellOrigin.Of(w, -1));
        Assert.Equal("", ForkSpellOrigin.Of(w, 99999999));
        var scroll = w.Items.FromBlueprint("nw_it_sparscr112");                          // Fireball scroll
        Assert.NotNull(scroll);
        {
            int spell = ForkSpellOrigin.SpellOf(w, scroll);
            Assert.True(spell >= 0);
            Assert.Equal(ForkSpellOrigin.Nwn, ForkSpellOrigin.Of(w, spell));
        }
        var potion = w.Items.FromBlueprint("nw_it_mpotion001");                          // a potion with a cast-spell property or none: never throws
        if (potion != null) Assert.True(ForkSpellOrigin.SpellOf(w, potion) >= -1);
        var plain = w.Items.FromBlueprint("nw_it_msmlmisc11");
        Assert.NotNull(plain);
        Assert.Equal(-1, ForkSpellOrigin.SpellOf(w, plain));
    }

    static string Blanks(int from, int to) => string.Concat(Enumerable.Range(from, to - from).Select(i => $"{i} ****\r\n"));

    [DataFact]
    public void TheLowerLayersTableIsPrc8AndWhatOnlyTheHigherOnesHaveIsOurs()
    {
        var w = Make(); using var _ = w.Resources;
        var key = ResKey.Of("spells", ResType.TwoDA);
        // the module's own hak carries PRC8's spells.2da (the real one in this install): row 1485 is PRC8's, 1484 is one of its blanks
        var prc = w.Resources.Sources.Last(s => s is not KeyBifSource && s.Contains(key));
        var prcRows = ForkSpellOrigin.Rows(prc.Read(key));
        if (!prcRows.Contains(1485) || prcRows.Contains(1484)) return;                  // another PRC8 than the one this was written against
        // this game's table on top: the base rows, PRC8's 1485, a spell in PRC8's blank 1484 and one far out
        Put(w, "spells ours", "   Label\r\n0 Row0\r\n1 Row1\r\n" + Blanks(2, 1484) + "1484 OurSpell\r\n1485 PrcSpell\r\n" + Blanks(1486, 20300) + "20300 OurFar\r\n");
        Assert.Equal(ForkSpellOrigin.Nwn, ForkSpellOrigin.Of(w, 1));
        Assert.Equal(ForkSpellOrigin.Prc8, ForkSpellOrigin.Of(w, 1485));
        Assert.Equal(ForkSpellOrigin.Ow, ForkSpellOrigin.Of(w, 1484));
        Assert.Equal(ForkSpellOrigin.Ow, ForkSpellOrigin.Of(w, 20300));
        Assert.Equal("", ForkSpellOrigin.Of(w, 1486));                                  // blank

        // the module's own table settles a row first
        Put(w, "fork_spellorigin", "   First Last Origin\r\n0 1485 1485 ow\r\n1 20300 20300 prc8\r\n");
        Assert.Equal(ForkSpellOrigin.Ow, ForkSpellOrigin.Of(w, 1485));
        Assert.Equal(ForkSpellOrigin.Prc8, ForkSpellOrigin.Of(w, 20300));
        Assert.Equal(ForkSpellOrigin.Ow, ForkSpellOrigin.Of(w, 1484));
    }

    [DataFact]
    public void WithOnlyOneLayerTheRegistryRowNumberDecides()
    {
        var w = Make(); using var _ = w.Resources;
        var key = ResKey.Of("spells", ResType.TwoDA);
        foreach (var s in w.Resources.Sources.Where(s => s is not KeyBifSource && s.Contains(key)).ToList()) w.Resources.Remove(s);
        // PRC8's rows and ours in one table: nothing but the row number says which is which
        Put(w, "spells merged", "   Label\r\n0 Row0\r\n1 Row1\r\n" + Blanks(2, 900) + "900 PrcSpell\r\n" + Blanks(901, 19500) + "19500 OurSpell\r\n");
        Assert.Equal(ForkSpellOrigin.Nwn, ForkSpellOrigin.Of(w, 0));
        Assert.Equal(ForkSpellOrigin.Prc8, ForkSpellOrigin.Of(w, 900));
        Assert.Equal(ForkSpellOrigin.Ow, ForkSpellOrigin.Of(w, ForkSpellOrigin.OwFirst));
    }
}
