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

    public static bool GhostTouch(Item? item) => item != null && item.Locals.Ints.GetValueOrDefault(GhostTouchLocal) != 0;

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
