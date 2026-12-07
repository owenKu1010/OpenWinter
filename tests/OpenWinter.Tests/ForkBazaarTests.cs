using OpenWinter.Aurora.Formats;
using System.Text.Json;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 435: the bazaar store built from fork_bazaar.2da.</summary>
public class ForkBazaarTests
{
    static ForkManeuversTests.Scene Setup()
    {
        var s = new ForkManeuversTests.Scene();
        var source = new MemorySource("bazaar");
        source.Set(ResKey.Of(ForkBazaar.Table, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   ResRef Shelf Price Source Rules MinLevel\r\n" +
            "0  @pouch SYSTEM 7 Test **** ****\r\n" +
            "1  @holysymbol SYSTEM **** Test CLASSIC ****\r\n" +
            "2  @unholy MATERIAL **** Test **** 99\r\n"));
        s.W.Resources.AddFirst(source); s.W.Resources.ClearCaches();
        return s;
    }

    static JsonElement View(ForkManeuversTests.Scene s) =>
        JsonSerializer.SerializeToElement(s.W.Inventory.StoreView(ForkBazaar.Of(s.W)!, s.Pc));

    [DataFact]
    public void TheBazaarIsBuiltFromTheTableAndShowsWhatThePlayerMaySee()
    {
        using var s = Setup();
        Assert.True(ForkBazaar.Available(s.W));
        var store = ForkBazaar.Of(s.W)!;
        Assert.Equal(ForkBazaar.StoreTag, store.Tag);
        Assert.Equal(3, store.Inventory.Count);
        var view = View(s);
        Assert.True(view.GetProperty("bazaar").GetBoolean());
        var items = view.GetProperty("items").EnumerateArray().ToList();
        Assert.Single(items);                                       // classic-only and level-99 are not shown
        Assert.Equal("SYSTEM", items[0].GetProperty("shelf").GetString());
        Assert.Equal("Test", items[0].GetProperty("source").GetString());
        Assert.Equal(7, items[0].GetProperty("price").GetInt32());   // the table's price for one
        s.Classic();
        Assert.Equal(2, View(s).GetProperty("items").GetArrayLength());
    }

    [DataFact]
    public void ARodRowMakesTheTablesRodsPricedByTheTable()
    {
        using var s = new ForkManeuversTests.Scene();
        var source = new MemorySource("bazaar rod");
        const string eol = "\r\n";
        source.Set(ResKey.Of(RodMaking.Table, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0" + eol + eol + "   Key Name Price CasterLevel Spells Props Feats Align" + eol +
            "0  alpha Alpha 3000 5 **** **** **** ****" + eol +
            "1  beta Beta 9000 7 **** **** **** ****" + eol));
        source.Set(ResKey.Of(ForkBazaar.Table, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0" + eol + eol + "   ResRef Shelf Price Source Rules MinLevel" + eol +
            "0  @rod:BETA MATERIAL **** Test **** ****" + eol +
            "1  @rod:alpha MATERIAL 1 Test **** ****" + eol));
        s.W.Resources.AddFirst(source); s.W.Resources.ClearCaches();
        var items = View(s).GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.Equal(9000, items.First(i => i.GetProperty("name").GetString() == "Beta").GetProperty("price").GetInt32());     // the row's own price
        Assert.Equal(1, items.First(i => i.GetProperty("name").GetString() == "Alpha").GetProperty("price").GetInt32());        // the bazaar's Price wins
        Assert.Contains(ForkBazaar.Of(s.W)!.Inventory, i => i.Locals.Ints.GetValueOrDefault(RodMaking.Local) == 2);
    }

    [DataFact]
    public void AScrollOfTheBazaarNamesItsSpellAndWhereTheSpellComesFrom()
    {
        using var s = new ForkManeuversTests.Scene();
        var source = new MemorySource("bazaar scroll");
        source.Set(ResKey.Of(ForkBazaar.Table, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   ResRef Shelf Price Source Rules MinLevel\r\n" +
            "0  nw_it_sparscr112 SCROLL **** Test **** ****\r\n" +
            "1  @pouch SYSTEM 7 Test **** ****\r\n"));
        s.W.Resources.AddFirst(source); s.W.Resources.ClearCaches();
        var items = View(s).GetProperty("items").EnumerateArray().ToList();
        var scroll = items.FirstOrDefault(i => i.GetProperty("resref").GetString() == "nw_it_sparscr112");
        Assert.NotEqual(JsonValueKind.Undefined, scroll.ValueKind);
        Assert.True(scroll.GetProperty("spell").GetInt32() >= 0);
        Assert.Equal("nwn", scroll.GetProperty("spellOrigin").GetString());
        var pouch = items.First(i => i.GetProperty("shelf").GetString() == "SYSTEM");
        Assert.Equal(-1, pouch.GetProperty("spell").GetInt32());     // no cast-spell property: no spell
        Assert.Equal("", pouch.GetProperty("spellOrigin").GetString());
    }

    [DataFact]
    public void ASwitchRowShowsOnlyWhileItsModuleIntegerIsOn()
    {
        using var s = new ForkManeuversTests.Scene();
        var source = new MemorySource("bazaar switch");
        source.Set(ResKey.Of(ForkBazaar.Table, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   ResRef Shelf Price Source Rules MinLevel Switch\r\n" +
            "0  @pouch SYSTEM 7 Test **** **** ****\r\n" +
            "1  @unholy COMPONENT 9 Old **** **** PRC_MATERIAL_COMPONENTS\r\n"));
        s.W.Resources.AddFirst(source); s.W.Resources.ClearCaches();
        Assert.Single(View(s).GetProperty("items").EnumerateArray());
        s.W.Module.Locals.Ints["PRC_MATERIAL_COMPONENTS"] = 1;
        Assert.Equal(2, View(s).GetProperty("items").GetArrayLength());
        s.W.Module.Locals.Ints["PRC_MATERIAL_COMPONENTS"] = 0;
        Assert.Single(View(s).GetProperty("items").EnumerateArray());
    }

    [DataFact]
    public void TheMaterialRuleDecidesWhoPaysAndTheBazaarShowsItsOwnShelf()
    {
        using var s = new ForkManeuversTests.Scene(false);
        var source = new MemorySource("materialcomp");
        source.Set(ResKey.Of("prc_spells", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Component1 Component2\r\n0  mc_x ****\r\n1  **** ****\r\n"));
        s.W.Resources.AddFirst(source); s.W.Resources.ClearCaches();
        Assert.Equal(ForkMaterials.Book, ForkMaterials.Mode(s.W));                        // the tabletop default
        Assert.True(ForkMaterials.NoGold(s.W, 0));
        Assert.False(ForkMaterials.NoGold(s.W, 1));                                       // no component in the row: gold stays
        Assert.False(ForkMaterials.NoGold(s.W, 50));
        Assert.True(ForkMaterials.Set(s.W, ForkMaterials.Gold));
        Assert.False(ForkMaterials.NoGold(s.W, 0));
        Assert.True(ForkMaterials.Set(s.W, ForkMaterials.Prc));
        Assert.True(ForkMaterials.NoGold(s.W, 0));
        Assert.False(ForkMaterials.Set(s.W, "nonsense"));
        Assert.Equal(ForkMaterials.Prc, ForkMaterials.Mode(s.W));
    }

    [DataFact]
    public void BuyingThePouchTakesGoldAndTheRemindSwitchIsKept()
    {
        using var s = new ForkManeuversTests.Scene(false);
        s.Pc.Gold = 100;
        Assert.True(ForkMaterialShop.Buy(s.W, s.Pc, "pouch"));
        Assert.Equal(100 - ForkMaterialShop.PouchPrice, s.Pc.Gold);
        Assert.NotNull(s.W.Inventory.FindByTag(s.Pc, ForkPreCast.PouchTag));
        Assert.False(ForkMaterialShop.Buy(s.W, s.Pc, "pouch"));                          // already carried
        Assert.False(ForkMaterialShop.Buy(s.W, s.Pc, "nonsense"));
        s.Pc.Gold = 0;
        Assert.False(ForkMaterialShop.Buy(s.W, s.Pc, "symbol"));                         // no gold
    }

    [DataFact]
    public void WithoutTheTableThereIsNoBazaar()
    {
        using var s = new ForkManeuversTests.Scene();
        Assert.False(ForkBazaar.Available(s.W));
        Assert.Null(ForkBazaar.Of(s.W));
        Assert.False(ForkBazaar.Open(s.W, s.Pc));
    }
}
