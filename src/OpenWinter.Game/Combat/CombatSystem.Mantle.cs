using OpenWinter.Game.Rules;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Three switches for scripts that a psionic mantle's powers set and clear (Complete Psionic; both rule sets):
/// <list type="bullet">
/// <item>request 237, "Subdual Strike": the local int <see cref="NonlethalWeaponLocal"/> = 1 on a weapon makes all the damage of its
/// hits nonlethal, as a merciful weapon's; on a creature, the same for its natural weapons and bare hands;</item>
/// <item>request 238, "Perfect Riposte": a creature with the local int <see cref="RiposteLocal"/> = 1, once a round, makes an attack of
/// opportunity against one it threatens whose melee attack on it missed (within its attacks of opportunity; a creature that
/// threatens nothing, no melee weapon in hand, makes none);</item>
/// <item>request 243, "Living Arrow": with the local int <see cref="LivingArrowLocal"/> = 1 on a creature, the first ranged attack it
/// makes each round ignores cover and concealment, walls and total concealment included.</item>
/// </list>
/// </summary>
public sealed partial class CombatSystem
{
    public const string NonlethalWeaponLocal = "OW_NONLETHAL_WEAPON";
    public const string RiposteLocal = "OW_RIPOSTE";
    public const string LivingArrowLocal = "OW_LIVING_ARROW";

    readonly Dictionary<uint, double> _perfectRiposte = new();
    readonly Dictionary<uint, (double Start, int Used)> _livingArrow = new();
    public const string LivingArrowEvent = "OW_ON_LIVING_ARROW", LivingArrowEndEvent = "OW_ON_LIVING_ARROW_END";

    /// <summary>
    /// Whether this blow's damage is all nonlethal: a local int on the weapon or on the creature, or a weapon that is
    /// nonlethal by nature (fork_weaponuse Nonlethal — a sap, a whip, bolas, a net; PHB p.113).
    /// </summary>
    public static bool NonlethalWeapon(World w, AttackContext a) =>
        a.Weapon != null && !a.CreatureWeapon
            ? a.Weapon.Locals.Ints.GetValueOrDefault(NonlethalWeaponLocal) != 0 || ForkWeapons.Nonlethal(w, a.Weapon)
            : a.Attacker.Locals.Ints.GetValueOrDefault(NonlethalWeaponLocal) != 0;

    /// <summary>Once a round: true when <paramref name="id"/> has not been used in the last round, and marks it used.</summary>
    bool OncePerRound(Dictionary<uint, double> used, uint id)
    {
        if (used.TryGetValue(id, out double last) && _world.Time - last < RoundSeconds) return false;
        used[id] = _world.Time;
        return true;
    }

    /// <summary>Whether the shooter, the weapon or the ammunition makes living arrows (request 781: they need no line of sight).</summary>
    static bool LivingArrowAt(Creature shooter, Item? weapon, Item? ammo) =>
        shooter.Locals.Ints.GetValueOrDefault(LivingArrowLocal) > 0 || (weapon?.Locals.Ints.GetValueOrDefault(LivingArrowLocal) ?? 0) > 0
        || (ammo?.Locals.Ints.GetValueOrDefault(LivingArrowLocal) ?? 0) > 0;

    /// <summary>The first shot of a round of a creature with <see cref="LivingArrowLocal"/>.</summary>
    /// <summary>
    /// Request 565 item 5 and 578 item 1: the local int is how many shots a round it covers (1 as before; Living Arrow augmented: one more for each 3 points).
    /// </summary>
    bool TakeLivingArrow(Creature shooter, Item? weapon = null, Item? ammo = null)
    {
        // Request 706: the same int on the weapon or the ammunition.
        int n = Math.Max(shooter.Locals.Ints.GetValueOrDefault(LivingArrowLocal),
            Math.Max(weapon?.Locals.Ints.GetValueOrDefault(LivingArrowLocal) ?? 0, ammo?.Locals.Ints.GetValueOrDefault(LivingArrowLocal) ?? 0));
        if (n <= 0) return false;
        _livingArrow.TryGetValue(shooter.Id, out var entry);
        if (_world.Time - entry.Start >= RoundSeconds) entry = (_world.Time, 0);
        if (entry.Used >= n) { _livingArrow[shooter.Id] = entry; return false; }
        _livingArrow[shooter.Id] = (entry.Start, entry.Used + 1);
        return true;
    }

    /// <summary>After a melee attack missed: the target's perfect riposte, if it has one left this round.</summary>
    void PerfectRiposte(AttackOutcome o)
    {
        var a = o.Context;
        if (o.Hit || a.Ranged || a.Kind == AttackKind.Touch || a.Target is not Creature t || t == a.Attacker) return;
        if (t.Locals.Ints.GetValueOrDefault(RiposteLocal) == 0 || HitPoints.IsDead(t) || HitPoints.IsDead(a.Attacker)) return;
        if (_perfectRiposte.TryGetValue(t.Id, out double last) && _world.Time - last < RoundSeconds) return;
        if (!Threatens(t, a.Attacker)) return;
        if (AttackOfOpportunity(t, a.Attacker) != null) _perfectRiposte[t.Id] = _world.Time;
    }
}
