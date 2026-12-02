using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Inventory;

/// <summary>
/// What a set of item properties is worth by the book (3.5 DMG pp.282–285, the SRD's "Creating Magic Items"), for
/// crafting a weapon, armour, ring or wondrous item (request 132). The game's own GoldValue goes by its cost tables and
/// prices what is already made; this says what the tabletop rules would charge for the abilities, their equivalent
/// bonus, the lowest caster level and the spells they need. Read from fork_ipprice.2da, or the engine's own table
/// (<see cref="BuiltInText"/>) where none is found. Classic rules use the same formula (only HotU's brewing, scribing
/// and wands exist there; the user agreed on 2026-12-02).
/// </summary>
public static class ItemPricing
{
    /// <summary>
    /// fork_ipprice.2da, a row for each priced kind of property; the first row that fits the property and the item
    /// counts. Prop: itempropdef.2da row. SubType and Cost: the property's subtype and cost table value, "|" for any of
    /// several, **** for any. Items: weapon, ammo, armor, shield, other (anything else), "|" between several, a baseitems.2da
    /// row number, or **** for any. Kind and Amount, with v the property's value (its cost table's Value or Amount
    /// column, else the cost table value) less Base (default 0):
    /// plus — the enhancement itself (Amount ****: v; several take the highest) or a special ability of Amount equivalent bonus;
    /// plusper — floor(Amount × v) equivalent bonus; gold — Amount gold; goldper — Amount × v gold; square — Amount × v² gold;
    /// slot — Amount × level² gold, a 0-level slot counting as ½ (bonus spell slots); spell — the iprp_spells row by the
    /// charge table (see <see cref="SpellPrice"/>); factor — the whole price × Amount (use restrictions); free — no price.
    /// CL: the lowest caster level. Spell: the spells needed, ";" between those all needed and "|" between those of
    /// which one will do, each a spells.2da row or its Label.
    /// </summary>
    public const string Table = "fork_ipprice";

    public const string BuiltInText = """
        2DA V2.0

             Label            Prop  SubType      Cost   Items                    Kind     Amount  Base  CL    Spell
        0    Enhancement      6     ****         ****   weapon|ammo              plus     ****    ****  ****  ****
        1    ArmorBonus       1     ****         ****   armor|shield             plus     ****    ****  ****  ****
        2    NaturalArmor     1     ****         ****   19                       square   2000    ****  5     Barkskin
        3    DodgeBonus       1     ****         ****   26                       square   2500    ****  5     ****
        4    Deflection       1     ****         ****   ****                     square   2000    ****  5     Shield_of_Faith
        5    Strength         0     0            ****   ****                     square   1000    ****  8     Bulls_Strength
        6    Dexterity        0     1            ****   ****                     square   1000    ****  8     Cats_Grace
        7    Constitution     0     2            ****   ****                     square   1000    ****  8     Endurance
        8    Intelligence     0     3            ****   ****                     square   1000    ****  8     Foxs_Cunning
        9    Wisdom           0     4            ****   ****                     square   1000    ****  8     Owls_Wisdom
        10   Charisma         0     5            ****   ****                     square   1000    ****  8     Eagle_Splendor
        11   Resistance       40    0            ****   ****                     square   1000    ****  5     Resistance
        12   BonusSpell       13    ****         ****   ****                     slot     1000    ****  ****  ****
        13   ArmorSkill       52    ****         ****   armor|shield             square   150     ****  5     ****
        14   Skill            52    ****         ****   ****                     square   100     ****  5     ****
        15   ArmorSR          39    ****         ****   armor|shield             plusper  0.5     9     15    Spell_Resistance
        16   SpellResistance  39    ****         ****   ****                     goldper  10000   12    15    Spell_Resistance
        17   ArmorResistance  23    6|7|9|10|13  ****   armor|shield             goldper  2400    2.5   3     Resist_Elements
        18   EnergyResistance 23    6|7|9|10|13  ****   ****                     goldper  1600    2.5   3     Resist_Elements
        19   Keen             43    ****         ****   weapon|ammo              plus     1       ****  10    Keen_Edge
        20   Flaming          16    10           7      weapon|ammo              plus     1       ****  10    Flame_Strike|Fireball
        21   Frost            16    7            7      weapon|ammo              plus     1       ****  8     Ice_Storm
        22   Shock            16    9            7      weapon|ammo              plus     1       ****  8     Call_Lightning|Lightning_Bolt
        23   AlignedDamage    17    2|3|4|5      10     weapon|ammo              plus     2       ****  7     ****
        24   Bane             18    ****         10     weapon|ammo              plus     1       ****  8     Summon_Creature_I
        25   Vorpal           68    ****         ****   weapon                   plus     5       ****  18    Circle_of_Death;Keen_Edge
        26   Wounding         69    ****         ****   weapon|ammo              plus     2       ****  10    Mordenkainens_Sword
        27   Freedom          75    ****         ****   ****                     gold     40000   ****  7     Freedom_of_Movement
        28   Darkvision       26    ****         ****   ****                     gold     12000   ****  3     ****
        29   Haste            35    ****         ****   ****                     gold     12000   ****  10    Haste
        30   TrueSeeing       71    ****         ****   ****                     gold     75000   ****  10    True_Seeing
        31   CastSpell        15    ****         ****   ****                     spell    ****    ****  ****  ****
        32   Light            44    ****         ****   ****                     free     ****    ****  ****  ****
        33   VisualEffect     83    ****         ****   ****                     free     ****    ****  ****  ****
        34   Material         85    ****         ****   ****                     free     ****    ****  ****  ****
        35   Quality          86    ****         ****   ****                     free     ****    ****  ****  ****
        36   UseLimitation    62    ****         ****   ****                     factor   0.7     ****  ****  ****
        37   UseLimitation    63    ****         ****   ****                     factor   0.7     ****  ****  ****
        38   UseLimitation    64    ****         ****   ****                     factor   0.7     ****  ****  ****
        39   UseLimitation    65    ****         ****   ****                     factor   0.7     ****  ****  ****
        """;

    static readonly TwoDA BuiltIn = TwoDA.Parse(System.Text.Encoding.ASCII.GetBytes(BuiltInText));

    public const int PropCastSpell = 15, PropBonusSpell = 13;
    const int BodySlots = EquipSlot.Head | EquipSlot.Chest | EquipSlot.Boots | EquipSlot.Arms | EquipSlot.Cloak | EquipSlot.LeftRing
        | EquipSlot.RightRing | EquipSlot.Neck | EquipSlot.Belt;
    const int AmmoSlots = EquipSlot.Arrows | EquipSlot.Bullets | EquipSlot.Bolts;
    static readonly int[] Wands = [46, 106];

    /// <summary>What the book makes of an item's kind.</summary>
    public enum ItemKind { Other, Weapon, Ammo, Armor, Shield }

    /// <summary>
    /// The estimate. Gold: the market price of the abilities (not the item itself, nor its masterwork; ammunition by 50
    /// as the book lists it). Plus: the equivalent bonus (enhancement and specials). CasterLevel: the lowest that can make
    /// it (3 × the enhancement, or more for an ability). Spells: those needed, each a list of which one will do (spells.2da
    /// rows). Unpriced: properties no row prices (left out of Gold). NeedsEnhancement: a weapon's or armour's special
    /// ability without at least +1 enhancement, which the book doesn't allow. OverLimit: enhancement over +5 or a total
    /// over +10.
    /// </summary>
    public sealed record Estimate(int Gold, int Plus, int CasterLevel, IReadOnlyList<IReadOnlyList<int>> Spells,
        IReadOnlyList<ItemProperty> Unpriced, bool NeedsEnhancement, bool OverLimit)
    {
        /// <summary>Gold to craft it: half the market price.</summary>
        public int CraftGold => Gold / 2;
        /// <summary>Experience to craft it: 1/25 of the market price.</summary>
        public int CraftXp => Gold / 25;
    }

    public static ItemKind KindOf(World w, int baseItem)
    {
        var t = w.Resources.TwoDA("baseitems");
        if (baseItem < 0 || baseItem >= t.RowCount) return ItemKind.Other;
        if (baseItem == ItemRules.BaseItemArmor) return ItemKind.Armor;
        var rules = new ItemRules(w);
        if ((rules.EquipableSlots(baseItem) & AmmoSlots) != 0) return ItemKind.Ammo;
        if (rules.IsWeapon(baseItem)) return ItemKind.Weapon;
        if (t.GetInt(baseItem, "BaseAC") > 0 && t.GetInt(baseItem, "WeaponType") == 0 && t.GetInt(baseItem, "WeaponWield") == 7) return ItemKind.Shield;
        return ItemKind.Other;
    }

    /// <summary>The price of these properties on an item of that base, from nothing (request 132).</summary>
    public static int PropertyPrice(World w, int baseItem, IEnumerable<ItemProperty> props) => Price(w, baseItem, props).Gold;

    /// <summary>What adding these properties to the item adds to its market price by the book (the whole less what it has).</summary>
    public static int PropertyPrice(World w, Item item, IEnumerable<ItemProperty> added)
    {
        var now = item.Properties.Where(p => p.Valid).ToList();
        return Price(w, item.BaseItem, now.Concat(added)).Gold - Price(w, item.BaseItem, now).Gold;
    }

    /// <summary>The whole estimate for these properties on an item of that base. Charges: of a charged item (the book prices 50).</summary>
    public static Estimate Price(World w, int baseItem, IEnumerable<ItemProperty> props, int charges = 50)
    {
        var table = w.Resources.TwoDA(Table);
        if (table.RowCount == 0) table = BuiltIn;
        var kind = KindOf(w, baseItem);
        var rules = new ItemRules(w);
        int enhancement = 0, specials = 0, cl = 0;
        double factor = 1;
        var abilities = new List<(int Prop, double Gold)>();
        var spells = new List<IReadOnlyList<int>>();
        var unpriced = new List<ItemProperty>();

        foreach (var p in props)
        {
            int row = Match(w, table, p, kind, baseItem);
            if (row < 0) { unpriced.Add(p); continue; }
            string how = (table.Get(row, "Kind") ?? "").ToLowerInvariant();
            double amount = Num(table, row, "Amount", double.NaN), v = Value(w, p) - Num(table, row, "Base", 0);
            cl = Math.Max(cl, table.GetInt(row, "CL", 0));
            Needs(w, table.Get(row, "Spell"), spells);
            switch (how)
            {
                case "plus" when double.IsNaN(amount): enhancement = Math.Max(enhancement, (int)Math.Max(0, v)); break;
                case "plus": specials += (int)amount; break;
                case "plusper": specials += (int)Math.Max(0, Math.Floor(amount * v)); break;
                case "gold": abilities.Add((p.Type, amount)); break;
                case "goldper": abilities.Add((p.Type, Math.Max(0, amount * v))); break;
                case "square": abilities.Add((p.Type, amount * v * v)); break;
                case "slot": { double level = Math.Max(0.5, p.CostTableValue); abilities.Add((p.Type, amount * level * level)); break; }
                case "spell":
                    if (SpellPrice(w, baseItem, p, charges) is { } s)
                    {
                        abilities.Add((p.Type, s.Gold));
                        cl = Math.Max(cl, s.CasterLevel);
                        if (s.Spell >= 0) spells.Add([s.Spell]);
                    }
                    else unpriced.Add(p);
                    break;
                case "factor": if (!double.IsNaN(amount)) factor *= amount; break;
                case "free": break;
                default: unpriced.Add(p); break;
            }
        }

        int plus = enhancement + specials;
        cl = Math.Max(cl, 3 * enhancement);
        double gold = plus == 0 ? 0 : (kind is ItemKind.Weapon or ItemKind.Ammo ? 2000 : 1000) * plus * plus;
        if (kind != ItemKind.Other) gold += abilities.Sum(a => a.Gold);
        else if ((rules.EquipableSlots(baseItem) & BodySlots) != 0)
            gold += abilities.OrderByDescending(a => a.Gold).Select((a, i) => i == 0 ? a.Gold : a.Gold * 1.5).Sum();
        else
            gold += abilities.GroupBy(a => a.Prop).Sum(g => g.OrderByDescending(a => a.Gold).Select((a, i) => a.Gold * (i switch { 0 => 1, 1 => 0.75, _ => 0.5 })).Sum());
        bool armed = kind != ItemKind.Other;
        return new Estimate((int)Math.Floor(gold * factor), plus, cl, spells, unpriced,
            armed && specials > 0 && enhancement == 0, enhancement > 5 || plus > 10);
    }

    /// <summary>
    /// A cast spell property by the book: spell level (iprp_spells InnateLvl, 0-level as ½) × caster level (CasterLvl) ×
    /// single use 50 (a scroll 25); charged (iprp_chargecost 2–6, n charges a use): a wand 750, anything else 900, for 50
    /// charges and in proportion to <paramref name="charges"/> / n; 1–5 uses a day: 1800 × uses ÷ 5; unlimited (0 charges a use, or unlimited): 1800.
    /// </summary>
    public static (double Gold, int CasterLevel, int Spell)? SpellPrice(World w, int baseItem, ItemProperty p, int charges = 50)
    {
        var t = w.Resources.TwoDA("iprp_spells");
        if (p.SubType < 0 || p.SubType >= t.RowCount || t.Get(p.SubType, "Label") is not { Length: > 0 }) return null;
        int cl = t.GetInt(p.SubType, "CasterLvl", 1);
        double level = Math.Max(0.5, Num(t, p.SubType, "InnateLvl", 0)), each = level * cl;
        double gold = p.CostTableValue switch
        {
            1 => each * (ItemRules.SpellStyle(baseItem) == ItemRules.SpellItemStyle.Scroll || ItemRules.SpellStyle(baseItem) == ItemRules.SpellItemStyle.CraftedScroll ? 25 : 50),
            >= 2 and <= 6 => each * (Wands.Contains(baseItem) ? 750 : 900) * Math.Max(0, charges) / 50.0 / (7 - p.CostTableValue),
            7 or 13 => each * 1800,
            >= 8 and <= 12 => each * 1800 * (p.CostTableValue - 7) / 5.0,
            _ => double.NaN,
        };
        return double.IsNaN(gold) ? null : (gold, cl, t.GetInt(p.SubType, "SpellIndex", -1));
    }

    static int Match(World w, TwoDA t, ItemProperty p, ItemKind kind, int baseItem)
    {
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Prop", -1) == p.Type && Fits(t.Get(i, "SubType"), p.SubType) && Fits(t.Get(i, "Cost"), p.CostTableValue)
                && ItemsFit(t.Get(i, "Items"), kind, baseItem))
                return i;
        return -1;
    }

    static bool Fits(string? cell, int value) =>
        string.IsNullOrEmpty(cell) || cell == "****" || cell.Split('|').Any(s => int.TryParse(s, out int n) && n == value);

    static bool ItemsFit(string? cell, ItemKind kind, int baseItem) =>
        string.IsNullOrEmpty(cell) || cell == "****" || cell.Split('|').Any(s =>
            int.TryParse(s, out int n) ? n == baseItem : s.Equals("any", StringComparison.OrdinalIgnoreCase) || s.Equals(kind.ToString(), StringComparison.OrdinalIgnoreCase));

    static double Num(TwoDA t, int row, string column, double none) =>
        double.TryParse(t.Get(row, column), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d) ? d : none;

    /// <summary>The property's value: its cost table's Value (or Amount) column at its cost table value, else that number.</summary>
    public static double Value(World w, ItemProperty p)
    {
        var def = w.Resources.TwoDA("itempropdef");
        int costTable = p.Type >= 0 && p.Type < def.RowCount && int.TryParse(def.Get(p.Type, "CostTableResRef"), out int c) ? c : p.CostTable;
        var names = w.Resources.TwoDA("iprp_costtable");
        if (costTable >= 0 && costTable < names.RowCount && names.Get(costTable, "Name") is { Length: > 0 } name)
        {
            var cost = w.Resources.TwoDA(name.ToLowerInvariant());
            if (p.CostTableValue >= 0 && p.CostTableValue < cost.RowCount)
                foreach (var column in new[] { "Value", "Amount" })
                    if (cost.Columns.Contains(column, StringComparer.OrdinalIgnoreCase))
                        return Num(cost, p.CostTableValue, column, p.CostTableValue);
        }
        return p.CostTableValue;
    }

    static void Needs(World w, string? cell, List<IReadOnlyList<int>> spells)
    {
        if (string.IsNullOrEmpty(cell) || cell == "****") return;
        var t = w.Resources.TwoDA("spells");
        foreach (var need in cell.Split(';'))
        {
            var any = need.Split('|').Select(s => int.TryParse(s, out int n) ? n : Row(t, s)).Where(n => n >= 0).ToList();
            if (any.Count > 0) spells.Add(any);
        }
    }

    static int Row(TwoDA t, string label)
    {
        for (int i = 0; i < t.RowCount; i++)
            if (string.Equals(t.Get(i, "Label"), label, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }
}
