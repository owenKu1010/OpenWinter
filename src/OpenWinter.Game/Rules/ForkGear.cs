using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The pieces of gear the rulebooks bolt onto other gear. The core book gives three (SRD "Armor Spikes", "Shield
/// Spikes", "Gauntlet, Locked"):
/// <list type="bullet">
/// <item>Armour spikes: five pounds, 10 gp, and a point of piercing damage when the wearer grapples or body-checks.</item>
/// <item>Shield spikes: five pounds, 10 gp, and a point of piercing damage on a shield bash. A shield cannot carry spikes
/// and be used as armour spikes at the same time, which is what carrying only one shield already means.</item>
/// <item>A locked gauntlet: five pounds, 8 gp; the weapon in that hand cannot be knocked out of it, and the hand is spent
/// (it can hold the weapon and nothing else), which is why taking it off takes a full-round action.</item>
/// </list>
/// The supplements add a dozen more, and they are the same shape: a thing bolted onto armour or a shield that costs a
/// little gold and usually some weight. They live in <c>fork_gear.2da</c>, and an item says which one it carries in
/// <see cref="GearField"/>. Only the weight and the price of those are applied so far; what each one does is written in
/// the table's <c>Note</c> column for whoever wires it up.
/// <para>
/// A module that ships neither the fields nor the table is unaffected.
/// </para>
/// </summary>
public static class ForkGear
{
    /// <summary>Set on armour or a shield that carries spikes.</summary>
    public const string SpikesField = "xSpikes";

    /// <summary>Set on a gauntlet that locks around the weapon.</summary>
    public const string LockedField = "xLockedGauntlet";

    /// <summary>Weight the spikes add, in tenths of a pound (five pounds).</summary>
    public const int SpikesTenths = 50;

    /// <summary>The extra piercing damage spikes deal, per blow.</summary>
    public const int SpikesDamage = 1;

    /// <summary>Weight a locked gauntlet has that a plain one has not, in tenths of a pound.</summary>
    public const int LockedTenths = 50;

    /// <summary>The module table of the bolt-on gear the supplements add.</summary>
    public const string Table = "fork_gear";

    /// <summary>The item field naming which supplement gear it carries: a row label.</summary>
    public const string GearField = "xGear";

    /// <summary>Returned where neither the item nor the table knows the answer.</summary>
    public const int Unknown = -1;

    /// <summary>The table, or null when the module ships none.</summary>
    public static TwoDA? Sheet(World w) => w.Resources.TwoDA(Table) is { RowCount: > 0 } table ? table : null;

    /// <summary>The table row describing the gear this item carries, or <see cref="Unknown"/>.</summary>
    public static int Row(World w, GffStruct template)
    {
        if (Sheet(w) is not { } table) return Unknown;
        string said = template.GetString(GearField, "").Trim();
        if (said.Length == 0) return Unknown;
        for (int row = 0; row < table.RowCount; row++)
            if (string.Equals(table.Get(row, "Label").Trim(), said, StringComparison.OrdinalIgnoreCase)) return row;
        return Unknown;
    }

    /// <summary>
    /// What the gear adds to the item's weight, in tenths of a pound: spikes are five pounds, and the table's own
    /// <c>Weight</c> column covers the rest. Zero when it carries nothing.
    /// </summary>
    public static int ExtraWeightTenths(World w, GffStruct template)
    {
        int extra = Spiked(template) ? SpikesTenths : 0;
        int row = Row(w, template);
        if (row == Unknown || Sheet(w) is not { } table) return extra;
        return extra + Math.Max(0, table.GetInt(row, "Weight", 0));
    }

    /// <summary>What the gear adds to the item's price, in gold. Zero when it carries nothing.</summary>
    public static int ExtraCost(World w, GffStruct template)
    {
        int row = Row(w, template);
        if (row == Unknown || Sheet(w) is not { } table) return 0;
        return Math.Max(0, table.GetInt(row, "Cost", 0));
    }

    /// <summary>The table's name for the gear ("迷彩"), empty when it names none.</summary>
    public static string Name(World w, GffStruct template)
    {
        int row = Row(w, template);
        if (row == Unknown || Sheet(w) is not { } table) return "";
        string name = table.Get(row, "Name").Trim();
        return name == "****" ? "" : name;
    }

    public static bool Spiked(GffStruct template) => template.GetInt(SpikesField, 0) != 0;

    public static bool Spiked(Item? item) => item != null && Spiked(item.Template);

    /// <summary>Its armour carries spikes.</summary>
    public static bool WearingArmourSpikes(Creature c) =>
        c.Equipment.TryGetValue(EquipSlot.Chest, out var armour) && Spiked(armour);

    /// <summary>Its shield carries spikes.</summary>
    public static bool CarryingShieldSpikes(Creature c) =>
        c.Equipment.TryGetValue(EquipSlot.LeftHand, out var shield) && Spiked(shield);

    public static bool Locked(GffStruct template) => template.GetInt(LockedField, 0) != 0;

    public static bool Locked(Item? item) => item != null && Locked(item.Template);

    /// <summary>Its gauntlet is locked: the weapon in that hand cannot be disarmed.</summary>
    public static bool LockedHand(Creature c) =>
        c.Equipment.TryGetValue(EquipSlot.Arms, out var gauntlet) && Locked(gauntlet);
}
