using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Inventory;

/// <summary>
/// Request 360: an item being worked on (enchanting, crafting) is locked. The item's local int <see cref="Local"/> = 1
/// refuses equipping, selling, using (activating a property, casting from it), dropping, and any move to another owner
/// (trade, store, taking from or putting into a chest). <see cref="Set"/> also takes it off when it is worn. The local is
/// saved with the item; the crafting script sets it and clears it when the work is done or cancelled. Both rule sets alike.
/// </summary>
public static class ForkItemLock
{
    public const string Local = "OW_LOCKED";

    public static bool Locked(Item item) => item.Locals.Ints.GetValueOrDefault(Local) != 0 || InFlight(item);

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Item, object> Flying = new();

    /// <summary>A returning weapon thrown and on its way back (request 143): kept in the pack and locked until it returns. Not saved: a game saved meanwhile finds it in the pack.</summary>
    public static bool InFlight(Item item) => Flying.TryGetValue(item, out _);

    /// <summary>Sets or ends the flight of a returning weapon.</summary>
    public static void SetInFlight(Item item, bool flying)
    {
        if (flying) Flying.AddOrUpdate(item, Flying);
        else Flying.Remove(item);
    }

    /// <summary>Locks (taking the item off its wearer first) or unlocks it.</summary>
    public static void Set(World w, Item item, bool locked)
    {
        if (!locked)
        {
            if (item.Locals.Ints.Remove(Local)) item.Locals.Touch(Local);
            return;
        }
        if (w.Inventory.Owner(item) is Creature c && InventorySystem.SlotOf(c, item) >= 0) w.Inventory.Unequip(c, item, force: true);
        item.Locals.Ints[Local] = 1;
        item.Locals.Touch(Local);
    }
}
