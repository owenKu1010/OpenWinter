using System.Globalization;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Dragoncraft items (Draconomicon, "龙类手工艺品" p.116, and the feat Dragoncrafter p.105; request 584), made through the ordinary item window (U line).
/// The book: besides the item (and its masterwork part for a weapon, shield or armor) the maker "makes" a dragoncraft component, Craft DC 25, whose price
/// depends on the item; the full price is the item's + the masterwork part's + the component's; the dragon part is in the component's price (about a third of
/// it), so a maker who brings the part himself pays a third less of it. Only a character with the feat may make them (prerequisite: Knowledge (arcana) 2 ranks,
/// the feat's own). Not magic: the abilities (energy resistance 5, the fang's energy damage…) are the engine's job, asked of J (接口需求.md, "待接口").
/// Data: <c>fork_dragoncraft.2da</c> (Label Name Part Skill Price Dc Kind Note; K2's draft in 專案資料/k2_audit) and <c>fork_dragonpart.2da</c> (J4: the part blueprints).
/// This first stage offers the weapon, shield, armor and bow entries on the items the window already lists; the blood elixir and the hide mantle need blueprints
/// of their own (待 Q／K2) and aren't offered yet.
/// </summary>
public static class MundaneDragoncraft
{
    public const string Table = "fork_dragoncraft", FeatLabel = "ZH_Dragoncrafter";
    public const string ArmorMaterial = "dragoncraft_armor", FangMaterial = "dragonfang";

    public sealed record Entry(string Label, string Name, string Part, int Price, int Dc, string Kind, string Note);

    public static IReadOnlyList<Entry> Entries(World w)
    {
        var list = new List<Entry>();
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            string label = t.Get(r, "Label").Trim();
            if (label.Length == 0) continue;
            list.Add(new Entry(label, t.Get(r, "Name").Trim(), t.Get(r, "Part").Trim().ToLowerInvariant(), t.GetInt(r, "Price", 0), t.GetInt(r, "Dc", 25),
                t.Get(r, "Kind").Trim().ToLowerInvariant(), t.Get(r, "Note").Trim()));
        }
        return list;
    }

    public static Entry? Find(World w, string label) => label.Length == 0 ? null : Entries(w).FirstOrDefault(e => e.Label == label);

    /// <summary>The feat row (-1: the game has none yet, so nobody can make dragoncraft).</summary>
    public static int FeatRow(World w) => w.Resources.TwoDA("feat").Find("LABEL", FeatLabel);

    public static bool HasFeat(World w, Creature maker) => FeatRow(w) is >= 0 and var f && CreatureRules.HasFeat(w, maker, f);

    /// <summary>The entries this plain item can be made as: armor by its weight class, shields (not tower), melee piercing or slashing weapons, long and short bows.</summary>
    public static List<Entry> Eligible(World w, MundaneCraft.Option o)
    {
        var result = new List<Entry>();
        if (o.Part is not (MundaneCraft.Part.Armor or MundaneCraft.Part.Shield or MundaneCraft.Part.Weapon)) return result;
        var bi = w.Resources.TwoDA("baseitems");
        foreach (var e in Entries(w))
        {
            bool fits = false;
            switch (e.Kind)
            {
                case "armor":
                    if (o.Part != MundaneCraft.Part.Armor || ItemMaterials.PlainItem(w, o.BaseItem) is not { } armor) break;
                    int ac = CreatureRules.ArmourItemAC(w, armor);
                    fits = e.Label.EndsWith("light") ? ac is >= 1 and <= 3 : e.Label.EndsWith("medium") ? ac is >= 4 and <= 5 : e.Label.EndsWith("heavy") && ac >= 6;
                    break;
                case "shield":
                    fits = o.Part == MundaneCraft.Part.Shield && o.BaseItem != TowerShield;
                    break;
                case "weapon" when e.Part == "bone":
                    fits = o.Part == MundaneCraft.Part.Weapon && o.BaseItem is MundaneCraft.Longbow or MundaneCraft.Shortbow;
                    break;
                case "weapon":
                    fits = o.Part == MundaneCraft.Part.Weapon && !w.Inventory.Rules.IsRangedWeapon(o.BaseItem) && bi.GetInt(o.BaseItem, "WeaponType", 0) is 1 or 3 or 4;
                    break;
            }
            if (fits) result.Add(e);
        }
        return result;
    }

    public const int TowerShield = 57;

    /// <summary>The material label (fork_material) the made item carries; "" for none.</summary>
    public static string MaterialOf(Entry e) => e.Kind is "armor" or "shield" ? ArmorMaterial : e.Part == "fang" ? FangMaterial : "";

    /// <summary>Does the entry's made item take a masterwork part (the book: fang weapon, armor and shield are masterwork versions).</summary>
    public static bool Masterwork(Entry e) => e.Kind is "armor" or "shield" || e.Part == "fang";

    static readonly Dictionary<string, string[]> PartWords = new()
    {
        ["blood"] = ["blood"], ["bone"] = ["bone"], ["hide"] = ["hide", "skin", "scale"], ["fang"] = ["fang", "tooth", "claw"],
    };

    /// <summary>A part the maker carries that serves this entry (a fork_dragonpart blueprint whose label names the kind of part); null: none.</summary>
    public static Item? PartOf(World w, Creature maker, Entry e)
    {
        var t = w.Resources.TwoDA(ForkDragonParts.Table);
        if (t.RowCount == 0 || !PartWords.TryGetValue(e.Part, out var words)) return null;
        var resrefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int r = 0; r < t.RowCount; r++)
        {
            string label = t.Get(r, "Label"), resref = t.Get(r, "ResRef").Trim();
            if (resref.Length > 0 && resref != "****" && words.Any(x => label.Contains(x, StringComparison.OrdinalIgnoreCase))) resrefs.Add(resref);
        }
        return w.Inventory.AllItems(maker).FirstOrDefault(i => resrefs.Contains(i.ResRef));
    }

    /// <summary>The component's price in gold: the entry's, a third less when the maker brings the part (the part is about a third of it).</summary>
    public static int ComponentGold(Entry e, bool ownPart) => ownPart ? e.Price - e.Price / 3 : e.Price;

    /// <summary>Marks the made item: its dragon material, and the part's energy and kind (what dragonhide immunity and the fang's damage read).</summary>
    public static void Mark(World w, Item item, Entry e, string energy, string kind)
    {
        if (MaterialOf(e) is { Length: > 0 } m)
        {
            item.Locals.Strings[ForkMaterial.MaterialLocal] = m;
            item.Locals.Touch(ForkMaterial.MaterialLocal);
        }
        if (energy.Length > 0) { item.Locals.Strings[ForkDragonParts.EnergyLocal] = energy; item.Locals.Touch(ForkDragonParts.EnergyLocal); }
        if (kind.Length > 0) { item.Locals.Strings[ForkDragonParts.KindLocal] = kind; item.Locals.Touch(ForkDragonParts.KindLocal); }
        item.Locals.Strings["OW_DRAGONCRAFT"] = e.Label;
        item.Locals.Touch("OW_DRAGONCRAFT");
        w.MarkChanged(item);
    }

    public static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);
}
