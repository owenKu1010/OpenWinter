using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Incorporeal creatures and ghost touch weapons (request 165; MM p.310 "Incorporeal Subtype", DMG p.225 "Ghost Touch").
/// A creature is incorporeal when its local int <see cref="Local"/> is 1, or its appearance.2da row has ForkIncorporeal
/// 1 (the local at -1 says it isn't, whatever the row). A weapon blow on one, from a creature that isn't incorporeal
/// itself: a nonmagical weapon (no enhancement bonus) passes through; a magic one deals nothing half the time. A ghost
/// touch weapon (item local int <see cref="GhostTouchLocal"/> 1; for a missile, the bow or the arrow; or a Kensai's signature
/// weapon with that power, in its owner's hands) strikes as usual.
/// Tabletop rules only.
/// </summary>
public static class ForkIncorporeal
{
    /// <summary>Creature local int: 1 incorporeal, -1 never (whatever its appearance says).</summary>
    public const string Local = "OW_INCORPOREAL";
    /// <summary>Item local int 1: a ghost touch weapon or missile.</summary>
    public const string GhostTouchLocal = "OW_GHOST_TOUCH";
    public const string Column = "ForkIncorporeal";

    public static bool Is(World w, Creature c)
    {
        int own = c.Locals.Ints.GetValueOrDefault(Local);
        if (own != 0) return own > 0;
        return w.Resources.TwoDA("appearance").GetInt(c.AppearanceType, Column, 0) == 1;
    }

    /// <summary>Request 165: an incorporeal creature passes through walls and closed doors (MM p.310), by the ethereal ground; tabletop rules only.</summary>
    public static bool Passes(World w, Creature c) => ForkClassRules.Pnp(w) && Is(w, c);

    public static bool GhostTouch(Item? item) => item != null && item.Locals.Ints.GetValueOrDefault(GhostTouchLocal) != 0;

    /// <summary>
    /// Request 165: damage from a spell or other corporeal source aimed at an incorporeal creature: half the time it does none
    /// of its corporeal part (MM p.310). Positive and negative energy and force (DAMAGE_TYPE_MAGICAL) always count. The roll is
    /// made once for the whole effect. Returns the damage to deal (the same table when nothing is turned away).
    /// </summary>
    public static IReadOnlyDictionary<int, int> Corporeal(World w, Creature target, GameObject? from, int spellId, IReadOnlyDictionary<int, int> byType)
    {
        if (spellId < 0 || !ForkClassRules.Pnp(w) || !Is(w, target) || from is Creature c && Is(w, c)) return byType;
        const int Exempt = CombatK.DamagePositive | CombatK.DamageNegative | CombatK.DamageMagical;
        if (!byType.Any(kv => kv.Value > 0 && (kv.Key & Exempt) == 0)) return byType;
        if (w.System<CombatSystem>().Dice.Roll(100) > 50) return byType;
        return byType.ToDictionary(kv => kv.Key, kv => (kv.Key & Exempt) == 0 ? 0 : kv.Value);
    }

    /// <summary>Why this weapon blow goes through the target, or null when it lands.</summary>
    public static string? Misses(World w, AttackContext a, IDice dice)
    {
        if (!ForkClassRules.Pnp(w) || a.Target is not Creature t || !Is(w, t) || Is(w, a.Attacker)) return null;
        if (GhostTouch(a.Weapon) || GhostTouch(a.Ammo) || KensaiRules.GhostTouches(a)) return null;
        // A magic bow's arrows count as magic too, and so do arrows with an enhancement of their own.
        bool magic = w.System<CombatSystem>().Rules is CreatureCombatRules r
            && (r.Enhancement(a) > 0 || a.Ammo?.Properties.Any(p => p.Valid && p.Type == CombatK.IpEnhancement && p.CostTableValue > 0) == true);
        if (!magic) return "Incorporeal: immune to nonmagical weapons";
        return dice.Roll(100) <= 50 ? "Incorporeal: 50%" : null;
    }
}
