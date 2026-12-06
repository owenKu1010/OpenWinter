using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The shields of the D&amp;D 3rd edition rulebook: a buckler, a light shield and a heavy shield each in wood or steel, and
/// a tower shield.
/// <para>
/// A shield is one base item and takes its numbers from <c>baseitems.2da</c> — small, large and tower — so the original's
/// light and heavy shields are neither wooden nor steel, and its tower shield gives +3 where the book says +4.
/// </para>
/// <para>
/// This table gives each kind a name. An item says which kind it is in <see cref="KindField"/> (a row label, or a row
/// number); failing that it is recognised by the base item it is made as, and where one base item covers more than one
/// kind (light wood and light steel), by the material it gives in <see cref="MaterialField"/>. An item that says nothing,
/// and a module that ships no <c>fork_shield.2da</c>, keep the base item's numbers.
/// </para>
/// <para>
/// Columns: <c>Label</c>, <c>Name</c>, <c>BaseItem</c>, <c>Material</c> (wood or steel), <c>AC</c>, <c>CheckPenalty</c>,
/// <c>SpellFailure</c>, <c>Weight</c>, <c>Cost</c>, <c>Kind</c> (buckler, light, heavy, tower), <c>Druid</c> (1 when a
/// druid may carry it). A column left as <c>****</c> is answered by <c>baseitems.2da</c>, so a table may fix only what
/// differs from it.
/// </para>
/// </summary>
public static class ForkShield
{
    /// <summary>The module table of shield kinds.</summary>
    public const string Table = "fork_shield";

    /// <summary>The item field that names a shield's kind: a row label, or a row number.</summary>
    public const string KindField = "xShieldType";

    /// <summary>The item field naming what a shield is made of, where one base item covers more than one kind.</summary>
    public const string MaterialField = "xShieldMaterial";

    /// <summary>Returned where neither the table nor the base item knows the answer.</summary>
    public const int Unknown = -1;

    /// <summary>The table, or null when the module ships none (and then nothing here applies).</summary>
    public static TwoDA? Sheet(World w) => w.Resources.TwoDA(Table) is { RowCount: > 0 } table ? table : null;

    /// <summary>The table row describing this shield, or <see cref="Unknown"/>.</summary>
    public static int Row(World w, Item item) => Row(w, item.Template, item.BaseItem);

    /// <summary>The table row describing a template, or <see cref="Unknown"/>.</summary>
    public static int Row(World w, GffStruct template, int baseItem)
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
        if (baseItem < 0) return Unknown;
        // Nothing said: the base item it is made as, and where that covers more than one kind, the material it gives.
        string material = template.GetString(MaterialField, "").Trim();
        int first = Unknown;
        for (int row = 0; row < table.RowCount; row++)
        {
            if (table.GetInt(row, "BaseItem", Unknown) != baseItem) continue;
            if (first == Unknown) first = row;   // one base item, no material said: the first kind listed for it
            if (material.Length > 0 && table.Get(row, "Material").Trim().Equals(material, StringComparison.OrdinalIgnoreCase))
                return row;
        }
        return first;
    }

    /// <summary>The shield's AC bonus, or <see cref="Unknown"/> when the table does not say (then baseitems does).</summary>
    public static int Ac(World w, Item item) => Cell(w, Row(w, item), "AC");

    /// <summary>
    /// The most Dexterity bonus the shield allows (the tower shield's +2), or <see cref="Unknown"/> when the table has no
    /// MaxDex column or the row leaves it as ****. 100 means no limit.
    /// </summary>
    public static int MaxDex(World w, Item item)
    {
        int row = Row(w, item);
        if (row == Unknown || Sheet(w) is not { } table || Array.IndexOf(table.Columns, "MaxDex") < 0) return Unknown;
        return Cell(w, row, "MaxDex");
    }

    /// <summary>The armour check penalty, as a negative number or 0, or <see cref="Unknown"/>.</summary>
    public static int CheckPenalty(World w, Item item) => Cell(w, Row(w, item), "CheckPenalty");

    /// <summary>Arcane spell failure percentage, or <see cref="Unknown"/>.</summary>
    public static int SpellFailure(World w, Item item) => Cell(w, Row(w, item), "SpellFailure");

    /// <summary>Weight in tenths of a pound, or <see cref="Unknown"/>.</summary>
    public static int WeightTenths(World w, Item item) => Cell(w, Row(w, item), "Weight");

    /// <summary>Base price in gold, or <see cref="Unknown"/>.</summary>
    public static int Cost(World w, Item item) => Cell(w, Row(w, item), "Cost");

    /// <summary>
    /// Whether a druid may carry it: the rulebooks forbid metal armour to them, and a wooden shield is not metal.
    /// False when the table does not say, since the original engine has no such rule at all.
    /// </summary>
    public static bool Druid(World w, Item item)
    {
        int row = Row(w, item);
        if (row == Unknown || Sheet(w) is not { } table) return false;
        // A table written before the column existed has no such column, and answers no.
        if (Array.IndexOf(table.Columns, "Druid") < 0) return false;
        return Cell(w, row, "Druid") == 1;
    }

    /// <summary>Whether the table says the shield is metal (not Druid); null when it does not say.</summary>
    public static bool? Metal(World w, Item item)
    {
        int row = Row(w, item);
        if (row == Unknown || Sheet(w) is not { } table || Array.IndexOf(table.Columns, "Druid") < 0) return null;
        int druid = Cell(w, row, "Druid");
        return druid == Unknown ? null : druid != 1;
    }

    /// <summary>buckler, light, heavy or tower; empty when the table does not say.</summary>
    public static string Kind(World w, Item item)
    {
        int row = Row(w, item);
        if (row == Unknown || Sheet(w) is not { } table) return "";
        string kind = table.Get(row, "Kind").Trim();
        return kind == "****" ? "" : kind;
    }

    /// <summary>The table's own name for the kind ("Heavy Steel Shield"), empty when it does not name it.</summary>
    public static string Name(World w, Item item)
    {
        int row = Row(w, item);
        if (row == Unknown || Sheet(w) is not { } table) return "";
        string name = table.Get(row, "Name").Trim();
        return name == "****" ? "" : name;
    }

    /// <summary>The table's label for a row ("heavy_steel"), empty out of range.</summary>
    public static string Label(World w, int row)
    {
        if (row == Unknown || Sheet(w) is not { } table || row >= table.RowCount) return "";
        string label = table.Get(row, "Label").Trim();
        return label == "****" ? "" : label;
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
