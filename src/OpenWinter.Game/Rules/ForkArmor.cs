using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The armour kinds of the D&amp;D 3rd edition rulebook: all twelve of them, not only the eight the original shipped.
/// <para>
/// An armour is one base item, and its look and base AC come from a torso part in <c>parts_chest.2da</c>. The numbers
/// that belong with that AC (Dexterity cap, check penalty, arcane spell failure, weight, price) come from
/// <c>armor.2da</c>, looked up <em>by the AC itself</em>. That makes AC the only identity an armour has, so two armours
/// that share an AC cannot differ — which is why the original left out hide, scale mail, breastplate and banded mail.
/// </para>
/// <para>
/// This table gives each kind a name. An item says which kind it is in its own <see cref="KindField"/> field — a row
/// label, or a row number — or is recognised by the torso part the table lists for it. An item that says nothing keeps
/// the old AC-indexed behaviour, and a module that ships no <c>fork_armor.2da</c> is wholly unaffected.
/// </para>
/// <para>
/// Columns: <c>Label</c>, <c>Name</c>, <c>AC</c>, <c>MaxDex</c>, <c>CheckPenalty</c>, <c>SpellFailure</c>,
/// <c>Weight</c>, <c>Cost</c>, <c>Kind</c> (light, medium, heavy), <c>Druid</c> (1 when a druid may wear it),
/// <c>Exotic</c> (1 when it takes an exotic proficiency), <c>Part</c> (torso part numbers, ';' separated).
/// A column left as <c>****</c> is answered by the original <c>armor.2da</c> row, so a table may fix only the ACs that
/// differ from it.
/// </para>
/// </summary>
public static class ForkArmor
{
    /// <summary>The module table of armour kinds.</summary>
    public const string Table = "fork_armor";

    /// <summary>The item field that names an armour's kind: a row label, or a row number.</summary>
    public const string KindField = "xArmorType";

    /// <summary>Returned where neither the table nor the item knows the answer.</summary>
    public const int Unknown = -1;

    /// <summary>The table, or null when the module ships none (and then nothing here applies).</summary>
    public static TwoDA? Sheet(World w) => w.Resources.TwoDA(Table) is { RowCount: > 0 } table ? table : null;

    /// <summary>The table row describing this armour, or <see cref="Unknown"/>.</summary>
    public static int Row(World w, Item item) => Row(w, item.Template);

    /// <summary>The table row describing a template, or <see cref="Unknown"/>.</summary>
    public static int Row(World w, GffStruct template)
    {
        if (Sheet(w) is not { } table) return Unknown;
        string said = template.GetString(KindField, "").Trim();
        if (said.Length > 0)
        {
            int found = Find(table, "Label", said);
            if (found == Unknown && int.TryParse(said, out int row) && row >= 0 && row < table.RowCount) found = row;
            return found;
        }
        // The field may hold the row number as a number rather than a label.
        if (template.Has(KindField))
        {
            int row = (int)template.GetInt(KindField, Unknown);
            return row >= 0 && row < table.RowCount ? row : Unknown;
        }
        // Nothing said: the torso part it is built from may be listed for a kind.
        long part = CreatureFactory.Wide(template, "ArmorPart_Torso", Unknown);
        if (part == Unknown) return Unknown;
        for (int row = 0; row < table.RowCount; row++)
            foreach (var cell in table.Get(row, "Part").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (long.TryParse(cell, out long listed) && listed == part) return row;
        return Unknown;
    }

    /// <summary>Base AC of the armour, or <see cref="Unknown"/> when the table does not say (then parts_chest does).</summary>
    public static int Ac(World w, Item item) => Cell(w, Row(w, item), "AC");

    /// <summary>The most Dexterity bonus the armour allows, or <see cref="Unknown"/>. 100 means no limit.</summary>
    public static int MaxDex(World w, Item item) => Cell(w, Row(w, item), "MaxDex");

    /// <summary>The armour check penalty, as a negative number or 0, or <see cref="Unknown"/>.</summary>
    public static int CheckPenalty(World w, Item item) => Cell(w, Row(w, item), "CheckPenalty");

    /// <summary>Rounds to put the armour on (optional column <c>DonRounds</c>), or <see cref="Unknown"/> (request 579).</summary>
    public static int DonRounds(World w, Item item) => Cell(w, Row(w, item), "DonRounds");

    /// <summary>Rounds to take the armour off (optional column <c>DoffRounds</c>), or <see cref="Unknown"/> (request 579).</summary>
    public static int DoffRounds(World w, Item item) => Cell(w, Row(w, item), "DoffRounds");

    /// <summary>Whether it cannot be put on carefully without help (optional column <c>NeedsHelp</c>: 1 yes, 0 no), or <see cref="Unknown"/> when not said.</summary>
    public static int NeedsHelp(World w, Item item) => Cell(w, Row(w, item), "NeedsHelp");

    /// <summary>Rounds to put the armour on in a hurry (optional column <c>HastyRounds</c>), or <see cref="Unknown"/> (request 579).</summary>
    public static int HastyRounds(World w, Item item) => Cell(w, Row(w, item), "HastyRounds");

    /// <summary>Arcane spell failure percentage, or <see cref="Unknown"/>.</summary>
    public static int SpellFailure(World w, Item item) => Cell(w, Row(w, item), "SpellFailure");

    /// <summary>Weight in tenths of a pound, or <see cref="Unknown"/>.</summary>
    public static int WeightTenths(World w, Item item) => Cell(w, Row(w, item), "Weight");

    /// <summary>Base price in gold, or <see cref="Unknown"/>.</summary>
    public static int Cost(World w, Item item) => Cell(w, Row(w, item), "Cost");

    /// <summary>
    /// Whether a druid may wear it: the rulebooks forbid metal armour to them, and say which kinds are not metal.
    /// False when the table does not say, since the original engine has no such rule at all.
    /// </summary>
    public static bool Druid(World w, Item item) => Flag(w, Row(w, item), "Druid");

    /// <summary>
    /// Whether the table says the armour is metal (the opposite of its Druid flag): true or false when the table has a
    /// Druid column and a row for this armour, null when it does not say, so the caller keeps its old guess.
    /// </summary>
    public static bool? Metal(World w, Item item)
    {
        // A special material says first: dragonhide, darkwood and bone are not metal, adamantine and mithral are.
        if (ForkMaterial.Of(w, item) is { } material && ForkMaterial.Sheet(w) is not null && ForkMaterial.Row(w, item) != ForkMaterial.Unknown && material.NotMetal) return false;
        int row = Row(w, item);
        if (row == Unknown || Sheet(w) is not { } table || Array.IndexOf(table.Columns, "Druid") < 0) return null;
        int druid = Cell(w, row, "Druid");
        return druid == Unknown ? null : druid != 1;
    }

    /// <summary>
    /// Whether wearing it takes an exotic armour proficiency. False when the table does not say, so a table written
    /// before the column existed still works.
    /// </summary>
    public static bool Exotic(World w, Item item) => Flag(w, Row(w, item), "Exotic");

    /// <summary>The feat an exotic armour asks for besides its weight class's (optional column <c>ExoticFeat</c>, a feat number), or <see cref="Unknown"/> (request 586 item 1).</summary>
    public static int ExoticFeat(World w, Item item) => Exotic(w, item) ? Cell(w, Row(w, item), "ExoticFeat") : Unknown;

    /// <summary>
    /// What exotic armour costs a wearer without its Exotic Armor Proficiency (Races of Stone; tabletop rules): its check penalty, as a positive
    /// number, off attack rolls and Strength and Dexterity skills. It can still be worn. 0 for everything else.
    /// </summary>
    public static int UnfamiliarPenalty(World w, Creature c) =>
        !w.ClassicRules && c.Equipment.TryGetValue(EquipSlot.Chest, out var armour) && ExoticFeat(w, armour) is >= 0 and var feat
            && !CreatureRules.HasFeat(w, c, feat, ignoreUses: true) ? CreatureRules.ArmourCheck(w, armour) : 0;

    /// <summary>light, medium or heavy; empty when the table does not say.</summary>
    public static string Kind(World w, Item item)
    {
        int row = Row(w, item);
        if (row == Unknown || Sheet(w) is not { } table) return "";
        string kind = table.Get(row, "Kind").Trim();
        return kind == "****" ? "" : kind;
    }

    /// <summary>The table's own name for the kind ("Full Plate"), empty when it does not name it.</summary>
    public static string Name(World w, Item item)
    {
        int row = Row(w, item);
        if (row == Unknown || Sheet(w) is not { } table) return "";
        string name = table.Get(row, "Name").Trim();
        return name == "****" ? "" : name;
    }

    /// <summary>The table's label for a row ("full_plate"), empty out of range.</summary>
    public static string Label(World w, int row)
    {
        if (row == Unknown || Sheet(w) is not { } table || row >= table.RowCount) return "";
        string label = table.Get(row, "Label").Trim();
        return label == "****" ? "" : label;
    }

    /// <summary>
    /// A yes/no column. A table written before the column existed simply has no such column, and answers no, so adding
    /// one here never breaks an older table.
    /// </summary>
    static bool Flag(World w, int row, string column)
    {
        if (row == Unknown || Sheet(w) is not { } table) return false;
        if (Array.IndexOf(table.Columns, column) < 0) return false;
        return Cell(w, row, column) == 1;
    }

    static int Cell(World w, int row, string column)
    {
        if (row == Unknown || Sheet(w) is not { } table) return Unknown;
        string cell = table.Get(row, column).Trim();
        if (cell.Length == 0 || cell == "****") return Unknown;
        return int.TryParse(cell, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int value)
            ? value : Unknown;
    }

    static int Find(TwoDA table, string column, string value)
    {
        for (int row = 0; row < table.RowCount; row++)
            if (string.Equals(table.Get(row, column).Trim(), value, StringComparison.OrdinalIgnoreCase)) return row;
        return Unknown;
    }
}
