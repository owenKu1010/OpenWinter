using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Double weapons whose two ends differ (tabletop rules: a gnome hooked hammer's hammer does 1d8 bludgeoning, x3, its hook
/// 1d6 piercing, x4). fork_weaponends.2da names them, one row for each end and wielder size: BaseItem, Size (the smallest
/// CREATURE_SIZE_* the row is for; the smallest row also serves smaller wielders), End (0 the main hand's, 1 the off
/// hand's), NumDice, Die, CritMult and Type (a baseitems WeaponType). A weapon that isn't double uses its End 0 rows, so a
/// table can give it dice by its wielder's size (a hand crossbow 1d4, 1d3 for a small wielder). Everything else, and every
/// weapon under the classic rules (OW_RULES_CLASSIC), is as baseitems.2da has it.
/// </summary>
public static class ForkWeaponEnds
{
    public const string Table = "fork_weaponends";

    /// <summary>The statistics of the end this attack strikes with.</summary>
    public static WeaponStats Of(AttackContext a, WeaponStats s) => Of(a.World, SoulknifeRules.Sized(a, SoulbowRules.Sized(a, s)), a.Attacker.WieldSize, OtherEnd(a.Attacker, a.OffHand, a.ExtraAttack));

    /// <summary>The same for a wielder of some size and one end of its weapon.</summary>
    public static WeaponStats Of(World w, WeaponStats s, int size, bool otherEnd)
    {
        if (s.BaseItem < 0 || s.Unarmed || s.Creature) return s;
        if (s.KindRow >= 0) return ForkWeaponStats.ForEnd(w, s, size, otherEnd);   // request 480: the weapon's own row, not its borrowed base item's
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0 || !ForkClassRules.Pnp(w)) return s;
        int end = otherEnd && s.IsDouble ? 1 : 0, best = -1, bestSize = 0;
        for (int i = 0; i < t.RowCount; i++)
        {
            if (t.GetInt(i, "BaseItem", -1) != s.BaseItem || t.GetInt(i, "End", -1) != end) continue;
            int rowSize = t.GetInt(i, "Size", 0);
            // The largest size the wielder reaches; failing that, the smallest there is.
            bool better = best < 0 || (rowSize <= size ? bestSize > size || rowSize > bestSize : bestSize > size && rowSize < bestSize);
            if (better) (best, bestSize) = (i, rowSize);
        }
        return best < 0 ? s : s with
        {
            NumDice = t.GetInt(best, "NumDice", s.NumDice),
            Die = t.GetInt(best, "Die", s.Die),
            CritMult = Math.Max(1, t.GetInt(best, "CritMult", s.CritMult)),
            Type = t.GetInt(best, "Type", s.Type),
        };
    }

    /// <summary>
    /// Which end an attack strikes with, as <see cref="ForkClassRules.EndProperties"/> has it for the properties: the off
    /// hand's, or an extra attack's while the creature's local OW_END is 1.
    /// </summary>
    static bool OtherEnd(Creature c, bool offHand, bool extra) =>
        offHand || (extra && c.Locals.Ints.GetValueOrDefault(ForkClassRules.EndLocal) == 1);

    /// <summary>Both ends of a weapon whose ends differ, for showing them; null for any other weapon.</summary>
    public static (WeaponStats First, WeaponStats Other)? Both(World w, WeaponStats s, int size)
    {
        if (!s.IsDouble) return null;
        var first = Of(w, s, size, false);
        var other = Of(w, s, size, true);
        return ReferenceEquals(first, s) && ReferenceEquals(other, s) ? null : (first, other);
    }
}
