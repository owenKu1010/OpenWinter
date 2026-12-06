using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Making an item of mithral (wish W013, request 419; the 3.5 book): an armor, shield or metal weapon the maker owns is
/// remade of mithral. The price rises by the book's amount (light armor 1,000, medium 4,000, heavy 9,000, shield 1,000,
/// any other item 500 per pound) and the maker pays all of it (the material); mithral counts as masterwork, so a weapon or
/// armor that isn't gets the masterwork quality at no further charge. It takes no experience and no days (it is mundane
/// work, not enchanting). What mithral does is the engine's (<see cref="ForkMithral"/>): the item gets its integer
/// <see cref="ForkMithral.Local"/> = 1. Tabletop rules only. See 設計-W005-打造.md.
/// </summary>
public static class ItemMithral
{
    public const int Light = 1000, Medium = 4000, Heavy = 9000, ShieldGold = 1000, PerPound = 500;

    // Mostly not metal: wood, string and leather (mithral can't replace them). The label of baseitems.2da decides.
    static readonly string[] NotMetal = ["club", "staff", "bow", "sling", "whip", "unarmed", "glove", "bracer"];

    /// <summary>The surcharge for making this item of mithral, or -1 when it can't be (not armor, shield or metal weapon; already mithral).</summary>
    public static int Gold(World w, Item item)
    {
        if (w.ClassicRules || item.StackSize > 1 || ForkMithral.Is(w, item) || ItemMaterials.MaterialOf(item) != 0 || item.Locals.Ints.GetValueOrDefault(Combat.ForkSunder.RuinedLocal) != 0) return -1;
        switch (ItemPricing.KindOf(w, item.BaseItem))
        {
            case ItemPricing.ItemKind.Armor:
                int ac = CreatureRules.ArmourItemAC(w, item);
                return ac <= 0 ? -1 : ac <= 3 ? Light : ac <= 5 ? Medium : Heavy;
            case ItemPricing.ItemKind.Shield:
                return ShieldGold;
            case ItemPricing.ItemKind.Weapon:
                var t = w.Resources.TwoDA("baseitems");
                string label = t.Get(item.BaseItem, "label").ToLowerInvariant();
                if (NotMetal.Any(label.Contains)) return -1;
                int tenths = t.GetInt(item.BaseItem, "TenthLBS", 0);
                return Math.Max(PerPound / 2, tenths * PerPound / 10);
            default:
                return -1;
        }
    }

    /// <summary>Why an armor, shield or weapon can't be made of mithral ("": it can; null: it isn't one of those, so the page doesn't list it).</summary>
    public static string? Reason(World w, Item item)
    {
        var kind = ItemPricing.KindOf(w, item.BaseItem);
        if (kind is not (ItemPricing.ItemKind.Armor or ItemPricing.ItemKind.Shield or ItemPricing.ItemKind.Weapon)) return null;
        if (w.ClassicRules) return "Tabletop rules only";
        if (item.StackSize > 1) return "A stack can't be remade";
        if (ForkMithral.Is(w, item) || ItemMaterials.MaterialOf(item) != 0) return "Already of a special material";
        if (item.Locals.Ints.GetValueOrDefault(Combat.ForkSunder.RuinedLocal) != 0) return "Ruined";
        if (ForkItemLock.Locked(item)) return "Being worked on";
        return Gold(w, item) < 0 ? "Not metal or no armor value" : "";
    }

    public static List<string> Problems(World w, Creature maker, Item item)
    {
        var why = new List<string>();
        int gold = Gold(w, item);
        if (w.Inventory.Owner(item) != maker) why.Add("The item has to be yours.");
        if (gold < 0) { why.Add("This item can't be made of mithral."); return why; }
        if (ForkItemLock.Locked(item)) why.Add("That item is already being worked on.");
        if (maker.Gold < gold) why.Add($"You need {gold} gold.");
        return why;
    }

    /// <summary>Remakes the item of mithral if nothing stands in the way; tells the maker either way.</summary>
    public static bool Make(World w, Creature maker, Item item)
    {
        var why = Problems(w, maker, item);
        if (why.Count > 0) { foreach (var m in why) w.Output?.SendMessage(maker, m); return false; }
        int gold = Gold(w, item);
        w.Inventory.ChangeGold(maker, -gold);
        item.Locals.Ints[ForkMithral.Local] = 1;
        item.Locals.Touch(ForkMithral.Local);
        if (ItemEnchanting.NeedsMasterwork(w, item)) ItemEnchanting.Apply(w, item, [], ItemEnchanting.MasterworkRow(w), 0);
        w.Output?.SendMessage(maker, $"Item created: {gold} gold, 0 experience.");
        return true;
    }
}
