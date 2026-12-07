using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The weapons the supplements add, as a table rather than as <c>baseitems.2da</c> rows (the original has a few free slots
/// and the books add well over a hundred). A weapon is made as the base item that looks and trains most like it (the
/// table's <c>Borrow</c>), and says which kind it really is in <see cref="KindField"/>, a row label of
/// <c>fork_weapons.2da</c> or a row number. An item that says nothing, and a module that ships no table, are unaffected.
/// <para>
/// Columns: <c>Label</c>, <c>Name</c>, <c>Borrow</c> (base item it is made as), <c>Prof</c> (Simple, Martial, Exotic),
/// <c>Hands</c>, <c>DmgS</c>, <c>DmgM</c> (damage for a Small and a Medium wielder, like 1d6; a double weapon writes
/// both ends as 1d6/1d6), <c>CritRange</c> (lowest threatening roll), <c>CritMult</c>, <c>RangeFt</c> (range increment),
/// <c>WeightTenths</c>, <c>Cost</c>, <c>Type</c> (B, P, S), <c>Special</c>, <c>Source</c>, <c>Note</c>. <c>****</c> =
/// the book gives no figure, and the borrowed base item answers.
/// </para>
/// Only the item's weight and price are applied by the engine so far; damage, critical and range are read here for the
/// combat code to use once it asks (see 接口需求).
/// </summary>
public static class ForkWeaponKind
{
    public const string Table = "fork_weapons";
    public const string KindField = "xWeaponType";
    public const int Unknown = -1;

    public static TwoDA? Sheet(World w) => w.Resources.TwoDA(Table) is { RowCount: > 0 } table ? table : null;

    /// <summary>Says in what clients are sent which fork_weapons row the item is (request 631: a firearm's looks go by it).</summary>
    public static OpenWinter.Net.ItemVisual Mark(World w, OpenWinter.Net.ItemVisual visual, Item item)
    {
        if (Row(w, item) is not (var row and >= 0 and < ushort.MaxValue)) return visual;
        var parts = new ushort[OpenWinter.Net.ItemVisual.WeaponRowAt + 1];
        Array.Copy(visual.ArmorParts, parts, Math.Min(visual.ArmorParts.Length, OpenWinter.Net.ItemVisual.WeaponRowAt));
        parts[OpenWinter.Net.ItemVisual.WeaponRowAt] = (ushort)(row + 1);
        visual.ArmorParts = parts;
        return visual;
    }

    public static int Row(World w, Item item)
    {
        if (Sheet(w) is not { } table) return Unknown;
        string said = item.Template.GetString(KindField, "").Trim();
        if (said.Length == 0)
        {
            if (!item.Template.Has(KindField)) return Unknown;
            int number = (int)item.Template.GetInt(KindField, Unknown);
            return number >= 0 && number < table.RowCount ? number : Unknown;
        }
        for (int row = 0; row < table.RowCount; row++)
            if (string.Equals(table.Get(row, "Label").Trim(), said, StringComparison.OrdinalIgnoreCase)) return row;
        return int.TryParse(said, out int index) && index >= 0 && index < table.RowCount ? index : Unknown;
    }

    /// <summary>The label of the weapon's row in fork_weapons.2da, or empty when it has none (request 586 item 3: fork_weaponuse may name it).</summary>
    public static string Label(World w, Item item) => Row(w, item) is var row && row != Unknown && Sheet(w) is { } table ? table.Get(row, "Label").Trim() : "";

    /// <summary>The base item the weapon is made as, or <see cref="Unknown"/>.</summary>
    public static int Borrow(World w, Item item) => Cell(w, Row(w, item), "Borrow");

    public static int WeightTenths(World w, Item item) => Cell(w, Row(w, item), "WeightTenths");

    public static int Cost(World w, Item item) => Cell(w, Row(w, item), "Cost");

    public static int CritRange(World w, Item item) => Cell(w, Row(w, item), "CritRange");

    public static int CritMult(World w, Item item) => Cell(w, Row(w, item), "CritMult");

    public static int RangeFeet(World w, Item item) => Cell(w, Row(w, item), "RangeFt");

    /// <summary>The weapon's damage text for a Medium (or Small) wielder, like "1d6" or "1d6/1d6"; empty when the book gives none.</summary>
    public static string Damage(World w, Item item, bool small = false)
    {
        int row = Row(w, item);
        if (row == Unknown || Sheet(w) is not { } table) return "";
        string cell = table.Get(row, small ? "DmgS" : "DmgM").Trim();
        return cell == "****" ? "" : cell;
    }

    /// <summary>
    /// The weapon's own inventory icon (接口 510): the optional <c>Icon</c> column of its row, lower case, when it names one; empty
    /// otherwise (no table, no <see cref="KindField"/>, no such column, <c>****</c>, or the classic rules). Whether the icon exists
    /// is for the caller to check, which then goes back to the borrowed base item's icon.
    /// </summary>
    public static string Icon(World w, Item item)
    {
        if (!ForkClassRules.Pnp(w)) return "";
        int row = Row(w, item);
        if (row == Unknown || Sheet(w) is not { } table || Array.IndexOf(table.Columns, "Icon") < 0) return "";
        string icon = table.Get(row, "Icon").Trim().ToLowerInvariant();
        return icon == "****" ? "" : icon;
    }

    public static string Name(World w, Item item)
    {
        int row = Row(w, item);
        if (row == Unknown || Sheet(w) is not { } table) return "";
        string name = table.Get(row, "Name").Trim();
        return name == "****" ? "" : name;
    }

    static int Cell(World w, int row, string column)
    {
        if (row == Unknown || Sheet(w) is not { } table || Array.IndexOf(table.Columns, column) < 0) return Unknown;
        string cell = table.Get(row, column).Trim();
        return cell.Length == 0 || cell == "****" ? Unknown
            : int.TryParse(cell, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int value) ? value : Unknown;
    }
}
