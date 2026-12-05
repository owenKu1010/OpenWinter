using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The three pieces of gear the rulebook bolts onto other gear (SRD "Armor Spikes", "Shield Spikes", "Gauntlet, Locked"):
/// <list type="bullet">
/// <item>Armour spikes: five pounds, 10 gp, and a point of piercing damage when the wearer grapples or body-checks.</item>
/// <item>Shield spikes: five pounds, 10 gp, and a point of piercing damage on a shield bash. A shield cannot carry spikes
/// and be used as armour spikes at the same time, which is what carrying only one shield already means.</item>
/// <item>A locked gauntlet: five pounds, 8 gp; the weapon in that hand cannot be knocked out of it, and the hand is spent
/// (it can hold the weapon and nothing else), which is why taking it off takes a full-round action.</item>
/// </list>
/// <para>
/// No table here: the book gives one kind of each. An item says it has spikes in <see cref="SpikesField"/>, or is a locked
/// gauntlet in <see cref="LockedField"/>, in its own template, so a module that ships none is unaffected.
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
