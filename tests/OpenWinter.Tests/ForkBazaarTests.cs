using OpenWinter.Aurora.Formats;
using System.Text.Json;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Persistence;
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
    public void WithoutTheTableThereIsNoBazaar()
    {
        using var s = new ForkManeuversTests.Scene();
        Assert.False(ForkBazaar.Available(s.W));
        Assert.Null(ForkBazaar.Of(s.W));
        Assert.False(ForkBazaar.Open(s.W, s.Pc));
    }
}
