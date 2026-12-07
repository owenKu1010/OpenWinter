using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Request 632, armour spikes as an off-hand attack (tabletop rules; PHB p.123 "Spiked Armor"): while the wearer's local
/// <see cref="Local"/> is not 0, spiked armour is a light martial piercing weapon of the off hand (1d6, 1d4 for a Small wearer,
/// x2), taken with the penalties of fighting with two weapons. It needs no hand, so a shield does not stop it; a weapon or a
/// bashing shield in the off hand comes first. The armour's own AC enhancement adds nothing to the attack.
/// </summary>
public static class ForkArmorSpikes
{
    public const string Local = "OW_ARMOR_SPIKES";
    public const int ArmourBaseItem = 16;

    /// <summary>Request 638: the player's own switch, an action mode (not one of the exclusive combat modes) that sets <see cref="Local"/>.</summary>
    public const int Mode = 102;

    public static bool HasMode(World w, Creature c) => Is(w, c.Equipment.GetValueOrDefault(EquipSlot.Chest));

    public static bool ModeOn(Creature c) => c.Locals.Ints.GetValueOrDefault(Local) != 0;

    /// <summary>Switching on needs the spiked armour on; switching off is always allowed.</summary>
    public static bool SetMode(World w, Creature c, bool on)
    {
        if (on && !HasMode(w, c)) return false;
        if (on == ModeOn(c)) return true;
        if (on) c.Locals.Ints[Local] = 1;
        else c.Locals.Ints.Remove(Local);
        c.Locals.Touch(Local);
        w.MarkChanged(c);
        Requests.AbilityRequests.NotifyMode(w, c, Mode, on);
        w.System<Requests.AbilitiesFeed>().Soon(c);
        return true;
    }

    /// <summary>The armour's int: the enhancement bonus enchanted into the spikes themselves (PHB: spikes are enchanted apart from the armour).</summary>
    public const string EnhanceLocal = "OW_SPIKE_ENHANCE";

    /// <summary>Spiked armour, which reads as a weapon.</summary>
    public static bool Is(World w, Item? item) => item != null && item.BaseItem == ArmourBaseItem && !w.ClassicRules && ForkGear.Spiked(item);

    /// <summary>The armour to attack with in the off hand, or null.</summary>
    public static Item? OffHand(World w, Creature c) =>
        c.Locals.Ints.GetValueOrDefault(Local) != 0 && c.Equipment.GetValueOrDefault(EquipSlot.Chest) is { } armour && Is(w, armour) ? armour : null;

    /// <summary>Its figures: the die is a Medium wearer's, scaled by size like a shield's bash (<see cref="ForkShieldBash.Dice"/>).</summary>
    public static WeaponStats Stats() => new()
    {
        BaseItem = ArmourBaseItem, Wield = ForkShieldBash.WieldShield, NumDice = 1, Die = 6, Type = 1, CritThreat = 1, CritMult = 2,
        ProficiencyFeats = new[] { ForkShieldBash.FeatMartialWeapons },
    };
}
