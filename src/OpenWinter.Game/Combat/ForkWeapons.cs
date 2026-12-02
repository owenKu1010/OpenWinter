using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// What a weapon is to the maneuvers (tabletop rules): how its wielder holds it, and fork_weaponuse.2da (BaseItem, Trip,
/// Disarm, Drop, TwoHand): whether it can trip, its bonus on opposed rolls to disarm, and whether a tripper who would be tripped
/// in turn can drop it instead; TwoHand is read by <see cref="TwoHandedWeapons.Larger"/>. This is the one place that answers; a weapon with a rule of its own is added here.
/// </summary>
public static class ForkWeapons
{
    /// <summary>
    /// Light, one-handed or two-handed for this wielder; bare hands are light. <paramref name="otherEnd"/> is a double
    /// weapon's second end, which is light to a wielder of both.
    /// </summary>
    public static ForkSunder.Grip GripOf(World w, Creature wielder, Item? weapon, bool otherEnd = false)
    {
        if (weapon == null || otherEnd || ForkWeaponRange.OneHanded(w, weapon.BaseItem)) return ForkSunder.Grip.Light;
        var t = w.Resources.TwoDA("baseitems");
        if (TwoHandedWeapons.NeedsBothHands(w, weapon.BaseItem, wielder.Size, TwoHandedWeapons.UsesMonkeyGrip(w, wielder))) return ForkSunder.Grip.TwoHanded;
        return t.GetInt(weapon.BaseItem, "WeaponSize") >= wielder.Size ? ForkSunder.Grip.OneHanded : ForkSunder.Grip.Light;
    }

    static int Use(World w, Item? weapon, string column)
    {
        if (weapon == null) return 0;
        var t = w.Resources.TwoDA("fork_weaponuse");
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "BaseItem", -1) == weapon.BaseItem) return t.GetInt(i, column, 0);
        return 0;
    }

    public static bool Trips(World w, Item? weapon) => Use(w, weapon, "Trip") == 1;
    public static int DisarmBonus(World w, Item? weapon) => Use(w, weapon, "Disarm");
    public static bool DropsToStayUp(World w, Item? weapon) => Use(w, weapon, "Drop") == 1;

    /// <summary>A weapon of melee: held, not shot or thrown.</summary>
    public static bool IsMelee(World w, Item weapon)
    {
        var t = w.Resources.TwoDA("baseitems");
        return t.GetInt(weapon.BaseItem, "WeaponType") != 0 && t.IsEmpty(weapon.BaseItem, "RangedWeapon");
    }

    /// <summary>
    /// fork_stable.2da (Race, Feat, Bonus, Overrun): the bonus on the checks against being tripped, overrun or bull rushed
    /// of a creature with more than two legs or otherwise stable: the best that applies, by race or feat. A row with
    /// Overrun 0 doesn't count against an overrun (the dwarf's stability is against bull rushes and trips alone).
    /// </summary>
    public static int Stability(World w, Creature c, bool overrun = false)
    {
        // Four legs steady nobody in the air.
        if (CreatureRules.IsFlying(c)) return 0;
        var t = w.Resources.TwoDA("fork_stable");
        int best = 0;
        for (int i = 0; i < t.RowCount; i++)
            if (overrun && t.GetInt(i, "Overrun", 1) == 0) continue;
            else if (t.GetInt(i, "Race", -1) == c.Race && !t.IsEmpty(i, "Race")
                || t.GetInt(i, "Appearance", -1) is >= 0 and var look && c.AppearanceType == look
                || t.GetInt(i, "Feat", -1) is >= 0 and var feat && CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) best = Math.Max(best, t.GetInt(i, "Bonus", 4));
        return best;
    }
}
