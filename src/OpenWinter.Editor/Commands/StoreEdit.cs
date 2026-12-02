using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// A store's goods and prices, as the public description of the store format gives them: a
/// store has up to five pages of goods (StoreList, told apart by their struct number), each a
/// list of items. A store blueprint (.utm) names each item by its blueprint (InventoryRes);
/// a store placed in an area holds each item whole, as the item's own fields.
/// </summary>
public static class StoreEdit
{
    public const ushort Utm = 2051, Uti = 2025;
    public const string Pages = "StoreList", Goods = "ItemList", Res = "InventoryRes", Infinite = "Infinite";

    /// <summary>What the five pages hold, by the page's struct number.</summary>
    public static readonly string[] PageNames = ["Armor", "Miscellaneous", "Potions and scrolls", "Rings and amulets", "Weapons"];

    /// <summary>The whole numbers of a store that set its prices and its purse, in the order shown.</summary>
    public static readonly string[] Numbers = ["MarkUp", "MarkDown", "StoreGold", "MaxBuyPrice", "IdentifyPrice", "BM_MarkDown"];

    /// <summary>True for the fields of a store: a blueprint's, or a placed store's.</summary>
    public static bool IsStore(GffStruct node) => node.Find(Pages) != null || node.Find("MarkUp") != null && node.Find("MarkDown") != null;

    public static GffStruct? Page(GffStruct store, uint page) => store.GetList(Pages).FirstOrDefault(p => p.Id == page);

    /// <summary>The goods of a page, in the order the file has them; none when the store has no such page.</summary>
    public static List<GffStruct> GoodsOf(GffStruct store, uint page) => Page(store, page)?.GetList(Goods) ?? [];

    /// <summary>
    /// True when the store names its goods by blueprint: a store blueprint. A store with no
    /// goods yet is taken for what <paramref name="placed"/> says.
    /// </summary>
    public static bool ByBlueprint(GffStruct store, bool placed)
    {
        foreach (var page in store.GetList(Pages))
            foreach (var goods in page.GetList(Goods))
                return goods.Find(Res) != null;
        return !placed;
    }

    /// <summary>The blueprint an entry of goods is or came from; "" when it names none.</summary>
    public static byte[] ResRefOf(GffStruct goods) => goods.GetRaw(Res) ?? goods.GetRaw("TemplateResRef") ?? [];

    /// <summary>An entry of goods for a store blueprint: the item's blueprint by name.</summary>
    public static GffStruct Listing(byte[] resRef)
    {
        var goods = new GffStruct();
        goods.Set(Res, GffType.ResRef, resRef);
        return goods;
    }

    /// <summary>An entry of goods for a placed store: the item blueprint's own fields, with the blueprint's name.</summary>
    public static GffStruct Stocked(GffStruct itemBlueprint, byte[] resRef)
    {
        var goods = itemBlueprint.Clone();
        goods.Fields.RemoveAll(f => f.Label is "Comment" or "PaletteID");
        if (goods.Find("TemplateResRef") == null) goods.Set("TemplateResRef", GffType.ResRef, resRef);
        return goods;
    }

    /// <summary>
    /// Puts an entry at the end of a page's goods; the page is made when the store has none of
    /// this number. The entry gets its place in the page's grid (ten to a row) and, when asked,
    /// the mark that it never runs out.
    /// </summary>
    public static IEditCommand Add(GffStruct store, uint page, GffStruct goods, bool infinite, string label)
    {
        var parts = new List<IEditCommand>();
        var into = Page(store, page);
        if (into == null)
        {
            into = new GffStruct { Id = page };
            into.Set(Goods, GffType.List, new List<GffStruct>());
            var pages = store.GetList(Pages);
            int at = pages.FindIndex(p => p.Id > page);
            parts.Add(new InsertStructCommand(store, Pages, at < 0 ? pages.Count : at, into, label));
        }
        int count = into.GetList(Goods).Count;
        goods.Id = (uint)count;
        goods.Set("Repos_PosX", GffType.Word, (uint)(count % 10));
        goods.Set("Repos_Posy", GffType.Word, (uint)(count / 10));
        if (infinite) goods.Set(Infinite, GffType.Byte, 1u);
        else goods.Fields.RemoveAll(f => f.Label == Infinite);
        parts.Add(new InsertStructCommand(into, Goods, count, goods, label));
        return parts.Count == 1 ? parts[0] : new CompositeCommand(label, parts);
    }

    /// <summary>Takes an entry out of a page's goods; null when there is no such entry.</summary>
    public static IEditCommand? Remove(GffStruct store, uint page, int index, string label)
    {
        if (Page(store, page) is not { } from || index < 0 || index >= from.GetList(Goods).Count) return null;
        return new RemoveStructCommand(from, Goods, from.GetList(Goods)[index], label);
    }

    /// <summary>Marks an entry as never running out, or as running out; null when it is so already or there is no such entry.</summary>
    public static IEditCommand? SetInfinite(GffStruct store, uint page, int index, bool on, string label)
    {
        var goods = GoodsOf(store, page);
        if (index < 0 || index >= goods.Count || (goods[index].GetUInt(Infinite) != 0) == on) return null;
        return new SetFieldCommand(goods[index], Infinite, GffType.Byte, on ? 1u : 0u, label);
    }

    /// <summary>
    /// The changes that give a store its numbers (in the order of <see cref="Numbers"/>; null
    /// leaves one as it is) and its black market mark; empty when all of it is so already.
    /// </summary>
    public static List<IEditCommand> SetNumbers(GffStruct store, IReadOnlyList<int?> numbers, bool? blackMarket, string label)
    {
        var parts = new List<IEditCommand>();
        for (int i = 0; i < Numbers.Length && i < numbers.Count; i++)
            if (numbers[i] is { } n && (store.Find(Numbers[i]) == null || unchecked((int)store.GetUInt(Numbers[i])) != n))
                parts.Add(new SetFieldCommand(store, Numbers[i], GffType.Int, unchecked((uint)n), label));
        if (blackMarket is { } bm && (store.Find("BlackMarket") == null || (store.GetUInt("BlackMarket") != 0) != bm))
            parts.Add(new SetFieldCommand(store, "BlackMarket", GffType.Byte, bm ? 1u : 0u, label));
        return parts;
    }

    // ---- what the store buys ----

    public const string WillNot = "WillNotBuy", WillOnly = "WillOnlyBuy";
    /// <summary>The struct number the entries of the two lists have in the original files.</summary>
    public const uint BuyStruct = 0x17E4;

    /// <summary>The base items of one of the two lists (<see cref="WillNot"/>, <see cref="WillOnly"/>), in the file's order.</summary>
    public static List<int> Buying(GffStruct store, string list) =>
        store.GetList(list).Select(e => unchecked((int)e.GetUInt("BaseItem"))).ToList();

    /// <summary>
    /// The changes that make one of the two lists hold just these base items: entries of
    /// others are taken out, missing ones are added at the end in the order given. Empty
    /// when the list holds them already.
    /// </summary>
    public static List<IEditCommand> SetBuying(GffStruct store, string list, IReadOnlyCollection<int> baseItems, string label)
    {
        var parts = new List<IEditCommand>();
        var had = new HashSet<int>();
        int kept = 0;
        foreach (var entry in store.GetList(list))
        {
            int item = unchecked((int)entry.GetUInt("BaseItem"));
            if (baseItems.Contains(item) && had.Add(item)) kept++;
            else parts.Add(new RemoveStructCommand(store, list, entry, label));
        }
        foreach (int item in baseItems)
        {
            if (!had.Add(item)) continue;
            var entry = new GffStruct { Id = BuyStruct };
            entry.Set("BaseItem", GffType.Int, unchecked((uint)item));
            parts.Add(new InsertStructCommand(store, list, kept++, entry, label));
        }
        return parts;
    }

    /// <summary>
    /// Moves an entry of a page up (-1) or down (1). The two entries change places in the
    /// list and in the page's grid. Null when it cannot go there.
    /// </summary>
    public static IEditCommand? Move(GffStruct store, uint page, int index, int by, string label)
    {
        if (Page(store, page) is not { } on) return null;
        var goods = on.GetList(Goods);
        if (by is not (1 or -1) || index < 0 || index >= goods.Count || index + by < 0 || index + by >= goods.Count) return null;
        GffStruct a = goods[index], b = goods[index + by];
        var parts = new List<IEditCommand>
        {
            new RemoveStructCommand(on, Goods, a, label),
            new InsertStructCommand(on, Goods, index + by, a, label),
        };
        foreach (string place in new[] { "Repos_PosX", "Repos_Posy" })
        {
            uint ofA = a.GetUInt(place), ofB = b.GetUInt(place);
            if (ofA == ofB) continue;
            parts.Add(new SetFieldCommand(a, place, GffType.Word, ofB, label));
            parts.Add(new SetFieldCommand(b, place, GffType.Word, ofA, label));
        }
        return new CompositeCommand(label, parts);
    }

    /// <summary>
    /// Moves an entry to the end of another page, which is made when the store lacks it; the
    /// entry gets the next place in that page's grid. Null when there is no such entry or it
    /// is on that page already.
    /// </summary>
    public static IEditCommand? MoveToPage(GffStruct store, uint page, int index, uint to, string label)
    {
        if (to == page || Page(store, page) is not { } from || index < 0 || index >= from.GetList(Goods).Count) return null;
        var goods = from.GetList(Goods)[index];
        var parts = new List<IEditCommand> { new RemoveStructCommand(from, Goods, goods, label) };
        var into = Page(store, to);
        if (into == null)
        {
            into = new GffStruct { Id = to };
            into.Set(Goods, GffType.List, new List<GffStruct>());
            var pages = store.GetList(Pages);
            int at = pages.FindIndex(p => p.Id > to);
            parts.Add(new InsertStructCommand(store, Pages, at < 0 ? pages.Count : at, into, label));
        }
        int count = into.GetList(Goods).Count;
        parts.Add(new SetFieldCommand(goods, "Repos_PosX", GffType.Word, (uint)(count % 10), label));
        parts.Add(new SetFieldCommand(goods, "Repos_Posy", GffType.Word, (uint)(count / 10), label));
        parts.Add(new InsertStructCommand(into, Goods, count, goods, label));
        return new CompositeCommand(label, parts);
    }
}
