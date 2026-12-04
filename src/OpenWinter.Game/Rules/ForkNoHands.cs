using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A creature without hands (a fork addition; MM p.26 beholder: it can't wield weapons or use ordinary items; both rules).
/// racialtypes.2da ForkNoHands 1 (the row a race laid over it gives, like the other racial traits), or the creature's own
/// local OW_NO_HANDS (1 none, -1 hands whatever the race). It can't fill the slots that need hands or a body to wear them on:
/// head, armour, gloves, both hands, cloak and rings (neck, belt, boots and the creature weapon slots stay open), and it can't
/// use an item it isn't wearing in an open slot (potions, wands, rods, kits) except a scroll, which it only has to read.
/// <see cref="HandItem"/> is the hook for the eye tyrant mage's arcane hand (LoM p.42; spellcasting's line, not here): an
/// item it lets through may be held and used.
/// </summary>
public static class ForkNoHands
{
    public const string Local = "OW_NO_HANDS", Column = "ForkNoHands";
    public const int LockedSlots = EquipSlot.Head | EquipSlot.Chest | EquipSlot.Arms | EquipSlot.RightHand | EquipSlot.LeftHand
        | EquipSlot.Cloak | EquipSlot.LeftRing | EquipSlot.RightRing;
    const int SpellScroll = Inventory.ItemRules.SpellScrollBaseItem;

    /// <summary>Whether something else lets the handless creature hold and use this item (the eye tyrant mage's arcane hands, <see cref="ForkBeholder.HandsMayUse"/> by default, request 187).</summary>
    public static readonly Func<World, Creature, Item, bool> DefaultHandItem = ForkBeholder.HandsMayUse;
    public static Func<World, Creature, Item, bool> HandItem = DefaultHandItem;

    public static bool Has(World w, Creature c) => c.Locals.Ints.GetValueOrDefault(Local) is not 0 and var own
        ? own > 0
        : w.Resources.TwoDA("racialtypes").GetInt(ForkRaceOverlay.TraitRace(c), Column, 0) == 1;

    /// <summary>Whether the creature may put the item in this slot (0-17).</summary>
    public static bool MayEquip(World w, Creature c, Item item, int slot) =>
        (EquipSlot.Bit(slot) & LockedSlots) == 0 || !Has(w, c) || HandItem(w, c, item);

    /// <summary>Whether the creature may use (activate) the item.</summary>
    public static bool MayUse(World w, Creature c, Item item)
    {
        if (!Has(w, c) || item.BaseItem == SpellScroll || HandItem(w, c, item)) return true;
        int slot = Inventory.InventorySystem.SlotOf(c, item);
        return slot >= 0 && (EquipSlot.Bit(slot) & LockedSlots) == 0;
    }
}
