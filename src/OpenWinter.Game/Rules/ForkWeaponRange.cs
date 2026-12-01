using OpenWinter.Game.Combat;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Range increments (tabletop rules): each full increment between a shooter and its target is -2 to the attack.
/// fork_weaponrange.2da names the weapons that have one here: BaseItem, Feet. Weapons it doesn't name, and every weapon
/// under the classic rules (OW_RULES_CLASSIC), shoot as far as the engine lets them without a penalty.
/// </summary>
public static class ForkWeaponRange
{
    public const string Table = "fork_weaponrange";
    const float MetresPerFoot = 0.3048f;
    const int PenaltyPerIncrement = 2;

    /// <summary>A base item's range increment in metres; 0 when it has none (or the rules are classic).</summary>
    public static float Increment(World w, int baseItem)
    {
        if (baseItem < 0) return 0;
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0 || !ForkClassRules.Pnp(w)) return 0;
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "BaseItem", -1) == baseItem) return Math.Max(0, t.GetInt(i, "Feet", 0)) * MetresPerFoot;
        return 0;
    }

    /// <summary>What an attack's distance does to its roll: 0 or less.</summary>
    public static int AttackModifier(World w, AttackContext a)
    {
        if (!a.Ranged || a.Weapon is not { } weapon) return 0;
        float increment = Increment(w, weapon.BaseItem);
        return increment <= 0 ? 0 : -PenaltyPerIncrement * (int)(a.Distance / increment);
    }
}
