using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Copying a magic item (PRC8 prc_craft "Clone Item"): the book has no copy rule; DMG 3.5 p.282 gives the cost of making an item,
/// and a copy is just making a second one. So the maker buys a new plain item of the same kind and enchants it with the same abilities
/// through K2's <see cref="ItemEnchanting"/> (gold, experience, days, prerequisite spells, feats as the book asks). The masterwork quality
/// is added by the enchanting itself; a special material (adamantine, mithral...) is not copied, it is its own purchase.
/// </summary>
public static class MundaneClone
{
    const int QualityProperty = ItemEnchanting.QualityProperty, MaterialProperty = ItemMaterials.IpMaterial;

    sealed class Box { public Dictionary<int, string>? Plain; }
    static readonly ConditionalWeakTable<ResMan, Box> Catalogs = new();

    /// <summary>The first plain (no property, not plot, not stackable) blueprint of a base item, "nw_" ones first; null when none.</summary>
    public static string? PlainResref(World w, int baseItem)
    {
        var box = Catalogs.GetOrCreateValue(w.Resources);
        if (box.Plain == null)
        {
            var found = new Dictionary<int, string>();
            var rules = new ItemRules(w);
            foreach (var key in w.Resources.All(ResType.Uti).OrderBy(k => k.ResRef.StartsWith("nw_", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(k => k.ResRef, StringComparer.OrdinalIgnoreCase))
            {
                if (w.Resources.ReadGff(key.ResRef, ResType.Uti) is not { } uti) continue;
                int b = (int)uti.GetInt("BaseItem", -1);
                if (b < 0 || found.ContainsKey(b) || uti.GetInt("Plot") != 0 || uti.GetList("PropertiesList").Any() || rules.MaxStack(b) > 1) continue;
                found[b] = key.ResRef;
            }
            box.Plain = found;
        }
        return box.Plain.GetValueOrDefault(baseItem);
    }

    /// <summary>The abilities a copy gets: the template's, without the masterwork quality and the special material (those come their own way).</summary>
    public static List<ItemProperty> Abilities(Item template) =>
        template.Properties.Where(p => p.Valid && p.Type != QualityProperty && p.Type != MaterialProperty)
            .Select(p => ItemEnchanting.Parse(ItemEnchanting.Wire(p))).OfType<ItemProperty>().ToList();

    /// <summary>The maker's items that can be copied: magic ones the book lets him enchant (weapon, armor, shield, ring, wondrous), not plot, with a plain blank to start from.</summary>
    public static IEnumerable<Item> Templates(World w, Creature maker) =>
        w.Inventory.AllItems(maker).Where(i => !i.Plot && ItemEnchanting.KindOf(w, i) != null && Abilities(i).Count > 0 && PlainResref(w, i.BaseItem) != null);

    public sealed record Quote(int PlainGold, ItemEnchanting.Plan Plan, List<string> Problems);

    /// <summary>The price of a copy: the plain item and the enchanting; the reasons it can't be made.</summary>
    public static Quote Evaluate(World w, Creature maker, Item template)
    {
        var why = new List<string>();
        if (w.Inventory.Owner(template) != maker) why.Add("The item has to be yours.");
        if (ForkCraftSwitches.Refusal(w, maker) is { } refused) why.Add(refused);
        var added = Abilities(template);
        if (PlainResref(w, template.BaseItem) is not { } resref || w.Items.FromBlueprint(resref) is not { } blank)
        {
            why.Add("This item can't be copied in this module.");
            return new Quote(0, new ItemEnchanting.Plan(null, 0, 0, default, 0, 0, [], [], []), why);
        }
        int plain = Math.Max(0, w.Inventory.Rules.GoldValue(blank));
        var plan = ItemEnchanting.Evaluate(w, maker, blank, added);
        // the blank isn't the maker's yet; "the item has to be yours" is for the real making
        why.AddRange(plan.Problems.Where(p => p != "The item has to be yours." && !p.StartsWith("You need ")));
        if (maker.Gold < plain + plan.Quote.Gold) why.Add($"You need {plain + plan.Quote.Gold} gold.");
        return new Quote(plain, plan, why);
    }

    /// <summary>Buys the plain item and starts enchanting it; the maker keeps his gold when the enchanting can't begin.</summary>
    public static bool Begin(World w, Creature maker, Item template)
    {
        var quote = Evaluate(w, maker, template);
        if (quote.Problems.Count > 0) { foreach (var m in quote.Problems) w.Output?.SendMessage(maker, m); return false; }
        var blank = w.Items.FromBlueprint(PlainResref(w, template.BaseItem)!);
        var item = blank == null ? null : w.Inventory.CreateOn(blank, maker, 1, "");
        if (item == null) return false;
        w.Inventory.ChangeGold(maker, -quote.PlainGold);
        if (!ItemEnchanting.Begin(w, maker, item, Abilities(template)))
        {
            w.Inventory.ChangeGold(maker, quote.PlainGold);
            w.Destroy(item);
            return false;
        }
        return true;
    }
}
