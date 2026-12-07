using System.Numerics;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Areas;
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


    /// <summary>Request 672 (MM p.117 Ghostly Equipment; fork_template GhostGear): creature local int 1: what it wears and carries is as incorporeal as it is.</summary>
    public const string GhostGearLocal = "OW_GHOST_GEAR";

    /// <summary>Whether the creature's equipment is ghostly now (it has the local and is incorporeal).</summary>
    public static bool GhostGear(World w, Creature c) => c.Locals.Ints.GetValueOrDefault(GhostGearLocal) != 0 && ForkClassRules.Pnp(w) && Is(w, c);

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
        // request 672: a ghostly weapon against the material: nonmagical ones pass through, magic ones half the time, ghost touch ones strike
        if (a.Target is Creature solid && GhostGear(w, a.Attacker) && !Is(w, solid) && !a.CreatureWeapon && a.Weapon != null
            && w.System<CombatSystem>().Rules is CreatureCombatRules ghostly && ghostly.IsWeapon(a.Weapon))
        {
            if (GhostTouch(a.Weapon) || Rules.ForkMaterialMore.GhostTouch(w, a.Weapon)) return null;
            if (ghostly.Enhancement(a) <= 0) return "Ghostly weapon: passes through";
            return dice.Roll(100) <= 50 ? "Ghostly weapon: 50%" : null;
        }
        if (!ForkClassRules.Pnp(w) || a.Target is not Creature t || !Is(w, t) || Is(w, a.Attacker)) return null;
        if (GhostTouch(a.Weapon) || GhostTouch(a.Ammo) || KensaiRules.GhostTouches(a)) return null;
        if (Rules.ForkMaterialMore.GhostTouch(w, a.Weapon) || Rules.ForkMaterialMore.GhostTouch(w, a.Ammo)) return null;   // request 581: serren
        bool relicClaw = a.Weapon?.Locals.Ints.GetValueOrDefault(Rules.ForkRelicEffects.ClawLocal) == 1;   // request 651
        if (relicClaw && Rules.ForkRelicEffects.Has(w, a.Attacker, "Claws_GhostTouch")) return null;
        // A magic bow's arrows count as magic too, and so do arrows with an enhancement of their own.
        bool magic = relicClaw || w.System<CombatSystem>().Rules is CreatureCombatRules r
            && (r.Enhancement(a) > 0 || a.Ammo?.Properties.Any(p => p.Valid && p.Type == CombatK.IpEnhancement && p.CostTableValue > 0) == true);
        if (!magic) return "Incorporeal: immune to nonmagical weapons";
        if (ForkBonuses.IgnoresIncorporealMiss(w, a.Attacker)) return null;
        return dice.Roll(100) <= 50 ? "Incorporeal: 50%" : null;
    }

    /// <summary>
    /// Request 165 (MM p.310: an incorporeal creature can pass through solid objects, but not force effects): whether it
    /// ignores walls, closed doors and placeables when it moves (tabletop rules only). It crosses the area as the ethereal do
    /// (<see cref="ForkPlaneLayer.CrossesWalls"/>); force objects (<see cref="ForkPlaneLayer.Force"/>) still stop it.
    /// </summary>
    public static bool Passes(World w, Creature c) => c.Area != null && ForkClassRules.Pnp(w) && Is(w, c);

    /// <summary>Whether the point lies inside a wall or a closed door: the ethereal view lets a creature float there, the flier's does not.</summary>
    public static bool InWall(World w, Area area, Vector3 p)
    {
        var ethereal = ForkPlaneLayer.EtherealGround(w, area);
        return ethereal.GroundHeight(p.X, p.Y, p.Z, CreatureRules.FlyStep) != null && area.Walkmesh.Flying.GroundHeight(p.X, p.Y, p.Z, CreatureRules.FlyStep) == null;
    }

    sealed class Spot { public Vector3 Safe; public bool Known; }
    static readonly ConditionalWeakTable<Creature, Spot> LastSafe = new();
    /// <summary>How far (metres) from a creature stopped inside a wall the nearest open spot is looked for: a thick wall.</summary>
    public const float SettleRadius = 4f;

    /// <summary>
    /// An incorporeal creature that has stopped (not mid-move) may not stay inside a wall: it is moved to the nearest open spot
    /// within <see cref="SettleRadius"/>, else back to the last open spot it stood on; when there is none it stays out of the wall
    /// by being left where it is (a creature that never stood on open ground can't be helped). Called from Movement.Step.
    /// Returns whether it was moved.
    /// </summary>
    public static bool Settle(World w, Creature c)
    {
        if (c.Area is not { } area || !Passes(w, c)) return false;
        var memo = LastSafe.GetOrCreateValue(c);
        if (!InWall(w, area, c.Position)) { memo.Safe = c.Position; memo.Known = true; return false; }
        Vector3? spot = null;
        const int rings = 16;
        for (float r = 0.5f; r <= SettleRadius && spot == null; r += 0.5f)
            for (int k = 0; k < rings && spot == null; k++)
            {
                float a = MathF.Tau * k / rings;
                float x = c.Position.X + r * MathF.Cos(a), y = c.Position.Y + r * MathF.Sin(a);
                if (area.Walkmesh.Flying.GroundHeight(x, y, c.Position.Z, CreatureRules.FlyStep) is { } z && !InWall(w, area, new Vector3(x, y, z)))
                    spot = new Vector3(x, y, z);
            }
        if (spot == null && memo.Known) spot = memo.Safe;
        if (spot is not { } to) return false;
        c.Position = to;
        area.CreatureGrid.Update(c);
        w.MarkChanged(c);
        memo.Safe = to; memo.Known = true;
        return true;
    }
}
