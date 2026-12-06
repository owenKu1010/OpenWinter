using System.Globalization;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// A cell of one of the game's tables; "" when the table, the row or the column is not there, or
/// the cell is blank. A column given as "#3" is the table's fourth column.
/// </summary>
public delegate string TableCell(string table, int row, string column);

/// <summary>
/// What the original toolset works out by itself when a creature's classes or an item's
/// properties change: hit points and challenge rating, and the item's price.
/// </summary>
public static class Reckon
{
    public const int BaseItemArmor = 16, PropCastSpell = 15;

    static float Real(string s, float fallback = 0) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : fallback;
    static int Whole(string s, int fallback = 0) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;

    // ---- creatures ----

    /// <summary>
    /// Hit points of the levels, before Constitution, and with it. The first level gives the
    /// whole hit die, every other level half of it and one (the average, rounded up); each
    /// level then adds the Constitution modifier (the score with what the race adds), and
    /// gives at least 1.
    /// </summary>
    public static (int Rolled, int Most) HitPoints(GffStruct creature, TableCell cell)
    {
        int con = (int)(PaletteEdit.Num(creature, "Con") ?? 10) + Whole(cell("racialtypes", (int)(PaletteEdit.Num(creature, "Race") ?? 0), "ConAdjust"));
        int mod = (int)Math.Floor((con - 10) / 2.0);
        int rolled = 0, most = 0, levels = 0;
        foreach (var entry in CreatureEdit.ClassesOf(creature))
        {
            int die = Math.Max(1, Whole(cell("classes", CreatureEdit.ClassOf(entry), "HitDie"), 8));
            for (int i = 0; i < CreatureEdit.LevelOf(entry); i++, levels++)
            {
                int hp = levels == 0 ? die : die / 2 + 1;
                rolled += hp;
                most += Math.Max(1, hp + mod);
            }
        }
        return (rolled, most);
    }

    /// <summary>The hit dice a racial class adds one challenge rating for (Monster Manual, table 4-4); 0 when the class is no racial class.</summary>
    public static int RacialRate(string label) => label.Replace(" ", "").Replace("_", "").ToLowerInvariant() switch
    {
        "aberration" or "construct" or "elemental" or "fey" or "giant" or "humanoid" or "ooze" or "plant" or "undead" or "vermin" => 4,
        "animal" or "beast" or "magicalbeast" or "monstrous" or "monstroushumanoid" => 3,
        "dragon" or "outsider" or "shapechanger" => 2,
        _ => 0,
    };

    /// <summary>Whether a class is one of the NPC classes of the Dungeon Master's Guide.</summary>
    public static bool IsNpcClass(string label) => label.Replace(" ", "").ToLowerInvariant() is "commoner" or "expert" or "warrior" or "adept" or "aristocrat";

    /// <summary>
    /// The challenge rating, as the 3.5 rules reckon it: a level of a player's class adds 1
    /// (Dungeon Master's Guide, an NPC's challenge rating); NPC class levels add their number
    /// less 1, but at least 1 when the creature has other levels, and alone at least 1/2;
    /// racial hit dice add 1 for every 4, 3 or 2 of them by the kind of creature (Monster
    /// Manual, table 4-4), so a creature of racial dice alone starts from 0.
    /// </summary>
    public static float ChallengeRating(GffStruct creature, TableCell cell)
    {
        float racial = 0, player = 0;
        int npc = 0;
        foreach (var entry in CreatureEdit.ClassesOf(creature))
        {
            int cls = CreatureEdit.ClassOf(entry), level = Math.Max(0, CreatureEdit.LevelOf(entry));
            string label = cell("classes", cls, "Label");
            if (IsNpcClass(label)) npc += level;
            else if (cell("classes", cls, "PlayerClass") != "1" && RacialRate(label) is > 0 and var rate) racial += level / (float)rate;
            else player += level;
        }
        float others = racial + player;
        float fromNpc = npc == 0 ? 0 : others > 0 ? Math.Max(1, npc - 1) : Math.Max(0.5f, npc - 1);
        float cr = others + fromNpc;
        return cr >= 1 ? MathF.Round(cr * 4) / 4 : MathF.Round(cr * 100) / 100;
    }

    /// <summary>
    /// The feats the creature's class levels give by themselves that it lacks: rows of each
    /// class's feat table (classes.2da FeatsTable) whose List is 3 and whose GrantedOnLevel is
    /// between 1 and the creature's level in that class. In the tables' order, each once.
    /// </summary>
    public static List<int> GrantedFeats(GffStruct creature, TableCell cell)
    {
        var has = CreatureEdit.FeatsOf(creature).Select(CreatureEdit.FeatOf).ToHashSet();
        var wanted = new List<int>();
        foreach (var entry in CreatureEdit.ClassesOf(creature))
        {
            string table = cell("classes", CreatureEdit.ClassOf(entry), "FeatsTable");
            int level = CreatureEdit.LevelOf(entry);
            if (table.Length == 0 || level < 1) continue;
            for (int row = 0, blank = 0; row < 2000 && blank < 50; row++)
            {
                string index = cell(table, row, "FeatIndex");
                if (index.Length == 0) { blank++; continue; }
                blank = 0;
                if (cell(table, row, "List") != "3") continue;
                int on = Whole(cell(table, row, "GrantedOnLevel"), -1);
                int feat = Whole(index, -1);
                if (on >= 1 && on <= level && feat >= 0 && has.Add(feat)) wanted.Add(feat);
            }
        }
        return wanted;
    }

    /// <summary>
    /// The saving throws the game works out: each class's base saves at its level (classes.2da
    /// SavingThrowTable, row level − 1), then Constitution, Dexterity and Wisdom with what the
    /// race adds, then the sheet's own bonuses (fortbonus, refbonus, willbonus).
    /// </summary>
    public static (int Fortitude, int Reflex, int Will) Saves(GffStruct creature, TableCell cell)
    {
        int race = (int)(PaletteEdit.Num(creature, "Race") ?? 0);
        int Mod(string ability, string adjust) => (int)Math.Floor(((int)(PaletteEdit.Num(creature, ability) ?? 10) + Whole(cell("racialtypes", race, adjust)) - 10) / 2.0);
        int fort = 0, reflex = 0, will = 0;
        foreach (var entry in CreatureEdit.ClassesOf(creature))
        {
            string table = cell("classes", CreatureEdit.ClassOf(entry), "SavingThrowTable");
            int row = Math.Clamp(CreatureEdit.LevelOf(entry), 1, 60) - 1;
            if (table.Length == 0) continue;
            fort += Whole(cell(table, row, "FortSave"));
            reflex += Whole(cell(table, row, "RefSave"));
            will += Whole(cell(table, row, "WillSave"));
        }
        int Bonus(string label) => (int)(short)(ushort)(PaletteEdit.Num(creature, label) ?? 0);
        return (fort + Mod("Con", "ConAdjust") + Bonus("fortbonus"), reflex + Mod("Dex", "DexAdjust") + Bonus("refbonus"), will + Mod("Wis", "WisAdjust") + Bonus("willbonus"));
    }

    // ---- items ----

    /// <summary>
    /// What one property adds to the price before the multiplier: itempropdef's Cost (or its
    /// subtype's, when itempropdef leaves it blank) times the cost of the chosen value in the
    /// property's cost table. Negative for penalties.
    /// </summary>
    public static float PropertyCost(ItemEdit.Property p, TableCell cell)
    {
        string own = cell("itempropdef", p.Type, "Cost");
        float propCost = 0;
        if (own.Length > 0) propCost = Real(own);
        else if (cell("itempropdef", p.Type, "SubTypeResRef") is { Length: > 0 } sub) propCost = Real(cell(sub, p.Subtype, "Cost"));
        float valueCost = 1;
        int table = Whole(cell("itempropdef", p.Type, "CostTableResRef"));
        if (table > 0 && cell("iprp_costtable", table, "Name") is { Length: > 0 } costs && cell(costs, p.CostValue, "Cost") is { Length: > 0 } c) valueCost = Real(c, 1);
        return propCost * valueCost;
    }

    /// <summary>
    /// The price of one of the item, as the game prices it: (base cost + 1000 × (sum of the
    /// properties)² − 1000 × (sum of the penalties)² + the spells it casts) × the base item's
    /// multiplier. Of the spells the dearest counts whole, the next at 3/4, the rest at 1/2.
    /// Armour costs what armor.2da gives for the armour bonus of its torso.
    /// </summary>
    public static int UnitCost(GffStruct item, TableCell cell)
    {
        int baseItem = (int)item.GetUInt("BaseItem");
        if (cell("baseitems", baseItem, "Label").Length == 0) return 0;
        float baseCost = baseItem == BaseItemArmor
            ? Real(cell("armor", (int)Real(cell("parts_chest", (int)(PaletteEdit.Num(item, "ArmorPart_Torso") ?? 0), "ACBONUS")), "COST"))
            : Real(cell("baseitems", baseItem, "BaseCost"));
        float mult = Real(cell("baseitems", baseItem, "ItemMultiplier"));
        float pos = 0, neg = 0, best = 0, second = 0, rest = 0;
        foreach (var entry in ItemEdit.PropertiesOf(item))
        {
            var p = ItemEdit.Read(entry);
            float cost = PropertyCost(p, cell);
            if (p.Type == PropCastSpell)
            {
                if (cost > best) { rest += best * 0.5f; best = cost; }
                else if (cost > second) { rest += second * 0.5f; second = cost; }
                else rest += cost * 0.5f;
            }
            else if (cost >= 0) pos += cost;
            else neg -= cost;
        }
        int quadratic = (int)(1000f * pos * pos) - (int)(1000f * neg * neg);
        int spells = (int)(best + second * 0.75f + rest);
        return Math.Max(0, (int)((baseCost + quadratic + spells) * mult));
    }

    /// <summary>The Cost field: the price of the stack, with the added cost of each.</summary>
    public static uint ItemCost(GffStruct item, TableCell cell) =>
        (uint)Math.Min(uint.MaxValue, ((long)UnitCost(item, cell) + item.GetUInt("AddCost")) * Math.Max(1u, item.GetUInt("StackSize", 1)));

    /// <summary>Whether itemprops.2da lets a kind of item have a property; true when the base item names no column.</summary>
    public static bool PropertyFits(int baseItem, int property, TableCell cell)
    {
        string column = cell("baseitems", baseItem, "PropColumn");
        if (column.Length == 0 || !int.TryParse(column, out int c)) return true;
        return cell("itemprops", property, "#" + c) == "1";
    }

    /// <summary>The fields that follow from the others, with the values they should have.</summary>
    public static List<(string Field, uint Type, object Value)> Due(GffStruct node, TableCell cell)
    {
        var due = new List<(string, uint, object)>();
        if (CreatureEdit.IsCreature(node))
        {
            var (rolled, most) = HitPoints(node, cell);
            due.Add(("HitPoints", GffType.Short, (uint)rolled));
            due.Add(("MaxHitPoints", GffType.Short, (uint)most));
            due.Add(("CurrentHitPoints", GffType.Short, (uint)most));
            due.Add(("ChallengeRating", GffType.Float, BitConverter.SingleToUInt32Bits(ChallengeRating(node, cell))));
        }
        else if (ItemEdit.IsItem(node)) due.Add(("Cost", GffType.Dword, ItemCost(node, cell)));
        return due;
    }
}

/// <summary>
/// Puts into a creature or an item what follows from its other fields (<see cref="Reckon.Due"/>),
/// as it stands when the command is done; sent after the change it follows, in one
/// <see cref="CompositeCommand"/>. Fields named in <paramref name="keep"/> were typed and are left.
/// </summary>
public sealed class ReckonCommand(GffStruct node, TableCell cell, IReadOnlyCollection<string>? keep, string label) : IEditCommand
{
    List<SetFieldCommand> _done = [];

    public string Label => label;

    public void Do()
    {
        _done = [];
        foreach (var (field, type, value) in Reckon.Due(node, cell))
        {
            if (keep != null && keep.Contains(field)) continue;
            if (node.Find(field) is { } f && f.Type == type && Equals(f.Value is byte b ? (uint)b : f.Value, value)) continue;
            var set = new SetFieldCommand(node, field, type, value, label);
            set.Do();
            _done.Add(set);
        }
    }

    public void Undo()
    {
        for (int i = _done.Count - 1; i >= 0; i--) _done[i].Undo();
    }

    /// <summary>The change, followed by what follows from it.</summary>
    public static IEditCommand After(IEditCommand change, GffStruct node, TableCell cell, IReadOnlyCollection<string>? keep = null) =>
        new CompositeCommand(change.Label, [change, new ReckonCommand(node, cell, keep, change.Label)]);
}
