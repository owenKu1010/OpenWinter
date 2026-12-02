using System.Text;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public sealed class StoreEditTests
{
    static byte[] A(string s) => Encoding.ASCII.GetBytes(s);

    static GffStruct Store()
    {
        var store = new GffStruct();
        store.Set("MarkUp", GffType.Int, 120u);
        store.Set("MarkDown", GffType.Int, 50u);
        return store;
    }

    static GffStruct Sword()
    {
        var item = new GffStruct();
        item.Set("TemplateResRef", GffType.ResRef, A("sword"));
        item.Set("BaseItem", GffType.Int, 1u);
        item.Set("Comment", GffType.String, A("builder's note"));
        item.Set("PaletteID", GffType.Byte, 3u);
        return item;
    }

    [Fact]
    public void A_store_is_known_by_its_pages_or_its_two_prices()
    {
        Assert.True(StoreEdit.IsStore(Store()));
        var pages = new GffStruct();
        pages.Set(StoreEdit.Pages, GffType.List, new List<GffStruct>());
        Assert.True(StoreEdit.IsStore(pages));
        Assert.False(StoreEdit.IsStore(Sword()));
        Assert.True(StoreEdit.ByBlueprint(Store(), placed: false));
        Assert.False(StoreEdit.ByBlueprint(Store(), placed: true));
    }

    [Fact]
    public void Goods_go_to_the_end_of_their_page_and_a_missing_page_is_made_in_order()
    {
        var store = Store();
        var stack = new CommandStack();
        stack.Do(StoreEdit.Add(store, 4, StoreEdit.Listing(A("sword")), false, "Add goods"));
        stack.Do(StoreEdit.Add(store, 0, StoreEdit.Listing(A("mail")), true, "Add goods"));
        for (int i = 0; i < 11; i++) stack.Do(StoreEdit.Add(store, 4, StoreEdit.Listing(A("axe" + i)), false, "Add goods"));

        Assert.Equal([0u, 4u], store.GetList(StoreEdit.Pages).Select(p => p.Id));
        var weapons = StoreEdit.GoodsOf(store, 4);
        Assert.Equal(12, weapons.Count);
        Assert.Equal("sword", Encoding.ASCII.GetString(StoreEdit.ResRefOf(weapons[0])));
        Assert.Equal((1u, 1u, 11u), (weapons[11].GetUInt("Repos_PosX"), weapons[11].GetUInt("Repos_Posy"), weapons[11].Id));
        Assert.Null(weapons[0].Find(StoreEdit.Infinite));
        Assert.Equal(1u, StoreEdit.GoodsOf(store, 0)[0].GetUInt(StoreEdit.Infinite));
        Assert.True(StoreEdit.ByBlueprint(store, placed: true)); // what the goods are decides, once there are some
        Assert.Empty(StoreEdit.GoodsOf(store, 2));

        for (int i = 0; i < 13; i++) stack.Undo();
        Assert.Empty(store.GetList(StoreEdit.Pages));
        stack.Redo();
        Assert.Single(StoreEdit.GoodsOf(store, 4));
    }

    [Fact]
    public void A_placed_store_gets_the_item_whole_without_the_palette_fields()
    {
        var blueprint = Sword();
        var goods = StoreEdit.Stocked(blueprint, A("sword"));
        Assert.NotSame(blueprint, goods);
        Assert.Null(goods.Find("Comment"));
        Assert.Null(goods.Find("PaletteID"));
        Assert.Equal(1u, goods.GetUInt("BaseItem"));
        Assert.NotNull(blueprint.Find("Comment"));
        Assert.Null(goods.Find(StoreEdit.Res));

        var bare = new GffStruct();
        bare.Set("BaseItem", GffType.Int, 2u);
        Assert.Equal("axe", Encoding.ASCII.GetString(StoreEdit.ResRefOf(StoreEdit.Stocked(bare, A("axe")))));

        var store = Store();
        new CommandStack().Do(StoreEdit.Add(store, 4, goods, false, "Add goods"));
        Assert.False(StoreEdit.ByBlueprint(store, placed: false));
    }

    [Fact]
    public void Goods_are_removed_and_marked_and_what_is_so_already_makes_no_change()
    {
        var store = Store();
        var stack = new CommandStack();
        stack.Do(StoreEdit.Add(store, 1, StoreEdit.Listing(A("a")), false, "Add goods"));
        stack.Do(StoreEdit.Add(store, 1, StoreEdit.Listing(A("b")), false, "Add goods"));

        Assert.Null(StoreEdit.SetInfinite(store, 1, 0, false, "Change goods"));
        Assert.Null(StoreEdit.SetInfinite(store, 1, 5, true, "Change goods"));
        stack.Do(StoreEdit.SetInfinite(store, 1, 0, true, "Change goods")!);
        Assert.Equal(1u, StoreEdit.GoodsOf(store, 1)[0].GetUInt(StoreEdit.Infinite));
        stack.Undo();
        Assert.Equal(0u, StoreEdit.GoodsOf(store, 1)[0].GetUInt(StoreEdit.Infinite));

        Assert.Null(StoreEdit.Remove(store, 1, 2, "Remove goods"));
        Assert.Null(StoreEdit.Remove(store, 3, 0, "Remove goods"));
        stack.Do(StoreEdit.Remove(store, 1, 0, "Remove goods")!);
        Assert.Equal(["b"], StoreEdit.GoodsOf(store, 1).Select(g => Encoding.ASCII.GetString(StoreEdit.ResRefOf(g))));
        stack.Undo();
        Assert.Equal(["a", "b"], StoreEdit.GoodsOf(store, 1).Select(g => Encoding.ASCII.GetString(StoreEdit.ResRefOf(g))));
    }

    [Fact]
    public void Only_the_numbers_that_differ_are_changed_and_minus_one_is_kept()
    {
        var store = Store();
        Assert.Empty(StoreEdit.SetNumbers(store, [120, 50, null, null, null, null], null, "Change store"));
        var parts = StoreEdit.SetNumbers(store, [150, 50, -1, null, 100, null], true, "Change store");
        Assert.Equal(4, parts.Count);
        var stack = new CommandStack();
        stack.Do(new CompositeCommand("Change store", parts));
        Assert.Equal((150, -1, 100, 1u), (unchecked((int)store.GetUInt("MarkUp")), unchecked((int)store.GetUInt("StoreGold")), unchecked((int)store.GetUInt("IdentifyPrice")), store.GetUInt("BlackMarket")));
        Assert.Null(store.Find("MaxBuyPrice"));
        Assert.Empty(StoreEdit.SetNumbers(store, [150, 50, -1, null, 100, null], true, "Change store"));
        stack.Undo();
        Assert.Equal(120u, store.GetUInt("MarkUp"));
        Assert.Null(store.Find("StoreGold"));
        Assert.Null(store.Find("BlackMarket"));
    }

    [Fact]
    public void Tokens_the_game_left_are_listed_once_and_colour_tokens_are_not()
    {
        Assert.Equal(["<NoSuch>", "<CUSTOM9>"], DialogEdit.TokensLeft("Hi <NoSuch>, <cþ  >red</c> <CUSTOM9> and <NoSuch> again"));
        Assert.Empty(DialogEdit.TokensLeft("3 < 4 and 5 > 2 <> done"));
        Assert.Equal(["<b>"], DialogEdit.TokensLeft("a < <b> >"));
        Assert.Empty(DialogEdit.TokensLeft(""));
    }

    [Fact]
    public void The_kinds_a_store_buys_are_set_as_one_change_that_keeps_what_stays()
    {
        var store = Store();
        var stack = new CommandStack();
        Assert.Empty(StoreEdit.Buying(store, StoreEdit.WillNot));
        Assert.Empty(StoreEdit.SetBuying(store, StoreEdit.WillNot, [], "x"));
        stack.Do(new CompositeCommand("Change store", StoreEdit.SetBuying(store, StoreEdit.WillNot, [4, 9, 4], "x")));
        Assert.Equal([4, 9], StoreEdit.Buying(store, StoreEdit.WillNot));
        Assert.All(store.GetList(StoreEdit.WillNot), s => Assert.Equal(StoreEdit.BuyStruct, s.Id));
        var kept = store.GetList(StoreEdit.WillNot)[1];

        var parts = StoreEdit.SetBuying(store, StoreEdit.WillNot, [9, 2], "x");
        Assert.Equal(2, parts.Count);
        stack.Do(new CompositeCommand("Change store", parts));
        Assert.Equal([9, 2], StoreEdit.Buying(store, StoreEdit.WillNot));
        Assert.Same(kept, store.GetList(StoreEdit.WillNot)[0]);
        Assert.Empty(StoreEdit.SetBuying(store, StoreEdit.WillNot, [2, 9], "x"));
        Assert.Empty(StoreEdit.Buying(store, StoreEdit.WillOnly));

        stack.Undo();
        Assert.Equal([4, 9], StoreEdit.Buying(store, StoreEdit.WillNot));
        stack.Undo();
        Assert.Null(store.Find(StoreEdit.WillNot));
    }

    [Fact]
    public void Goods_change_places_on_their_page_and_go_to_another_page()
    {
        var store = Store();
        var stack = new CommandStack();
        GffStruct Named(string name) { var g = Sword(); g.Set("TemplateResRef", GffType.ResRef, A(name)); return g; }
        foreach (string name in new[] { "a", "b", "c" }) stack.Do(StoreEdit.Add(store, 4, StoreEdit.Stocked(Named(name), A(name)), false, "x"));
        string Order(uint page) => string.Join(",", StoreEdit.GoodsOf(store, page).Select(g => Encoding.ASCII.GetString(StoreEdit.ResRefOf(g)) + g.GetUInt("Repos_PosX")));
        Assert.Equal("a0,b1,c2", Order(4));
        Assert.Null(StoreEdit.Move(store, 4, 0, -1, "x"));
        Assert.Null(StoreEdit.Move(store, 4, 2, 1, "x"));
        Assert.Null(StoreEdit.Move(store, 1, 0, 1, "x"));
        stack.Do(StoreEdit.Move(store, 4, 0, 1, "x")!);
        Assert.Equal("b0,a1,c2", Order(4));
        stack.Undo();
        Assert.Equal("a0,b1,c2", Order(4));

        Assert.Null(StoreEdit.MoveToPage(store, 4, 1, 4, "x"));
        Assert.Null(StoreEdit.MoveToPage(store, 4, 3, 0, "x"));
        stack.Do(StoreEdit.MoveToPage(store, 4, 1, 0, "x")!);
        Assert.Equal("a0,c2", Order(4));
        Assert.Equal("b0", Order(0));
        Assert.Equal(0u, store.GetList(StoreEdit.Pages)[0].Id);
        stack.Do(StoreEdit.MoveToPage(store, 4, 1, 0, "x")!);
        Assert.Equal("b0,c1", Order(0));
        stack.Undo(); stack.Undo();
        Assert.Equal("a0,b1,c2", Order(4));
        Assert.Null(StoreEdit.Page(store, 0));
    }
}
