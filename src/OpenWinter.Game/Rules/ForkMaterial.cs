using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The special materials of the rulebooks (mithral, adamantine, darkwood, dragonhide, glassteel, …) as one table instead of
/// one hard-coded rule each. An item names its material in <see cref="MaterialField"/> (a row label of
/// <c>fork_material.2da</c>); the old integer local <c>OW_MITHRAL</c> = 1 still means "mithral" and is answered by the
/// table's <c>mithral</c> row when it has one, and by the built-in numbers when it has not.
/// <para>
/// Columns: <c>Label</c>, <c>Name</c>, <c>Light</c>, <c>Medium</c>, <c>Heavy</c>, <c>Shield</c> (price added to armour of that
/// weight class or to a shield), <c>Weapon</c> (price added to a weapon), <c>PerLb</c> (price added per pound to anything
/// else), <c>Hardness</c>, <c>HpInch</c>, <c>WeightPct</c> (100 = unchanged, 50 = half), <c>AsfCut</c> (arcane failure
/// points removed), <c>CheckCut</c> (check penalty points removed, never below none), <c>DexUp</c> (maximum Dexterity bonus
/// added; no cap stays no cap), <c>Lighter</c> (1 = armour counts as one weight class lighter), <c>Druid</c> (1 = not metal),
/// <c>Armor</c>, <c>Weap</c> (1 = may be made of it), <c>Note</c>. Request 508 (optional): <c>DimAsfCut</c> (more arcane failure points
/// removed while the wearer stands in dim light or darkness, <see cref="ForkLightLevel"/>), <c>SkillBonus</c> ("hide:2;movesilently:2",
/// unnamed bonuses while worn), <c>DimRegen</c> (hit points a round regained in dim light or darkness). Request 532 (optional): <c>DamageCut</c> (damage points a weapon of it does less per hit, never below 1 in all: alchemical silver 1). A column left as <c>****</c> means no change, so a table
/// may fill only what the book says. Classic rules ignore all of it, like mithral always did.
/// </para>
/// </summary>
public static class ForkMaterial
{
    public const string Table = "fork_material";
    public const string MaterialField = "xMaterial";
    /// <summary>A string local naming a table row (label), for an item made of the material in play (crafting, K2) rather than coming from a blueprint's <see cref="MaterialField"/>.</summary>
    public const string MaterialLocal = "OW_MATERIAL";
    public const int Unknown = -1;

    /// <summary>What a material does to the numbers; every field already resolved (no <c>****</c> left).</summary>
    public sealed record Effect(string Label, int AsfCut, int CheckCut, int DexUp, bool Lighter, int WeightPct, bool NotMetal);

    /// <summary>The built-in mithral, used for <c>OW_MITHRAL</c> when the module ships no table row for it.</summary>
    static readonly Effect BuiltInMithral = new("mithral", ForkMithral.AsfCut, ForkMithral.CheckCut, ForkMithral.DexBonus, true, 50, false);

    public static TwoDA? Sheet(World w) => w.Resources.TwoDA(Table) is { RowCount: > 0 } table ? table : null;

    /// <summary>The table row an item's material points at, or <see cref="Unknown"/>.</summary>
    public static int Row(World w, Item item)
    {
        if (Sheet(w) is not { } table) return Unknown;
        string said = item.Locals.Strings.GetValueOrDefault(MaterialLocal, "").Trim();
        if (said.Length == 0) said = item.Template.GetString(MaterialField, "").Trim();
        if (said.Length == 0 && item.Locals.Ints.GetValueOrDefault(ForkMithral.Local) == 1) said = "mithral";
        if (said.Length == 0) return Unknown;
        for (int row = 0; row < table.RowCount; row++)
            if (string.Equals(table.Get(row, "Label").Trim(), said, StringComparison.OrdinalIgnoreCase)) return row;
        return Unknown;
    }

    /// <summary>The effect of the item's material, or null for none (and always null under the classic rules).</summary>
    public static Effect? Of(World w, Item? item)
    {
        if (item == null || w.ClassicRules) return null;
        int row = Row(w, item);
        if (row != Unknown && Sheet(w) is { } table)
            return new Effect(table.Get(row, "Label").Trim(), Number(table, row, "AsfCut"), Number(table, row, "CheckCut"),
                Number(table, row, "DexUp"), Number(table, row, "Lighter") == 1, Number(table, row, "WeightPct", 100), Number(table, row, "Druid") == 1);
        return item.Locals.Ints.GetValueOrDefault(ForkMithral.Local) == 1 ? BuiltInMithral : null;
    }

    /// <summary>The price the material adds to an armour (by weight class 0 light, 1 medium, 2 heavy), shield or weapon, in gold.</summary>
    public static int PriceAdded(World w, Item item, string column, int pounds)
    {
        if (w.ClassicRules || Row(w, item) is var row && row == Unknown || Sheet(w) is not { } table) return 0;
        int flat = Number(table, row, column);
        return flat + Number(table, row, "PerLb") * Math.Max(0, pounds);
    }

    /// <summary>The masterwork surcharge of the book (PHB, DMG): armour and shields 150 gp, weapons 300 gp, ammunition 6 gp a piece.</summary>
    public const int MasterworkArmour = 150, MasterworkWeapon = 300, MasterworkAmmunition = 6;

    /// <summary>
    /// Request 481: the percentage the material puts on the item's normal price (<c>PriceMult</c>, 200 = twice; ****, 0 or below = 100, no change).
    /// It multiplies the base price of the item only, as the book words it ("twice the price of a normal weapon"); the flat sums of
    /// <see cref="PriceAdded"/> and the price of what is enchanted on it come on top. 100 for the classic rules.
    /// </summary>
    public static int PriceMultPct(World w, Item item)
    {
        if (w.ClassicRules || Row(w, item) is var row && row == Unknown || Sheet(w) is not { } table) return 100;
        int pct = Number(table, row, "PriceMult", 100);
        return pct <= 0 ? 100 : pct;
    }

    /// <summary>
    /// Request 481: <c>Masterwork</c> = 1 says the book's multiplier is of the masterwork item's price (dragonhide, chitin and wildwood armour
    /// "cost twice as much as masterwork armour of the type"): the masterwork surcharge is part of what is multiplied. Only when the item does
    /// not already carry the masterwork quality property, which prices it itself.
    /// </summary>
    public static bool MultiplyMasterwork(World w, Item item)
    {
        if (w.ClassicRules || Row(w, item) is var row && row == Unknown || Sheet(w) is not { } table || Number(table, row, "Masterwork") != 1) return false;
        foreach (var p in item.Properties) if (p.Type == QualityProperty && p.DurationType == Inventory.ItemRules.DurationPermanent) return false;
        return true;
    }

    /// <summary>Request 481: <c>MagicAdd</c>, gold more for the enchantment when the item carries a magical property (cold iron and kheferu: 2,000). 0 for the classic rules.</summary>
    public static int MagicAdd(World w, Item item)
    {
        if (w.ClassicRules || Row(w, item) is var row && row == Unknown || Sheet(w) is not { } table) return 0;
        return Math.Max(0, Number(table, row, "MagicAdd"));
    }

    const int QualityProperty = 86;

    /// <summary>Request 481: what an ammunition piece of this material costs more (<c>AmmoAdd</c>, gold a piece: adamantine 60, silver 2, ...). 0 for the classic rules.</summary>
    public static int AmmoAdd(World w, Item item)
    {
        if (w.ClassicRules || Row(w, item) is var row && row == Unknown || Sheet(w) is not { } table) return 0;
        return Math.Max(0, Number(table, row, "AmmoAdd"));
    }

    // ------------------------------------------------------------------ request 532 (alchemical silver)

    /// <summary>
    /// Damage points a weapon's material takes off each hit (<c>DamageCut</c>; alchemical silver 1, DMG p.284; the total of a blow is never below 1).
    /// The row is the item's <c>xMaterial</c> row, or else the row whose Label names the same words as the item's material property
    /// (iprp_matcost "Silver_Alchemical" = fork_material "alchemical_silver", the order of the words and the case don't matter). 0 for classic rules.
    /// </summary>
    public static int DamageCut(World w, Item? item)
    {
        if (item == null || w.ClassicRules || Sheet(w) is not { } table || Array.IndexOf(table.Columns, "DamageCut") < 0) return 0;
        int row = Row(w, item);
        if (row == Unknown && Combat.ForkSunder.Material(item) is > 0 and var made
            && w.Resources.TwoDA("iprp_matcost").Get(made, "Label") is { Length: > 0 } label)
        {
            string want = Words(label);
            for (int r = 0; r < table.RowCount && row == Unknown; r++)
                if (Words(table.Get(r, "Label")) == want) row = r;
        }
        return row == Unknown ? 0 : Math.Max(0, Number(table, row, "DamageCut"));
    }

    static string Words(string label) =>
        string.Join('_', label.Split(['_', ' ', '-'], StringSplitOptions.RemoveEmptyEntries).Select(x => x.ToLowerInvariant()).Order(StringComparer.Ordinal));

    // ------------------------------------------------------------------ request 508 (shadowsilk)

    /// <summary>Armour arcane failure points a material takes off while its wearer stands in dim light or darkness (<c>DimAsfCut</c>; 0 otherwise or on classic rules).</summary>
    public static int DimAsfCut(World w, Creature c, Item item)
    {
        if (w.ClassicRules || Row(w, item) is var row && row == Unknown || Sheet(w) is not { } table) return 0;
        int cut = Number(table, row, "DimAsfCut");
        return cut > 0 && ForkLightLevel.Dimly(w, c) ? cut : 0;
    }

    /// <summary>Hit points a worn item's material restores each round while the wearer stands in dim light or darkness (<c>DimRegen</c>).</summary>
    public static int DimRegen(World w, Creature c)
    {
        if (w.ClassicRules || Sheet(w) is not { } table || Array.IndexOf(table.Columns, "DimRegen") < 0) return 0;
        int total = 0;
        foreach (var item in c.Equipment.Values)
            if (Row(w, item) is var row && row != Unknown) total += Math.Max(0, Number(table, row, "DimRegen"));
        return total > 0 && ForkLightLevel.Dimly(w, c) ? total : 0;
    }

    /// <summary>
    /// The unnamed bonus to a skill the creature's worn items give by their material (<c>SkillBonus</c>: "skill:bonus;skill:bonus", the
    /// skill a skills.2da Label (case and spaces ignored, "hide", "MoveSilently") or a row number). Every worn item counts.
    /// </summary>
    public static int SkillBonus(World w, Creature c, int skill)
    {
        if (w.ClassicRules || Sheet(w) is not { } table || Array.IndexOf(table.Columns, "SkillBonus") < 0) return 0;
        int total = 0;
        foreach (var item in c.Equipment.Values)
        {
            if (Row(w, item) is var row && row == Unknown) continue;
            total += SkillPart(w, table.Get(row, "SkillBonus"), skill);
        }
        return total;
    }

    /// <summary>The bonus to <paramref name="skill"/> a "skill:bonus;skill:bonus" cell gives (request 508 materials, request 516 gear).</summary>
    public static int SkillPart(World w, string cell, int skill)
    {
        int total = 0;
        foreach (var part in cell.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int colon = part.IndexOf(':');
            if (colon <= 0 || !int.TryParse(part.AsSpan(colon + 1), out int bonus) || SkillOf(w, part[..colon]) != skill) continue;
            total += bonus;
        }
        return total;
    }

    static int SkillOf(World w, string name)
    {
        if (int.TryParse(name, out int row)) return row;
        var skills = w.Resources.TwoDA("skills");
        string want = new string(name.Where(char.IsLetterOrDigit).ToArray());
        for (int r = 0; r < skills.RowCount; r++)
            if (string.Equals(new string(skills.Get(r, "Label").Where(char.IsLetterOrDigit).ToArray()), want, StringComparison.OrdinalIgnoreCase)) return r;
        return -1;
    }

    static int Number(TwoDA table, int row, string column, int fallback = 0)
    {
        if (Array.IndexOf(table.Columns, column) < 0) return fallback;
        string cell = table.Get(row, column).Trim();
        return cell.Length == 0 || cell == "****" ? fallback
            : int.TryParse(cell, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int value) ? value : fallback;
    }
}
