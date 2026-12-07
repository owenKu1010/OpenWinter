using System.Globalization;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Making an ordinary (non-magic) weapon, armor or shield with the Craft skill (U line; replaces PRC8's prc_craft "normal" items).
/// Rules: PHB 3.5 "Craft" (skill description) as collected in 專案資料/k2_audit/製作規則-原書條文.md R79-R84, special materials R85-R108.
/// <list type="bullet">
/// <item>Price in silver (1 gp = 10 sp). The raw materials cost a third of the price (paid when the work begins).</item>
/// <item>Once a week a Craft check; if it meets the DC the progress adds (check result x DC) silver; done when it reaches the price.
/// Missing the DC by 1-4 makes no progress; by 5 or more it also ruins half the raw materials (paid again).</item>
/// <item>The maker may raise the DC by 10 to finish sooner (the multiplier grows with the DC).</item>
/// <item>A masterwork weapon or armor is a second component of 300 gp (weapon) or 150 gp (armor or shield), DC 20, worked after the item.
/// Mithral and adamantine count as masterwork (R87, R106): no second component.</item>
/// <item>Special materials add the book's surcharge (<see cref="ItemMaterials"/>), tabletop rules only; the surcharge is part of the price.</item>
/// <item>When the rules don't take time (the Item-time option off, the classic rules) the work is one check at the DC, as PRC8 did:
/// on success the item is made; on a miss by 5 or more half the raw materials are lost.</item>
/// </list>
/// </summary>
public static class MundaneCraft
{
    public const int SkillArmor = ForkSunder.CraftArmor, SkillWeapon = ForkSunder.CraftWeapon;
    public const int MasterworkDc = 20, HurryDc = 10, MasterworkWeaponGp = 300, MasterworkArmorGp = 150;

    public enum Part { Weapon, Armor, Shield, Alchemical, Poison, Ammo, Dragon, Misc, Race }

    /// <summary>An item the maker may start: its base item, price (gold, plain), skill and DC.</summary>
    public sealed record Option(int BaseItem, string Name, Part Part, int Price, int Skill, int Dc, string Resref = "")
    {
        /// <summary>What a request names this by: "item:&lt;base item&gt;" or "alch:&lt;resref&gt;".</summary>
        public string Key => Part == Part.Race ? "race:" + Resref : Part == Part.Alchemical ? "alch:" + Resref : Part == Part.Poison ? "pois:" + Resref : Part == Part.Ammo ? "ammo:" + BaseItem : Part == Part.Dragon ? "drg:" + Resref : Part == Part.Armor && Resref.Length > 0 ? "armor:" + Resref : Part == Part.Misc ? (BaseItem < 0 ? "blank:" + Resref : "misc:" + BaseItem) : "item:" + BaseItem;
    }

    /// <summary>skills.2da rows with this Label (the module may carry the skill twice: PRC8's and the game's own).</summary>
    public static int[] SkillRows(World w, string label)
    {
        var t = w.Resources.TwoDA("skills");
        var rows = new List<int>();
        for (int r = 0; r < t.RowCount; r++) if (string.Equals(t.Get(r, "Label"), label, StringComparison.OrdinalIgnoreCase)) rows.Add(r);
        return rows.ToArray();
    }

    /// <summary>The skill row the maker is best at among those the option can use (-1: the module has none).</summary>
    public static int BestSkill(World w, Creature maker, Option o)
    {
        int[] rows = o.Part switch { Part.Alchemical => SkillRows(w, "CraftAlchemy"), Part.Poison => SkillRows(w, "CraftPoison"), Part.Misc => SkillRows(w, "CraftGeneral"), Part.Race when o.Skill < 0 => [], Part.Dragon when o.Skill != SkillArmor => SkillRows(w, "CraftAlchemy"), _ => [o.Skill] };
        return rows.Length == 0 ? -1 : rows.OrderByDescending(r => CreatureRules.SkillRank(w, maker, r)).First();
    }

    /// <summary>PHB 3.5 p.128 and the Craft table p.70: alchemical items you can make (price in gold, Craft (alchemy) DC). Holy water and everburning torches can't be made. Items the module doesn't have are not offered.</summary>
    public static readonly (string Name, string Resref, int Price, int Dc)[] Alchemical =
    [
        ("Acid (flask)", "x1_wmgrenade001", 10, 15), ("Alchemist's fire (flask)", "x1_wmgrenade002", 20, 20),
        ("Tanglefoot bag", "x1_wmgrenade006", 50, 25), ("Thunderstone", "x1_wmgrenade007", 30, 25), ("Antitoxin (vial)", "prc_it_antitox", 50, 25),
        // PRC8's other alchemical goods and drugs at their books' price and DC (CAd, CM, CS, DotU, LM; BoVD, Eberron and FRCS values from web lists: u_craft/alchem/book_values.tsv)
        ("Acidic fire", "prc_it_acidfire", 30, 25), ("Alchemical sleep gas", "prc_it_alcslpgas", 30, 25), ("Alchemist's frost", "prc_it_alcfrost", 25, 22),
        ("Alchemist's spark", "prc_it_alcspark", 25, 22), ("Baccaran (drug)", "prc_baccaran", 10, 20), ("Bile droppings", "prc_it_biledrp", 50, 15),
        ("Blend cream", "prc_it_blendcrm", 50, 20), ("Brittlebone paste", "prc_brittlebn", 30, 20), ("Crackle powder", "prc_it_crcklpdr", 30, 20),
        ("Devilweed (drug)", "prc_devilweed", 6, 20), ("Embalming fire", "prc_it_emblmfr", 20, 20), ("Fareye oil", "prc_it_fareyeoil", 25, 20),
        ("Festering bomb", "prc_it_festerbmb", 50, 22), ("Flash pellet", "prc_it_flashplt", 50, 25), ("Healer's balm", "prc_it_healblm", 10, 20),
        ("Keenear powder", "prc_it_keenear", 20, 20), ("Lockslip grease", "prc_it_lockslip", 50, 20), ("Luhix (drug)", "prc_luhix", 2000, 30),
        ("Mushroom powder (drug)", "prc_mshrm_pwdr", 100, 25), ("Nature's draught", "prc_it_natdrgt", 50, 25), ("Nerv", "prc_it_nerv", 25, 25),
        ("Sannish (drug)", "prc_sannish", 15, 20), ("Screaming flask", "prc_it_scrmflsk", 40, 25), ("Shedden", "prc_it_shedden", 75, 20),
        ("Shedden +2", "prc_it_shedden2", 200, 24), ("Shedden +3", "prc_it_shedden3", 500, 28), ("Shedden +4", "prc_it_shedden4", 1000, 32),
        ("Shedden +5", "prc_it_shedden5", 2000, 36), ("Softfoot powder", "prc_it_softfoot", 50, 20), ("Vodare (drug)", "prc_vodare", 40, 15),
        ("Weeping stone", "prc_it_weepstn", 100, 25),
    ];

    /// <summary>
    /// Made only as PRC8 made them, and listed as the old version: liquid agony and Terran brandy, whose raw material is magical in the book
    /// while PRC8's table asks for the Craft (alchemy) check alone (DC the table's, price twice its GoldCost).
    /// </summary>
    public static readonly (string Name, string Resref, int Price, int Dc)[] OldAlchemical =
        [("Liquid agony (drug)", "prc_agony", 200, 25), ("Terran brandy (drug)", "prc_terran_brndy", 500, 30)];

    public static bool IsOld(Option o) => o.Part == Part.Alchemical && OldAlchemical.Any(a => a.Resref == o.Resref);

    /// <summary>The alchemical items this module has, with the maker's skill (-1 when skills.2da has no Craft (alchemy) row).</summary>
    public static IEnumerable<Option> AlchemicalOptions(World w)
    {
        int skill = SkillRows(w, "CraftAlchemy") is { Length: > 0 } rows ? rows[0] : -1;
        foreach (var a in Alchemical.Concat(OldAlchemical))
            if (w.Resources.Contains(a.Resref, ResType.Uti)) yield return new Option(-1, a.Name, Part.Alchemical, a.Price, skill, a.Dc, a.Resref);
    }

    /// <summary>
    /// Poisons (PRC8's table prc_craft_poison; the module has it with PRC8). The price is the book's (DMG 3.5 table 8-3; the table's GoldCost is half of it),
    /// the DC the poison's own Fortitude DC (poison.2da Save_DC, falling back on the table's CraftDC). Craft (poisonmaking), per Drow of the Underdark p.?: the progress counts result x DC in gold pieces.
    /// </summary>
    public static IEnumerable<Option> PoisonOptions(World w)
    {
        if (!w.Resources.Contains("prc_craft_poison", ResType.TwoDA)) yield break;
        var t = w.Resources.TwoDA("prc_craft_poison");
        var save = w.Resources.TwoDA("poison");
        int skill = SkillRows(w, "CraftPoison") is { Length: > 0 } rows ? rows[0] : -1;
        for (int r = 0; r < t.RowCount; r++)
        {
            string label = t.Get(r, "Label");
            if (label.Length == 0 || label == "****") continue;
            int line = t.GetInt(r, "Poison2daLine", -1), dc = line >= 0 && line < save.RowCount ? save.GetInt(line, "Save_DC", 0) : 0;
            if (dc <= 0) dc = t.GetInt(r, "CraftDC", 15);
            string name = w.Resources.Talk is { } tlk && t.GetInt(r, "Name", -1) is int nr && nr >= 0 ? new LocString { StrRef = nr }.Resolve(tlk) : label;
            yield return new Option(-1, name.Length > 0 ? name : label, Part.Poison, t.GetInt(r, "GoldCost", 0) * 2, skill, dc, r.ToString(CultureInfo.InvariantCulture));
        }
    }

    public const int Arrow = 20, Bolt = 25, Bullet = 27, Longbow = 8, Shortbow = 11, AmmoBatch = 20, MightyGpPerPoint = 100, MightyProperty = 45, MaxMighty = 4;
    public const int Dart = 31, Shuriken = 59, ThrowingAxe = 63;

    /// <summary>How many one job makes: twenty arrows, bolts or bullets; ten darts; five shuriken (PHB prices them by five); one throwing axe.</summary>
    public static int BatchOf(int baseItem) => baseItem switch { Dart => 10, Shuriken => 5, ThrowingAxe => 1, _ => AmmoBatch };

    /// <summary>The masterwork quality of a whole batch: ammunition (and shuriken, which count as ammunition) 6 gold each; thrown weapons 300 each.</summary>
    public static int BatchMasterworkGp(int baseItem) => BatchOf(baseItem) * (baseItem is Dart or ThrowingAxe ? MasterworkWeaponGp : 6);

    sealed class AmmoBox { public Dictionary<int, string>? Blueprints; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ResMan, AmmoBox> AmmoCatalogs = new();

    /// <summary>One plain blueprint for each kind of ammunition and thrown weapon (they stack): no properties, not plot; stock "nw_" ones first.</summary>
    static IReadOnlyDictionary<int, string> AmmoBlueprints(World w)
    {
        var box = AmmoCatalogs.GetOrCreateValue(w.Resources);
        if (box.Blueprints != null) return box.Blueprints;
        var found = new Dictionary<int, string>();
        foreach (var key in w.Resources.All(ResType.Uti).OrderBy(k => k.ResRef.StartsWith("nw_", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(k => k.ResRef, StringComparer.OrdinalIgnoreCase))
        {
            if (w.Resources.ReadGff(key.ResRef, ResType.Uti) is not { } uti) continue;
            int baseItem = (int)uti.GetInt("BaseItem", -1);
            if (baseItem is not (Arrow or Bolt or Bullet or Dart or Shuriken or ThrowingAxe) || found.ContainsKey(baseItem) || uti.GetInt("Plot") != 0 || uti.GetList("PropertiesList").Any()) continue;
            found[baseItem] = key.ResRef;
        }
        return box.Blueprints = found;
    }

    /// <summary>A batch of ammunition or thrown weapons (<see cref="BatchOf"/>), by the weapon's Craft DC.</summary>
    public static IEnumerable<Option> AmmoOptions(World w)
    {
        foreach (var (baseItem, resref) in AmmoBlueprints(w))
        {
            var one = w.Items.FromBlueprint(resref);
            if (one == null) continue;
            int each = Math.Max(1, w.Inventory.Rules.GoldValue(one) / Math.Max(1, one.StackSize));
            var (skill, dc) = ForkSunder.RepairCheck(w, one);
            yield return new Option(baseItem, ItemName(w, one) + (BatchOf(baseItem) > 1 ? " ×" + BatchOf(baseItem) : ""), Part.Ammo, each * BatchOf(baseItem), skill, dc, resref);
        }
    }

    /// <summary>Mighty (composite bow) strength rating the bow takes: longbows and shortbows only; PHB: +100 gp for each point, DC 15 + 2 per point.</summary>
    public static bool TakesMighty(Option o) => o.Part == Part.Weapon && o.BaseItem is Longbow or Shortbow;

    /// <summary>The blood elixir and the hide mantle (dragoncraft items of their own): the whole price is the component's. Tabletop rules, and only with their blueprints.</summary>
    public static IEnumerable<Option> DragonOptions(World w)
    {
        if (w.ClassicRules) yield break;
        foreach (var (label, resref) in MundaneDragoncraft.OwnItems)
        {
            if (MundaneDragoncraft.Find(w, label) is not { } e || !w.Resources.Contains(resref, ResType.Uti)) continue;
            int skill = label == MundaneDragoncraft.Mantle ? SkillArmor : SkillRows(w, "CraftAlchemy") is { Length: > 0 } rows ? rows[0] : -1;
            yield return new Option(-1, e.Name, Part.Dragon, 0, skill, e.Dc, resref);
        }
    }

    public const int MiscDc = 12;

    /// <summary>PRC8's blanks and materials (prc_craft_gen_it.2da types 5 and 6): blueprint, name. Made like a plain accessory.</summary>
    static readonly (string Resref, string Name)[] Blanks =
    [
        ("x2_it_cfm_pbottl", "Empty potion bottle"), ("x2_it_cfm_bscrl", "Blank scroll"), ("x2_it_cfm_wand", "Blank wand"),
        ("craft_rod", "Blank rod"), ("craft_staff", "Blank staff"), ("craft_scepter", "Blank scepter"), ("craft_vial", "Empty vial"), ("prc_herb_000", "Herb"),
    ];

    /// <summary>The plain things worn that are neither armor nor weapons (PRC8's "miscellaneous" blanks): base item, PRC8's blank blueprint, name.</summary>
    static readonly (int BaseItem, string Resref, string Name)[] Misc =
    [
        (17, "craft_helmet", "Plain helmet"), (19, "craft_amulet", "Plain amulet"), (21, "craft_belt", "Plain belt"), (26, "craft_boots", "Plain boots"),
        (36, "craft_gloves", "Plain gloves"), (52, "craft_ring", "Plain ring"), (78, "craft_bracers", "Plain bracers"), (80, "craft_cloak", "Plain cloak"),
    ];

    /// <summary>Helmets, amulets, belts, boots, gloves, rings, bracers and cloaks without any ability (to be enchanted later). PHB p.70 Craft table: a typical item is DC 12; the price is the blank's own.</summary>
    public static IEnumerable<Option> MiscOptions(World w)
    {
        int skill = SkillRows(w, "CraftGeneral") is { Length: > 0 } rows ? rows[0] : -1;
        foreach (var m in Misc)
        {
            string? resref = w.Resources.Contains(m.Resref, ResType.Uti) ? m.Resref : MundaneClone.PlainResref(w, m.BaseItem);
            if (resref == null || w.Items.FromBlueprint(resref) is not { } blank) continue;
            yield return new Option(m.BaseItem, m.Name, Part.Misc, Math.Max(1, w.Inventory.Rules.GoldValue(blank)), skill, MiscDc, resref);
        }
        foreach (var b in Blanks)
        {
            if (!w.Resources.Contains(b.Resref, ResType.Uti) || w.Items.FromBlueprint(b.Resref) is not { } empty) continue;
            yield return new Option(-1, b.Name, Part.Misc, Math.Max(1, w.Inventory.Rules.GoldValue(empty)), skill, MiscDc, b.Resref);
        }
    }

    // ------------------------------------------------------------------ a race's own crafts (request 709)

    /// <summary>
    /// What only some creatures can make, with no item to show for it (the wavecrest gnome's boats, Stormwrack): Label, Name,
    /// DC, PriceGp, Skill (a skills.2da row; empty = Craft general), Feat (needed to make it), Need (said to one without it),
    /// Local and Bit (the finished work sets the bit in the maker's int), Instant (1 = one check, no weeks) and Preview (a model
    /// for the display stand). Name and Need are a talk table number or the words themselves.
    /// </summary>
    public const string RaceTable = "fork_boats";

    static string Words(World w, string cell)
    {
        string text = cell.Trim();
        if (text == "****") return "";
        return int.TryParse(text, out int strref) && w.Resources.TlkString((uint)strref) is { Length: > 0 } said ? said : text;
    }

    static int RaceRow(World w, string label)
    {
        var t = w.Resources.TwoDA(RaceTable);
        for (int r = 0; r < t.RowCount; r++) if (t.Get(r, "Label").Trim() == label && label.Length > 0) return r;
        return -1;
    }

    /// <summary>The table's rows, listed for everybody (one who may not make a thing is told why); tabletop rules only.</summary>
    public static IEnumerable<Option> RaceOptions(World w)
    {
        if (w.ClassicRules) yield break;
        var t = w.Resources.TwoDA(RaceTable);
        int general = SkillRows(w, "CraftGeneral") is { Length: > 0 } rows ? rows[0] : -1;
        for (int r = 0; r < t.RowCount; r++)
        {
            string label = t.Get(r, "Label").Trim();
            if (label.Length == 0 || label == "****") continue;
            yield return new Option(-1, Words(w, t.Get(r, "Name")), Part.Race, Math.Max(0, t.GetInt(r, "PriceGp", 0)), t.GetInt(r, "Skill", general), t.GetInt(r, "DC", 10), label);
        }
    }

    /// <summary>Why this maker can't make it for want of the feat; empty when he can.</summary>
    public static string RaceNeed(World w, Creature maker, Option o)
    {
        if (o.Part != Part.Race || RaceRow(w, o.Resref) is not (>= 0 and var row)) return "";
        var t = w.Resources.TwoDA(RaceTable);
        if (t.GetInt(row, "Feat", -1) is not (>= 0 and var feat) || CreatureRules.HasFeat(w, maker, feat, ignoreUses: true)) return "";
        return Words(w, t.Get(row, "Need")) is { Length: > 0 } why ? why : "You can't make this.";
    }

    /// <summary>The model the display stand shows for it.</summary>
    public static string RacePreview(World w, Option o) =>
        o.Part == Part.Race && RaceRow(w, o.Resref) is >= 0 and var row ? w.Resources.TwoDA(RaceTable).Get(row, "Preview").Trim().Replace("****", "") : "";

    static (string Local, int Bit) RaceMark(World w, int row)
    {
        var t = w.Resources.TwoDA(RaceTable);
        return (t.Get(row, "Local").Trim().Replace("****", ""), t.GetInt(row, "Bit", 1));
    }

    public static Option? Find(World w, string key)
    {
        if (key.StartsWith("race:")) return RaceOptions(w).FirstOrDefault(o => o.Key == key);
        if (key.StartsWith("misc:") || key.StartsWith("blank:")) return MiscOptions(w).FirstOrDefault(o => o.Key == key);
        if (key.StartsWith("drg:")) return DragonOptions(w).FirstOrDefault(o => o.Key == key);
        if (key.StartsWith("ammo:")) return AmmoOptions(w).FirstOrDefault(o => o.Key == key);
        if (key.StartsWith("pois:")) return PoisonOptions(w).FirstOrDefault(o => o.Key == key);
        if (key.StartsWith("alch:")) return AlchemicalOptions(w).FirstOrDefault(o => o.Key == key);
        if (key.StartsWith("item:") && int.TryParse(key[5..], out int baseItem) && ItemMaterials.PlainItem(w, baseItem) is { } plain) return Describe(w, plain);
        if (key.StartsWith("armor:")) return ArmorOptions(w).FirstOrDefault(o => o.Key == key);
        return null;
    }

    /// <summary>The plain armor, shields and weapons that can be made (one blueprint each, see <see cref="ItemMaterials.PlainBlueprints"/>).</summary>
    public static IEnumerable<Option> Options(World w)
    {
        foreach (var (baseItem, _) in ItemMaterials.PlainBlueprints(w))
            if (ItemMaterials.PlainItem(w, baseItem) is { } plain && Describe(w, plain) is { } o) yield return o;
        foreach (var o in ArmorOptions(w)) yield return o;
        foreach (var o in MiscOptions(w)) yield return o;
        foreach (var o in AmmoOptions(w)) yield return o;
        foreach (var o in AlchemicalOptions(w)) yield return o;
        foreach (var o in PoisonOptions(w)) yield return o;
        foreach (var o in DragonOptions(w)) yield return o;
        foreach (var o in RaceOptions(w)) yield return o;
    }

    /// <summary>The suits of armor of the stock game (all one base item, so the plain list above has only one of them).</summary>
    static readonly string[] Armors = ["nw_aarcl009", "nw_aarcl001", "nw_aarcl002", "nw_aarcl004", "nw_aarcl008", "nw_aarcl003", "nw_aarcl012", "nw_aarcl010", "nw_aarcl005", "nw_aarcl011", "nw_aarcl006", "nw_aarcl007"];

    public static IEnumerable<Option> ArmorOptions(World w)
    {
        var plainArmor = ItemMaterials.PlainBlueprints(w).Values.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var resref in Armors)
            if (!plainArmor.Contains(resref) && w.Items.FromBlueprint(resref) is { } item && Describe(w, item) is { Part: Part.Armor } o) yield return o with { Resref = resref };
    }

    /// <summary>A new plain item for this option, not in the world yet: a suit of armor's own blueprint, else its base item's.</summary>
    public static Item? Plain(World w, Option o) =>
        o.Part == Part.Armor && o.Resref.Length > 0 ? w.Items.FromBlueprint(o.Resref) : ItemMaterials.PlainItem(w, o.BaseItem);

    public static Option? Describe(World w, Item plain)
    {
        var part = ItemPricing.KindOf(w, plain.BaseItem) switch
        {
            ItemPricing.ItemKind.Armor => Part.Armor, ItemPricing.ItemKind.Shield => Part.Shield, ItemPricing.ItemKind.Weapon => Part.Weapon, _ => (Part?)null,
        };
        if (part == null) return null;
        int price = Math.Max(1, w.Inventory.Rules.GoldValue(plain));
        var (skill, dc) = part == Part.Armor ? (SkillArmor, 10 + Math.Max(0, CreatureRules.ArmourItemAC(w, plain))) : ForkSunder.RepairCheck(w, plain);
        return new Option(plain.BaseItem, ItemName(w, plain), part.Value, price, skill, dc);
    }

    static string ItemName(World w, Item item) => item.Name.Resolve(w.Resources.Talk) is { Length: > 0 } n ? n : w.Resources.TwoDA("baseitems").Get(item.BaseItem, "label");

    public sealed record Plan(Option Option, string Material, bool Masterwork, bool Hurry, int Surcharge, int PriceGp, int MasterworkGp, int RawGp,
        int Dc, int MasterworkCheckDc, int Skill, int SkillTotal, int Weeks, bool Instant, List<string> Problems, int Mighty = 0,
        string Dragon = "", int DragonGp = 0, int DragonDc = 0, bool OwnPart = false, string DragonKind = "");

    /// <summary>What it would cost this maker and how long (weeks) it would take if he rolled as he does on average (the check's 10.5).</summary>
    /// <summary>What a special material adds to the Craft DC (K2's ForkMaterial.CraftDcAdd: fork_material.2da CraftDcAdd / CraftDcAddArmor; 0 under classic rules).</summary>
    public static int MaterialDcAdd(World w, string material, Option option)
    {
        if (material.Length == 0 || option.Part is Part.Alchemical or Part.Poison or Part.Ammo or Part.Misc) return 0;
        string label = material switch { ItemMaterials.ColdIron => "cold_iron", ItemMaterials.Silver => "alchemical_silver", _ => material };
        return ForkMaterial.CraftDcAdd(w, label, option.Part is Part.Armor or Part.Shield);
    }

    public static Plan Evaluate(World w, Creature maker, string key, string material, bool masterwork, bool hurry, int mighty = 0, string dragon = "", string kind = "")
    {
        var why = new List<string>();
        var settings = ItemCrafting.Current(w);
        var option = Find(w, key);
        if (option == null)
        {
            why.Add("This item can't be made in this module.");
            return new Plan(new Option(-1, "", Part.Weapon, 0, SkillWeapon, 0), material, masterwork, hurry, 0, 0, 0, 0, 0, 0, SkillWeapon, 0, 0, true, why);
        }
        bool ownItem = option.Part == Part.Dragon;
        if (ownItem) dragon = MundaneDragoncraft.OwnItems.First(i => i.Resref == option.Resref).Label;
        if (dragon.Length > 0) material = "";   // the dragoncraft entry names its own material
        bool racial = option.Part == Part.Race;
        if (racial) { dragon = ""; hurry = hurry && w.Resources.TwoDA(RaceTable).GetInt(RaceRow(w, option.Resref), "Instant", 0) == 0; }
        bool alchemical = option.Part is Part.Alchemical or Part.Poison or Part.Misc or Part.Race || ownItem && option.Skill != SkillArmor;
        int skill = alchemical ? BestSkill(w, maker, option) : option.Skill;
        if (alchemical) { material = ""; masterwork = false; }
        mighty = TakesMighty(option) ? Math.Clamp(mighty, 0, MaxMighty) : 0;
        bool ammo = option.Part == Part.Ammo;
        if (ammo) material = "";
        int surcharge = 0;
        if (material.Length > 0 && MundaneDragoncraft.IsOwnMaterial(material)) { why.Add("This item can't be made of that material."); material = ""; }
        if (material.Length > 0)
        {
            var plain = Plain(w, option);
            if (w.ClassicRules) why.Add("Special materials follow the tabletop rules.");
            surcharge = plain == null ? -1 : ItemMaterials.Gold(w, plain, material);
            if (surcharge < 0) { why.Add("This item can't be made of that material."); surcharge = 0; }
        }
        if (skill < 0) why.Add(option.Part == Part.Poison ? "This module has no Craft (poison) skill." : option.Part is Part.Misc or Part.Race ? "This module has no general Craft skill." : "This module has no Craft (alchemy) skill.");
        bool materialMasterwork = material is ItemMaterials.Mithral or ItemMaterials.Adamantine;
        int mw = masterwork && !materialMasterwork ? (ammo ? BatchMasterworkGp(option.BaseItem) : option.Part == Part.Weapon ? MasterworkWeaponGp : MasterworkArmorGp) : 0;
        // dragoncraft (request 584): an extra component, Craft DC 25, and the feat; the book makes weapons (fang), shields and armor masterwork ones
        MundaneDragoncraft.Entry? entry = null;
        int dragonGp = 0, dragonDc = 0;
        bool ownPart = false;
        if (dragon.Length > 0)
        {
            entry = ownItem ? MundaneDragoncraft.Find(w, dragon) : MundaneDragoncraft.Eligible(w, option).FirstOrDefault(e => e.Label == dragon);
            if (entry == null || w.ClassicRules) { why.Add("This item can't be made as dragoncraft."); entry = null; }
            else
            {
                if (!MundaneDragoncraft.HasFeat(w, maker)) why.Add("You need the Dragoncrafter feat.");
                var parts = MundaneDragoncraft.PartsOf(w, maker, entry, kind);
                var part = parts.FirstOrDefault();
                // parts of different dragons: the maker says which is used
                if (kind.Length == 0 && parts.Select(MundaneDragoncraft.KindOf).Where(k => k.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
                    why.Add("Choose the kind of dragon.");
                ownPart = part != null;
                if (part != null && MundaneDragoncraft.KindOf(part) is { Length: > 0 } fromPart && !why.Contains("Choose the kind of dragon.")) kind = fromPart;
                if (kind.Length == 0 && !why.Contains("Choose the kind of dragon.") && (part?.Locals.Strings.GetValueOrDefault(ForkDragonParts.EnergyLocal, "") ?? "").Length == 0) why.Add("Choose the kind of dragon.");
                dragonGp = MundaneDragoncraft.ComponentGold(entry with { Price = MundaneDragoncraft.PriceOf(entry, kind) }, ownPart);
                dragonDc = entry.Dc;
                material = MundaneDragoncraft.MaterialOf(entry);
                if (MundaneDragoncraft.Masterwork(entry) && mw == 0) { masterwork = true; mw = option.Part == Part.Weapon ? MasterworkWeaponGp : MasterworkArmorGp; }
            }
        }
        int price = option.Price + surcharge + mighty * MightyGpPerPoint;
        // a race's craft rounds the third down, as its ability version does
        int raw = ForkCraftSwitches.Scaled(w, racial ? price / 3 : (int)Math.Ceiling((price + mw + dragonGp) / 3m));
        if (ForkCraftSwitches.Refusal(w, maker) is { } refused) why.Add(refused);
        bool instant = !settings.TakesTime || racial && w.Resources.TwoDA(RaceTable).GetInt(RaceRow(w, option.Resref), "Instant", 0) != 0;
        if (racial)
        {
            if (RaceNeed(w, maker, option) is { Length: > 0 } need) why.Add(need);
            var (local, bit) = RaceMark(w, RaceRow(w, option.Resref));
            if (local.Length > 0 && (maker.Locals.Ints.GetValueOrDefault(local) & bit) != 0) why.Add("You already have one.");
            if (maker.InCombat) why.Add("You can't make anything in combat.");
        }
        int dc = (ownItem ? dragonDc : mighty > 0 ? 15 + 2 * mighty : option.Dc) + MaterialDcAdd(w, material, option) + (hurry && !instant ? HurryDc : 0);
        int total = skill < 0 ? 0 : Math.Max(0, CreatureRules.SkillRank(w, maker, skill) + ToolMod(w, maker));
        if (maker.Gold < raw) why.Add($"You need {raw} gold.");
        if (instant && !racial && total + 10 < dc && skill >= 0) why.Add($"The work needs a Craft check of {dc}.");
        if (instant && !ownItem && dragonGp > 0 && total + 10 < dragonDc && skill >= 0) why.Add($"The work needs a Craft check of {dragonDc}.");
        // average progress per week: a result of (10.5 + skill) times the DC, counted only when it meets the DC
        decimal perWeek = Math.Max(0m, (10.5m + total) * dc);
        int unit = option.Part == Part.Poison ? 1 : 10;
        int weeks = instant ? 0 : perWeek <= 0 || 10.5m + total < dc ? -1 : (int)Math.Ceiling(((decimal)price * unit) / perWeek)
            + (mw > 0 ? (int)Math.Ceiling(((decimal)mw * 10) / Math.Max(1m, (10.5m + total) * MasterworkDc)) : 0)
            + (dragonGp > 0 && !instant ? (int)Math.Ceiling(((decimal)dragonGp * 10) / Math.Max(1m, (10.5m + total) * dragonDc)) : 0);
        if (!instant && skill >= 0 && dragonGp > 0 && 10.5m + total < dragonDc) why.Add("Your Craft skill can't meet the DC; the work would never advance.");
        if (!instant && weeks < 0 && skill >= 0) why.Add("Your Craft skill can't meet the DC; the work would never advance.");
        return new Plan(option, material, masterwork && (mw > 0 || materialMasterwork), hurry && !instant, surcharge, price, mw, raw, dc, mw > 0 ? MasterworkDc : 0,
            skill, total, Math.Max(0, weeks), instant, why, mighty, entry?.Label ?? "", dragonGp, ownItem ? dc : dragonDc, ownPart, entry == null ? "" : kind);
    }

    // ------------------------------------------------------------------ jobs

    /// <summary>
    /// Starts the work (or does it at once when the rules take no time). Takes the raw materials' gold; tells the maker the outcome.
    /// Returns false when nothing was begun.
    /// </summary>
    public static bool Begin(World w, Creature maker, string key, string material, bool masterwork, bool hurry, int mighty = 0, string dragon = "", string kind = "")
    {
        var plan = Evaluate(w, maker, key, material, masterwork, hurry, mighty, dragon, kind);
        if (plan.Problems.Count > 0) { foreach (var m in plan.Problems) w.Output?.SendMessage(maker, m); return false; }
        w.Inventory.ChangeGold(maker, -plan.RawGp);
        // the dragon part the maker brings is used up with the work (its energy and kind go to the item)
        kind = plan.DragonKind;
        string energy = MundaneDragoncraft.EnergyOf(kind);
        if (plan.Dragon.Length > 0 && plan.OwnPart && MundaneDragoncraft.Find(w, plan.Dragon) is { } e && MundaneDragoncraft.PartOf(w, maker, e, kind) is { } part)
        {
            if (part.Locals.Strings.GetValueOrDefault(ForkDragonParts.EnergyLocal, "") is { Length: > 0 } fromPart) energy = fromPart;
            if (part.StackSize > 1) { part.StackSize--; w.MarkChanged(part); } else w.Inventory.DestroyItem(part);
        }
        if (plan.Instant)
        {
            int roll = Roll(w, 20) + plan.SkillTotal;
            bool ok = roll >= plan.Dc && (plan.MasterworkGp == 0 || Roll(w, 20) + plan.SkillTotal >= MasterworkDc) && (plan.DragonGp == 0 || plan.Option.Part == Part.Dragon || Roll(w, 20) + plan.SkillTotal >= plan.DragonDc);
            if (!ok)
            {
                int refund = roll <= plan.Dc - 5 ? plan.RawGp - plan.RawGp / 2 : plan.RawGp;   // a miss by 5 or more ruins half the materials
                w.Inventory.ChangeGold(maker, refund);
                w.Output?.SendMessage(maker, "The work failed.");
                return true;
            }
            return Finish(w, maker, plan.Option.Key, plan.Material, plan.Masterwork, plan.Mighty, plan.Dragon, energy, kind);
        }
        w.System<MundaneCraftJobs>().Add(new MundaneCraftJobs.Job
        {
            Maker = maker.Id, Mighty = plan.Mighty, Key = plan.Option.Key, Material = plan.Material, Masterwork = plan.Masterwork, MasterworkGp = plan.MasterworkGp, Hurry = plan.Hurry,
            PriceSp = plan.PriceGp * (plan.Option.Part == Part.Poison ? 1 : 10), Dc = plan.Dc, Skill = plan.Skill, RawGp = plan.RawGp, StartMs = w.Clock.TotalMs, NextMs = w.Clock.TotalMs,
            Dragon = plan.Dragon, DragonGp = plan.DragonGp, DragonDc = plan.DragonDc, Energy = energy, DragonKind = kind,
            Component = plan.Option.Part == Part.Dragon ? 2 : 0,   // an item of its own is all component
        });
        w.Output?.SendMessage(maker, $"Work begun: {plan.RawGp} gold for the raw materials; one Craft check each week (about {plan.Weeks} weeks).");
        return true;
    }

    /// <summary>One week of a job's work for its maker (public for tests): roll, add progress, pay a ruined half.</summary>
    public static void Week(World w, Creature maker, MundaneCraftJobs.Job j, int roll)
    {
        int total = Math.Max(0, CreatureRules.SkillRank(w, maker, j.Skill) + ToolMod(w, maker));
        int dc = j.Component == 0 ? j.Dc : j.Component == 1 ? MasterworkDc : j.DragonDc;
        int result = roll + total;
        if (result >= dc) j.ProgressSp += result * dc;
        else if (result <= dc - 5)
        {
            int half = Math.Max(1, j.RawGp / 2);
            w.Inventory.ChangeGold(maker, -Math.Min(maker.Gold, half));
            w.Output?.SendMessage(maker, "The week's work failed and half the raw materials are ruined.");
        }
    }

    /// <summary>Whether the job's current component is complete; moves to the masterwork component when the item is done.</summary>
    public static bool Advance(MundaneCraftJobs.Job j)
    {
        if (j.Component == 0 && j.ProgressSp >= j.PriceSp)
        {
            if (j.MasterworkGp > 0) { j.Component = 1; j.ProgressSp = 0; return false; }
            if (j.DragonGp > 0) { j.Component = 2; j.ProgressSp = 0; return false; }
            return true;
        }
        if (j.Component == 1 && j.ProgressSp >= j.MasterworkGp * 10)
        {
            if (j.DragonGp > 0) { j.Component = 2; j.ProgressSp = 0; return false; }
            return true;
        }
        return j.Component == 2 && j.ProgressSp >= j.DragonGp * 10;
    }

    public const string ToolLocal = "OW_CRAFT_TOOLS", WorkshopLocal = "OW_WORKSHOP";
    public const float WorkshopReach = 10f;

    /// <summary>
    /// PHB p.70 tools: without proper artisan's tools a Craft check has a -2 circumstance penalty; masterwork tools give +2. Part of the tabletop rules
    /// (<see cref="PnpRule.CraftTools"/>: on unless left out, never under classic rules; 0 then). Tools are a carried item with local <see cref="ToolLocal"/> (1 ordinary, 2 masterwork) or a workshop
    /// (a placeable with local OW_WORKSHOP, same values) within <see cref="WorkshopReach"/> metres of the maker.
    /// </summary>
    public static int ToolMod(World w, Creature maker)
    {
        if (!w.Pnp(PnpRule.CraftTools)) return 0;
        int best = 0;
        foreach (var i in w.Inventory.AllItems(maker)) best = Math.Max(best, i.Locals.Ints.GetValueOrDefault(ToolLocal));
        if (maker.Area is { } area)
            foreach (var p in area.Objects.OfType<Placeable>())
                if (!p.IsDestroyed && p.Locals.Ints.GetValueOrDefault(WorkshopLocal) is > 0 and int v && System.Numerics.Vector3.Distance(p.Position, maker.Position) <= WorkshopReach) best = Math.Max(best, v);
        return best >= 2 ? 2 : best == 1 ? 0 : -2;
    }

    static int Roll(World w, int sides) => w.System<CombatSystem>().Dice.Roll(sides);

    /// <summary>The finished item goes into the maker's pack: the plain one, the special material, the masterwork quality.</summary>
    public static bool Finish(World w, Creature maker, string key, string material, bool masterwork, int mighty = 0, string dragon = "", string energy = "", string kind = "")
    {
        bool made = FinishItem(w, maker, key, material, masterwork, mighty, dragon, energy, kind);
        if (made) Combat.ForkDeedTable.Crafted(w, maker, false, []);   // request 627
        return made;
    }

    static bool FinishItem(World w, Creature maker, string key, string material, bool masterwork, int mighty, string dragon, string energy, string kind)
    {
        var option = Find(w, key);
        if (option == null) return false;
        if (option.Part is Part.Alchemical or Part.Misc)
        {
            var made = w.Items.FromBlueprint(option.Resref);
            if (made == null || w.Inventory.CreateOn(made, maker, 1, "") == null) return false;
            w.Output?.SendMessage(maker, "Item created.");
            return true;
        }
        if (option.Part == Part.Poison) return FinishPoison(w, maker, option);
        if (option.Part == Part.Race)
        {
            var (local, bit) = RaceMark(w, RaceRow(w, option.Resref));
            if (local.Length > 0) { maker.Locals.Ints[local] = maker.Locals.Ints.GetValueOrDefault(local) | bit; maker.Locals.Touch(local); }
            w.Output?.SendMessage(maker, "It is done.");
            return true;
        }
        if (option.Part == Part.Dragon)
        {
            if (MundaneDragoncraft.Find(w, dragon) is not { } own || w.Items.FromBlueprint(option.Resref) is not { } blank
                || w.Inventory.CreateOn(blank, maker, 1, "") is not { } got) return false;
            MundaneDragoncraft.Mark(w, got, own, energy, kind);
            w.Output?.SendMessage(maker, "Item created.");
            return true;
        }
        if (option.Part == Part.Ammo)
        {
            var one = w.Items.FromBlueprint(option.Resref);
            if (one == null) return false;
            int count = BatchOf(option.BaseItem);
            one.StackSize = count;
            var stack = w.Inventory.CreateOn(one, maker, count, "");
            if (stack == null) return false;
            if (masterwork && ItemEnchanting.NeedsMasterwork(w, stack)) ItemEnchanting.Apply(w, stack, [], ItemEnchanting.MasterworkRow(w), 0);
            w.Output?.SendMessage(maker, "Item created.");
            return true;
        }
        if (Plain(w, option) is not { } plain) return false;
        var item = w.Inventory.CreateOn(plain, maker, 1, "");
        if (item == null) return false;
        if (material.Length > 0 && dragon.Length == 0)
        {
            if (material == ItemMaterials.Mithral)
            {
                // mithral is made by ItemMithral, which charges the surcharge; it was paid inside the raw materials, so lend it first
                int extra = ItemMaterials.Gold(w, item, material);
                if (extra > 0) w.Inventory.ChangeGold(maker, extra);
                if (!ItemMaterials.Make(w, maker, item, material, rolled: true)) { if (extra > 0) w.Inventory.ChangeGold(maker, -extra); w.Destroy(item); return false; }
            }
            else if (!ItemMaterials.Apply(w, item, material)) { w.Destroy(item); return false; }   // the gold was paid in the raw materials
        }
        if (masterwork && ItemEnchanting.NeedsMasterwork(w, item)) ItemEnchanting.Apply(w, item, [], ItemEnchanting.MasterworkRow(w), 0);
        if (mighty > 0)
        {
            int costTable = w.Resources.TwoDA("itempropdef").GetInt(MightyProperty, "CostTableResRef", 0);
            item.Properties.Add(new ItemProperty
            {
                Type = MightyProperty, SubType = 0, CostTable = costTable, CostTableValue = mighty, Param1 = ItemPropertyRules.NoParam,
                DurationType = ItemRules.DurationPermanent, OnItem = true,
            });
            w.MarkChanged(item);
        }
        if (dragon.Length > 0 && MundaneDragoncraft.Find(w, dragon) is { } entry) MundaneDragoncraft.Mark(w, item, entry, energy, kind);
        w.Output?.SendMessage(maker, "Item created.");
        return true;
    }

    /// <summary>A dose of the poison, as PRC8's own crafting made it: the blueprint prc_it_poist&lt;type&gt;, tag prc_it_pois&lt;line&gt;, local pois_idx, the poison's name and description.</summary>
    static bool FinishPoison(World w, Creature maker, Option option)
    {
        var t = w.Resources.TwoDA("prc_craft_poison");
        int row = int.Parse(option.Resref, CultureInfo.InvariantCulture), type = t.GetInt(row, "PoisonType", -1), line = t.GetInt(row, "Poison2daLine", -1);
        if (type < 0 || line < 0 || w.Items.FromBlueprint("prc_it_poist" + type) is not { } blank) { w.Output?.SendMessage(maker, "This item can't be made in this module."); return false; }
        if (w.Inventory.CreateOn(blank, maker, 1, "prc_it_pois" + line) is not { } dose) return false;
        dose.Name = new LocString(option.Name);
        if (t.GetInt(row, "Description", -1) is int d && d >= 0 && new LocString { StrRef = d }.Resolve(w.Resources.Talk) is { Length: > 0 } text) dose.Description = text;
        dose.Locals.Ints["pois_idx"] = line;
        dose.Locals.Touch("pois_idx");
        w.Output?.SendMessage(maker, "Item created.");
        return true;
    }

    public static string Wire(MundaneCraftJobs.Job j) => string.Join('|', new[]
    {
        j.Maker.ToString(CultureInfo.InvariantCulture), j.Key, j.Material, j.Masterwork ? "1" : "0",
        j.MasterworkGp.ToString(CultureInfo.InvariantCulture), j.Hurry ? "1" : "0", j.PriceSp.ToString(CultureInfo.InvariantCulture),
        j.Dc.ToString(CultureInfo.InvariantCulture), j.Skill.ToString(CultureInfo.InvariantCulture), j.RawGp.ToString(CultureInfo.InvariantCulture),
        j.StartMs.ToString(CultureInfo.InvariantCulture), j.NextMs.ToString(CultureInfo.InvariantCulture), j.ProgressSp.ToString(CultureInfo.InvariantCulture),
        j.Component.ToString(CultureInfo.InvariantCulture), j.Mighty.ToString(CultureInfo.InvariantCulture),
        j.Dragon, j.DragonGp.ToString(CultureInfo.InvariantCulture), j.DragonDc.ToString(CultureInfo.InvariantCulture), j.Energy, j.DragonKind,
    });
}
