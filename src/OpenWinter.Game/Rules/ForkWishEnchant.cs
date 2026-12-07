using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 690, the wish that makes or improves a magic item (PHB 3.5 p.302): one go at the enchanting page with no feat, no
/// prerequisite spells, no gold and no days, for twice the experience the work would take and 5,000 more (never costing a
/// level). The item takes the wisher's caster level. A plain item may be conjured first; it goes again if the wish is not
/// used on it. The state is the creature int <see cref="Local"/> (the caster level); finishing the work or closing the page
/// ends it. Script OW_WishEnchant; client requests wish-conjure {baseItem} and wish-close. The rest is ItemEnchanting's.
/// </summary>
public static class ForkWishEnchant
{
    public const string Local = "OW_WISH_ENCHANT", BlankLocal = "OW_WISH_BLANK", PaidLocal = "OW_WISH_PAID";
    public const int Experience = 5000;

    /// <summary>The caster level of the wish the creature has open, 0 none.</summary>
    public static int Level(Creature c) => c.Locals.Ints.GetValueOrDefault(Local);

    /// <summary>Request 747: the experience the open wish asks over twice the work's; none when it was paid before (a scroll's, at its scribing).</summary>
    public static int Base(Creature c) => c.Locals.Ints.GetValueOrDefault(PaidLocal) != 0 ? 0 : Experience;

    /// <summary>Gives the creature the wish. <paramref name="casterLevel"/> 0 or less: that of the spell it is casting, else its own.</summary>
    public static void Open(World w, Creature c, int casterLevel)
    {
        if (casterLevel <= 0) casterLevel = c.LastSpell?.CasterLevel ?? 0;
        if (casterLevel <= 0) casterLevel = ItemEnchanting.MakerCasterLevel(w, c);
        End(w, c);
        c.Locals.Ints[Local] = Math.Max(1, casterLevel);
        c.Locals.Touch(Local);
    }

    /// <summary>Ends the wish; a conjured item that was not worked on goes with it (<paramref name="keep"/> stays).</summary>
    public static void End(World w, Creature c, Item? keep = null)
    {
        c.Locals.Ints.Remove(Local);
        c.Locals.Ints.Remove(PaidLocal);
        c.Locals.Touch(Local);
        keep?.Locals.Ints.Remove(BlankLocal);
        TakeBlanks(w, c, null);
    }

    static void TakeBlanks(World w, Creature c, Item? but)
    {
        foreach (var item in w.Inventory.AllItems(c).Where(i => i != but && i.Locals.Ints.GetValueOrDefault(BlankLocal) != 0).ToList())
            w.Destroy(item);
    }

    const int WornSlots = EquipSlot.Head | EquipSlot.Chest | EquipSlot.Boots | EquipSlot.Arms | EquipSlot.RightHand | EquipSlot.LeftHand
        | EquipSlot.Cloak | EquipSlot.LeftRing | EquipSlot.RightRing | EquipSlot.Neck | EquipSlot.Belt;

    static readonly ConditionalWeakTable<ResMan, SortedDictionary<int, (string ResRef, bool Bare)>> Catalog = new();

    /// <summary>The base items that can be conjured, each with a blueprint to take its looks from (<c>Bare</c>: it has no abilities of its own).</summary>
    public static IReadOnlyDictionary<int, (string ResRef, bool Bare)> Blanks(World w) => Catalog.GetValue(w.Resources, resources =>
    {
        var best = new SortedDictionary<int, (string, bool)>();
        var baseItems = resources.TwoDA("baseitems");
        var rules = new ItemRules(w);
        foreach (var key in resources.All(ResType.Uti).OrderBy(k => k.ResRef.StartsWith("nw_", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(k => k.ResRef, StringComparer.OrdinalIgnoreCase))
        {
            if (resources.ReadGff(key.ResRef, ResType.Uti) is not { } uti) continue;
            int baseItem = (int)uti.GetInt("BaseItem", -1);
            if (baseItem < 0 || baseItem >= baseItems.RowCount || uti.GetInt("Plot") != 0 || rules.MaxStack(baseItem) > 1) continue;
            bool bare = !uti.GetList("PropertiesList").Any();
            if (best.TryGetValue(baseItem, out var had) && (had.Item2 || !bare)) continue;
            var kind = ItemPricing.KindOf(w, baseItem);
            if (kind == ItemPricing.ItemKind.Ammo || (w.Inventory.Rules.EquipableSlots(baseItem) & WornSlots) == 0) continue;
            if (w.Items.FromBlueprint(key.ResRef) is not { } probe || ItemEnchanting.KindOf(w, probe) == null) continue;
            best[baseItem] = (key.ResRef, bare);
        }
        return best;
    });

    public static string BaseName(World w, int baseItem) =>
        int.TryParse(w.Resources.TwoDA("baseitems").Get(baseItem, "Name"), out int strref) && w.TlkStringOverridden(strref) is { Length: > 0 } s
            ? s : w.Resources.TwoDA("baseitems").Get(baseItem, "label");

    /// <summary>A plain item out of nothing, into the wisher's pack (one at a time); null when there is no wish or no such item.</summary>
    public static Item? Conjure(World w, Creature c, int baseItem)
    {
        if (Level(c) <= 0 || !Blanks(w).TryGetValue(baseItem, out var blank) || w.Items.FromBlueprint(blank.ResRef) is not { } made) return null;
        if (!blank.Bare)
        {
            made.Properties.Clear();
            made.Name = new LocString(BaseName(w, baseItem));
            made.Description = "";
            made.Reprice();
        }
        made.Identified = true;
        TakeBlanks(w, c, null);
        var item = w.Inventory.CreateOn(made, c, 1, "");
        if (item == null) return null;
        item.Locals.Ints[BlankLocal] = 1;
        return item;
    }
}
