using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Inventory;

/// <summary>
/// Things a table adds to modules that cannot be edited (a fork addition, request 60; both rules).
///
/// fork_storestock.2da: Module (the module's tag or name, **** any), Store (a store's tag or blueprint, a trailing *
/// matches what begins so, **** any), Item (a blueprint), Price (one unit's price before the store's mark-up, **** the
/// item's own), Count (how many; -1 or **** a stock that never runs out). The row is stocked the first time the store
/// opens; the store's local string OW_STOCKED remembers which blueprints went in, so a saved game does not stock twice.
///
/// fork_drops.2da: Module, then what dies - ResRef (a blueprint, trailing * allowed), Appearance (an appearance.2da row),
/// Race (a racialtypes.2da row), Tag (trailing * allowed); **** in a column means any, and a row with all four ****
/// is skipped. Item, Chance (percent, **** 100), Count (**** 1), NoSummons (1: not from summoned creatures, familiars,
/// companions or henchmen). The item is put on the body when the creature dies, once (local int OW_DROPS_DONE), and
/// drops as the body's other things do.
/// </summary>
public static class ForkStock
{
    public const string StoreTable = "fork_storestock", DropTable = "fork_drops";
    public const string StockedLocal = "OW_STOCKED", DroppedLocal = "OW_DROPS_DONE";

    static bool Like(string pattern, string value) =>
        pattern.Length == 0
        || (pattern.EndsWith('*') ? value.StartsWith(pattern[..^1], StringComparison.OrdinalIgnoreCase) : pattern.Equals(value, StringComparison.OrdinalIgnoreCase));

    static bool ThisModule(World w, string wanted) =>
        wanted.Length == 0 || wanted.Equals(w.Module.Tag, StringComparison.OrdinalIgnoreCase)
        || wanted.Equals(w.Module.Name.Resolve(w.Resources.Talk), StringComparison.OrdinalIgnoreCase);

    /// <summary>Stocks the store from <see cref="StoreTable"/>; what it already got is left alone.</summary>
    public static void Stock(World w, InventorySystem inventory, Store store)
    {
        var table = w.Resources.TwoDA(StoreTable);
        if (table.RowCount == 0) return;
        string done = store.Locals.Strings.GetValueOrDefault(StockedLocal) ?? "";
        for (int r = 0; r < table.RowCount; r++)
        {
            string blueprint = table.Get(r, "Item").ToLowerInvariant(), wanted = table.Get(r, "Store");
            if (blueprint.Length == 0 || done.Contains("|" + blueprint + "|") || !ThisModule(w, table.Get(r, "Module"))) continue;
            if (!Like(wanted, store.Tag) && !(wanted.Length > 0 && Like(wanted, store.ResRef))) continue;
            int count = table.GetInt(r, "Count", -1);
            if (count == 0) continue;
            done = (done.Length == 0 ? "|" : done) + blueprint + "|";
            store.Locals.Strings[StockedLocal] = done;
            for (int made = 0; made < Math.Max(1, count);)
            {
                var item = w.Items.FromBlueprint(blueprint);
                if (item == null) break;
                w.Register(item);
                int stack = count < 0 ? 1 : Math.Min(count - made, inventory.Rules.MaxStack(item.BaseItem));
                item.StackSize = Math.Max(1, stack);
                item.Infinite = count < 0;
                if (table.GetInt(r, "Price", -1) is >= 0 and var price) item.AddCost = price - (int)inventory.Rules.UnitValue(item, true);
                inventory.MoveTo(item, store, force: true);
                made += item.StackSize;
            }
        }
    }

    /// <summary>Puts what <see cref="DropTable"/> lists on a creature that has just died.</summary>
    public static void Drop(World w, Creature dead)
    {
        var table = w.Resources.TwoDA(DropTable);
        if (table.RowCount == 0 || dead.IsPC || dead.Locals.Ints.ContainsKey(DroppedLocal)) return;
        dead.Locals.Ints[DroppedLocal] = 1;
        var inventory = w.System<InventorySystem>();
        for (int r = 0; r < table.RowCount; r++)
        {
            string blueprint = table.Get(r, "Item"), resref = table.Get(r, "ResRef"), tag = table.Get(r, "Tag");
            int appearance = table.GetInt(r, "Appearance", -1), race = table.GetInt(r, "Race", -1);
            if (blueprint.Length == 0 || (resref.Length == 0 && tag.Length == 0 && appearance < 0 && race < 0)) continue;
            if (!ThisModule(w, table.Get(r, "Module")) || !Like(resref, dead.ResRef) || !Like(tag, dead.Tag)) continue;
            if ((appearance >= 0 && appearance != dead.AppearanceType) || (race >= 0 && race != dead.Race)) continue;
            if (table.GetInt(r, "NoSummons", 0) != 0 && dead.AssociateType != 0) continue;
            if (Random.Shared.Next(100) >= table.GetInt(r, "Chance", 100)) continue;
            inventory.CreateOn(blueprint, dead, Math.Max(1, table.GetInt(r, "Count", 1)), "");
        }
    }
}
