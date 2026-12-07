using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Remaking an armor, shield or weapon of a special material (DMG 3.5 pp.283-284, "特殊原料"; see 專案資料/k2_audit/製作規則-原書條文.md §3).
/// Mithral is <see cref="ItemMithral"/>'s (the engine's own marker). Adamantine, cold iron and alchemical silver become the item property
/// Material (itempropdef 85, iprp_material 1 / 5 / 14), which the engine already reads (damage reduction, hardness, sundering).
/// Only one special material counts on an item (R85), so an item that has one can't take another. The maker pays the book's surcharge in
/// gold; no experience, no days (mundane work). Adamantine counts as masterwork (R90) and gets the quality when it lacks it.
/// Tabletop rules only.
/// <list type="bullet">
/// <item>Adamantine (R91): light armor +5,000, medium +10,000, heavy +15,000, a metal weapon +3,000. The book prices no shield; none is made.</item>
/// <item>Cold iron (R95): a metal weapon only, twice its price (the surcharge is its base price), and +2,000 more when it is already magic.</item>
/// <item>Alchemical silver (R99, R100): a metal weapon only, light +20, one-handed +90, two-handed +180.</item>
/// </list>
/// </summary>
public static class ItemMaterials
{
    public const string Mithral = "mithral", Adamantine = "adamantine", ColdIron = "coldiron", Silver = "silver";
    public static readonly string[] All = [Mithral, Adamantine, ColdIron, Silver];

    // The four above have their own rules (and the engine's markers); the other rows of fork_material.2da (W, K) are made through the table.
    static readonly string[] Own = ["mithral", "adamantine", "cold_iron", "alchemical_silver"];

    /// <summary>The materials of fork_material.2da beyond the four above that an armor, shield or weapon may be made of: (label, name).</summary>
    public static List<(string Key, string Name)> TableMaterials(World w)
    {
        var list = new List<(string, string)>();
        if (ForkMaterial.Sheet(w) is not { } t) return list;
        for (int r = 0; r < t.RowCount; r++)
        {
            string label = t.Get(r, "Label").Trim();
            if (label.Length == 0 || Own.Contains(label, StringComparer.OrdinalIgnoreCase)) continue;
            if (t.Get(r, "Armor").Trim() != "1" && t.Get(r, "Weap").Trim() != "1") continue;
            list.Add((label, t.Get(r, "Name").Trim()));
        }
        return list;
    }

    /// <summary>Whether the key is one of the four or a table material.</summary>
    public static bool Known(World w, string key) => All.Contains(key) || TableMaterials(w).Any(m => m.Key == key);

    static bool IsTable(string material) => !All.Contains(material);

    /// <summary>The row of the table for a label (-1: none).</summary>
    static int TableRow(World w, string label)
    {
        var t = ForkMaterial.Sheet(w);
        if (t == null) return -1;
        for (int r = 0; r < t.RowCount; r++) if (t.Get(r, "Label").Trim() == label) return r;
        return -1;
    }

    // What each material's own book lets be made of it (the table's Note). Armour is told apart by its base AC, the only thing an NWN armor says
    // of its kind: 1 padded, 2 leather, 3 studded or hide, 4 chain shirt or scale, 5 chainmail or breastplate, 6 splint or banded, 7 half plate, 8 full plate.
    const int MetalArmorFrom = 3;
    enum Weapons { Metal, NotMetal, Any, Bow, MetalMelee, MetalEdge, Edge }

    static readonly Dictionary<string, (int[] Armor, bool Shield)> ArmorOf = new()
    {
        ["leafweave"] = ([1, 2, 3], false), ["shadowsilk"] = ([1, 2, 3], false), ["thistledown"] = ([1], false),
        ["ysgardian_heartwire"] = ([4, 5, 6, 7, 8], false), ["bronzewood"] = ([5, 6, 7, 8], false), ["chitin"] = ([5, 7, 8], true),
        ["dragoncraft_armor"] = ([2, 4, 7, 8], true), ["duskwood"] = ([5], false), ["wildwood"] = ([4, 5, 6, 7, 8], false),
        ["darkwood"] = ([], true), ["livewood"] = ([], true),                      // wooden: no NWN armor is, a shield may be
        ["coldwood"] = ([3, 4, 5, 6, 7, 8], true), ["bluewood"] = ([3, 4, 5, 6, 7, 8], true),   // grown to stand in for metal
    };

    static readonly Dictionary<string, Weapons> WeaponOf = new()
    {
        ["darkwood"] = Weapons.NotMetal, ["livewood"] = Weapons.NotMetal, ["densewood"] = Weapons.NotMetal,
        ["coldwood"] = Weapons.Metal, ["bluewood"] = Weapons.Metal, ["duskwood"] = Weapons.Metal,
        ["serren"] = Weapons.Bow, ["thinaun"] = Weapons.MetalMelee, ["pandemonic_silver"] = Weapons.MetalEdge, ["dragonfang"] = Weapons.Edge,
        ["bone"] = Weapons.Any, ["stone"] = Weapons.Any, ["shapesand"] = Weapons.Any,
    };

    /// <summary>Whether the material can be made into this item; one with no rule of its own goes by metal against not metal.</summary>
    static bool Suits(World w, Item item, string material, ItemPricing.ItemKind kind, bool notMetalMaterial)
    {
        if (kind == ItemPricing.ItemKind.Weapon)
        {
            bool metal = MetalWeapon(w, item);
            var baseItems = w.Resources.TwoDA("baseitems");
            bool edge = baseItems.GetInt(item.BaseItem, "WeaponType", 0) is 1 or 3 or 4;   // piercing or slashing
            bool ranged = baseItems.Get(item.BaseItem, "RangedWeapon") is { Length: > 0 } r && r != "****";
            string label = baseItems.Get(item.BaseItem, "label").ToLowerInvariant();
            return WeaponOf.GetValueOrDefault(material, notMetalMaterial ? Weapons.NotMetal : Weapons.Metal) switch
            {
                Weapons.Metal => metal,
                Weapons.NotMetal => !metal,
                Weapons.Bow => label.Contains("bow") && !label.Contains("cross"),
                Weapons.MetalMelee => metal && !ranged,
                Weapons.MetalEdge => metal && edge,
                Weapons.Edge => edge,
                _ => true,
            };
        }
        if (ArmorOf.TryGetValue(material, out var rule))
            return kind == ItemPricing.ItemKind.Shield ? rule.Shield : rule.Armor.Contains(CreatureRules.ArmourItemAC(w, item));
        if (kind == ItemPricing.ItemKind.Shield) return true;
        return CreatureRules.ArmourItemAC(w, item) >= (notMetalMaterial ? 1 : MetalArmorFrom);
    }

    /// <summary>Sentira is worked only by a psionic creature, and the work takes a power point (its entry's note).</summary>
    const string Sentira = "sentira";

    /// <summary>The surcharge of a table material: the item's price with the material, less without it, as the engine prices it (the table's own columns).</summary>
    static int TableGold(World w, Item item, string material)
    {
        int row = TableRow(w, material);
        var t = ForkMaterial.Sheet(w);
        if (row < 0 || t == null || w.ClassicRules || item.StackSize > 1 || ForkMithral.Is(w, item) || MaterialOf(item) != 0
            || ForkMaterial.Row(w, item) != ForkMaterial.Unknown || item.Locals.Ints.GetValueOrDefault(Combat.ForkSunder.RuinedLocal) != 0) return -1;
        var kind = ItemPricing.KindOf(w, item.BaseItem);
        bool armor = kind is ItemPricing.ItemKind.Armor or ItemPricing.ItemKind.Shield;
        if (!(armor ? t.Get(row, "Armor").Trim() == "1" : kind == ItemPricing.ItemKind.Weapon && t.Get(row, "Weap").Trim() == "1")) return -1;
        if (!Suits(w, item, material, kind, notMetalMaterial: t.Get(row, "Druid").Trim() == "1")) return -1;
        int before = w.Inventory.Rules.GoldValue(item);
        item.Locals.Strings[ForkMaterial.MaterialLocal] = material;
        try { return Math.Max(0, w.Inventory.Rules.GoldValue(item) - before); }
        finally { item.Locals.Strings.Remove(ForkMaterial.MaterialLocal); }
    }

    public const int IpMaterial = 85, AdamantineRow = 1, ColdIronRow = 5, AlchemicalSilverRow = 14;
    public const int AdamantineLight = 5000, AdamantineMedium = 10000, AdamantineHeavy = 15000, AdamantineWeapon = 3000, ColdIronMagic = 2000;
    public const int SilverLight = 20, SilverOneHanded = 90, SilverTwoHanded = 180;

    static readonly string[] NotMetal = ["club", "staff", "bow", "sling", "whip", "unarmed", "glove", "bracer", "dart", "shuriken"];

    // iprp_material rows that are a special material by the book (adamantine, cold iron, mithral, silver, alchemical silver);
    // plain iron and steel are what a weapon is anyway.
    static readonly int[] SpecialRows = [1, 5, 11, 13, 14];

    /// <summary>The special material the item already is (iprp_material row; 0: none). Mithral is <see cref="ForkMithral.Is"/>.</summary>
    public static int MaterialOf(Item item)
    {
        int row = Combat.ForkSunder.Material(item);
        return SpecialRows.Contains(row) ? row : 0;
    }

    static bool MetalWeapon(World w, Item item)
    {
        if (ItemPricing.KindOf(w, item.BaseItem) != ItemPricing.ItemKind.Weapon) return false;
        string label = w.Resources.TwoDA("baseitems").Get(item.BaseItem, "label").ToLowerInvariant();
        return !NotMetal.Any(label.Contains);
    }

    /// <summary>The surcharge for making this item of that material, or -1 when it can't be.</summary>
    public static int Gold(World w, Item item, string material)
    {
        if (material == Mithral) return ItemMithral.Gold(w, item);
        if (IsTable(material)) return TableGold(w, item, material);
        if (w.ClassicRules || item.StackSize > 1 || ForkMithral.Is(w, item) || MaterialOf(item) != 0
            || item.Locals.Ints.GetValueOrDefault(Combat.ForkSunder.RuinedLocal) != 0) return -1;
        var kind = ItemPricing.KindOf(w, item.BaseItem);
        switch (material)
        {
            case Adamantine:
                if (kind == ItemPricing.ItemKind.Armor)
                {
                    int ac = CreatureRules.ArmourItemAC(w, item);
                    return ac < MetalArmorFrom ? -1 : ac <= 3 ? AdamantineLight : ac <= 5 ? AdamantineMedium : AdamantineHeavy;
                }
                return MetalWeapon(w, item) ? AdamantineWeapon : -1;
            case ColdIron:
                if (!MetalWeapon(w, item)) return -1;
                int basePrice = Math.Max(1, w.Resources.TwoDA("baseitems").GetInt(item.BaseItem, "BaseCost", 0));
                bool magic = ItemPricing.PropertyPrice(w, item.BaseItem, item.Properties.Where(p => p.Valid)) > 0;
                return basePrice + (magic ? ColdIronMagic : 0);
            case Silver:
                if (!MetalWeapon(w, item)) return -1;
                int size = new ItemRules(w).WeaponSize(item.BaseItem);   // against a medium wielder: small light, medium one-handed, large two-handed
                return size <= 2 ? SilverLight : size == 3 ? SilverOneHanded : SilverTwoHanded;
            default:
                return -1;
        }
    }

    /// <summary>Why it can't be made of that material ("": it can; null: not an armor, shield or weapon, so the page doesn't list it).</summary>
    public static string? Reason(World w, Item item, string material)
    {
        if (material == Mithral) return ItemMithral.Reason(w, item);
        var kind = ItemPricing.KindOf(w, item.BaseItem);
        if (kind is not (ItemPricing.ItemKind.Armor or ItemPricing.ItemKind.Shield or ItemPricing.ItemKind.Weapon)) return null;
        if (w.ClassicRules) return "Tabletop rules only";
        if (item.StackSize > 1) return "A stack can't be remade";
        if (ForkMithral.Is(w, item) || MaterialOf(item) != 0 || ForkMaterial.Row(w, item) != ForkMaterial.Unknown) return "Already of a special material";
        if (item.Locals.Ints.GetValueOrDefault(Combat.ForkSunder.RuinedLocal) != 0) return "Ruined";
        if (ForkItemLock.Locked(item)) return "Being worked on";
        if (Gold(w, item, material) >= 0) return "";
        return IsTable(material) ? "The material doesn't suit this item" : material == Adamantine ? "Not metal armor or a metal weapon" : "Only a metal weapon";
    }

    /// <summary>
    /// Why the maker can't work the material into the item, "" when she can: the Craft DC of the item and what the material adds to it,
    /// reached taking 10 (the weeks of rolled checks are the mundane crafting's); bluewood also asks 10 ranks of Craft (alchemy).
    /// Tabletop rules; a module without the skill asks nothing.
    /// </summary>
    public static string CraftProblem(World w, Creature maker, Item item, string material)
    {
        if (w.ClassicRules) return "";
        var table = w.Resources.TwoDA("skills");
        if (material == "bluewood" && table.Find("Label", "CraftAlchemy") is >= 0 and var alchemy && CreatureRules.SkillRankBase(maker, alchemy) < 10)
            return "Bluewood is worked with 10 ranks of Craft (alchemy).";
        if (MundaneCraft.Describe(w, item) is not { } o || o.Skill < 0 || o.Skill >= table.RowCount || table.Get(o.Skill, "Label").Length == 0) return "";
        int dc = o.Dc + MundaneCraft.MaterialDcAdd(w, material, o);
        var skills = w.System<Skills.SkillSystem>();
        return skills.CanUse(maker, o.Skill) && 10 + skills.Bonus(maker, o.Skill) >= dc ? "" : $"Working it takes a Craft check of {dc}: you can't reach it taking 10.";
    }

    public static List<string> Problems(World w, Creature maker, Item item, string material)
    {
        if (material == Mithral)
        {
            var mithral = ItemMithral.Problems(w, maker, item);
            if (mithral.Count == 0 && CraftProblem(w, maker, item, material) is { Length: > 0 } craft) mithral.Add(craft);
            return mithral;
        }
        var why = new List<string>();
        if (w.Inventory.Owner(item) != maker) why.Add("The item has to be yours.");
        int gold = Gold(w, item, material);
        if (gold < 0) { why.Add("This item can't be made of that material."); return why; }
        if (ForkItemLock.Locked(item)) why.Add("That item is already being worked on.");
        if (maker.Gold < gold) why.Add($"You need {gold} gold.");
        if (material == Sentira && ForkPsionics.PointsLeft(w, maker) < 1) why.Add($"You need {1} power points today.");
        if (CraftProblem(w, maker, item, material) is { Length: > 0 } skill) why.Add(skill);
        return why;
    }

    /// <summary>Remakes the item of the material if nothing stands in the way; tells the maker either way.</summary>
    public static bool Make(World w, Creature maker, Item item, string material, bool rolled = false)
    {
        if (material == Mithral)
        {
            // rolled: the mundane work made its Craft checks already
            if (!rolled && CraftProblem(w, maker, item, material) is { Length: > 0 } craft) { w.Output?.SendMessage(maker, craft); return false; }
            return ItemMithral.Make(w, maker, item);
        }
        var why = Problems(w, maker, item, material);
        if (why.Count > 0) { foreach (var m in why) w.Output?.SendMessage(maker, m); return false; }
        int gold = Gold(w, item, material);
        if (material == Sentira) ForkPsionics.Spend(w, maker, 1);
        w.Inventory.ChangeGold(maker, -gold);
        ApplyMaterial(w, item, material);
        w.Output?.SendMessage(maker, $"Item created: {gold} gold, 0 experience.");
        return true;
    }

    /// <summary>
    /// Remakes the item of the material with no charge, no ownership check and no message (the caller has taken the money and checked
    /// <see cref="Reason"/>). False: nothing done (mithral goes through <see cref="ItemMithral"/>, or the item doesn't suit the material).
    /// </summary>
    public static bool Apply(World w, Item item, string material)
    {
        if (material == Mithral || Gold(w, item, material) < 0) return false;
        ApplyMaterial(w, item, material);
        return true;
    }

    static void ApplyMaterial(World w, Item item, string material)
    {
        if (IsTable(material))
        {
            item.Locals.Strings[ForkMaterial.MaterialLocal] = material;
            item.Locals.Touch(ForkMaterial.MaterialLocal);
            return;
        }
        int row = material switch { Adamantine => AdamantineRow, ColdIron => ColdIronRow, _ => AlchemicalSilverRow };
        int costTable = w.Resources.TwoDA("itempropdef").GetInt(IpMaterial, "CostTableResRef", 0);
        item.Properties.Add(new ItemProperty
        {
            Type = IpMaterial, SubType = 0, CostTable = costTable, CostTableValue = row, Param1 = ItemPropertyRules.NoParam,
            DurationType = ItemRules.DurationPermanent, OnItem = true,
        });
        if (material == Adamantine && ItemEnchanting.NeedsMasterwork(w, item)) ItemEnchanting.Apply(w, item, [], ItemEnchanting.MasterworkRow(w), 0);
    }

    // ------------------------------------------------------------------ a new item of the material

    sealed class CatalogBox { public Dictionary<int, string>? Plain; }
    static readonly ConditionalWeakTable<ResMan, CatalogBox> Catalogs = new();

    // the rod and staff bases hold only magic items (PRC8 gives them blank "crafted rod / staff" blueprints): nothing to smith
    const int MagicRod = 44, MagicStaff = 45;

    /// <summary>
    /// One plain blueprint for each armor, shield and weapon base item: the first (by resref, stock "nw_" ones before others) with no item properties,
    /// not plot, not a stack. This is what the page's "make a new one" list offers; read from the resources once.
    /// </summary>
    public static IReadOnlyDictionary<int, string> PlainBlueprints(World w)
    {
        var box = Catalogs.GetOrCreateValue(w.Resources);
        if (box.Plain != null) return box.Plain;
        var best = new Dictionary<int, string>();
        var rules = new ItemRules(w);
        var baseItems = w.Resources.TwoDA("baseitems");
        foreach (var key in w.Resources.All(ResType.Uti).OrderBy(k => k.ResRef.StartsWith("nw_", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(k => k.ResRef, StringComparer.OrdinalIgnoreCase))
        {
            if (w.Resources.ReadGff(key.ResRef, ResType.Uti) is not { } uti) continue;
            int baseItem = (int)uti.GetInt("BaseItem", -1);
            if (best.ContainsKey(baseItem) || baseItem is MagicRod or MagicStaff || baseItem < 0 || baseItem >= baseItems.RowCount || rules.MaxStack(baseItem) > 1 || uti.GetInt("Plot") != 0 || uti.GetList("PropertiesList").Any()) continue;
            if (ItemPricing.KindOf(w, baseItem) is not (ItemPricing.ItemKind.Armor or ItemPricing.ItemKind.Shield or ItemPricing.ItemKind.Weapon)) continue;
            best[baseItem] = key.ResRef;
        }
        return box.Plain = best;
    }

    /// <summary>A new plain item of that base item, not in the world yet (null: no blueprint).</summary>
    public static Item? PlainItem(World w, int baseItem) =>
        PlainBlueprints(w).TryGetValue(baseItem, out var resref) ? w.Items.FromBlueprint(resref) : null;

    /// <summary>What a new item costs: the plain item's own price plus the material's surcharge (-1: it can't be made of that material).</summary>
    public static int NewGold(World w, Item plain, string material)
    {
        int extra = Gold(w, plain, material);
        return extra < 0 ? -1 : Math.Max(0, w.Inventory.Rules.GoldValue(plain)) + extra;
    }

    /// <summary>Buys a new plain item of the base item and has it made of the material; tells the maker either way. The maker keeps the gold if it fails.</summary>
    public static bool MakeNew(World w, Creature maker, int baseItem, string material)
    {
        if (PlainItem(w, baseItem) is not { } plain) { w.Output?.SendMessage(maker, "This item can't be made of that material."); return false; }
        if (Reason(w, plain, material) is not "") { w.Output?.SendMessage(maker, "This item can't be made of that material."); return false; }
        int total = NewGold(w, plain, material), price = total - Gold(w, plain, material);
        if (maker.Gold < total) { w.Output?.SendMessage(maker, $"You need {total} gold."); return false; }
        var item = w.Inventory.CreateOn(plain, maker, 1, "");
        if (item == null) return false;
        if (!Make(w, maker, item, material)) { w.Destroy(item); return false; }
        w.Inventory.ChangeGold(maker, -price);
        return true;
    }
}
