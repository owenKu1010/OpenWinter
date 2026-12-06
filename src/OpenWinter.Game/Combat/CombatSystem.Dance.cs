using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Dancing weapons (request 165; DMG p.225 "Dancing"). A weapon with the item local int <see cref="DancingLocal"/> N (N rounds,
/// 4 in the book) can be loosed: it leaves the wielder's hand (the wielder acts freely), fights on its own for N rounds, one
/// attack a round with the wielder's attack bonus, at the foe the wielder is fighting, then flies back to the wielder's main hand
/// (or the pack when the hand is taken). It also ends early when the wielder dies or leaves the area (the weapon stays where it lies).
/// Activated by <see cref="DanceStart"/> (a script's use of the item, OW_DanceStart). Tabletop rules only.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Item local int: how many rounds the weapon dances (4 in the DMG); 0 or none is not a dancing weapon.</summary>
    public const string DancingLocal = "OW_DANCING";
    /// <summary>Item local int: rounds still to dance (kept while it is loose), and who loosed it (object id).</summary>
    public const string DancingLeftLocal = "OW_DANCING_LEFT", DancingOwnerLocal = "OW_DANCING_OWNER";
    public const int DanceStarted = 1, DanceOldRules = 0, DanceNotDancing = -1, DanceNoWeapon = -2, DanceAlready = -3;

    /// <summary>Whether the weapon is dancing right now.</summary>
    public static bool IsDancing(Item? weapon) => weapon != null && weapon.Locals.Ints.GetValueOrDefault(DancingLeftLocal) > 0;

    /// <summary>
    /// <paramref name="c"/> looses the dancing weapon <paramref name="weapon"/> (in a hand): it drops from the hand to the wielder's
    /// feet and attacks by itself every round. 1 started, 0 classic rules, -1 not a dancing weapon, -2 not in a hand, -3 already loose.
    /// </summary>
    public int DanceStart(Creature c, Item weapon)
    {
        if (!ForkClassRules.Pnp(_world)) return DanceOldRules;
        int rounds = weapon.Locals.Ints.GetValueOrDefault(DancingLocal);
        if (rounds <= 0) return DanceNotDancing;
        if (IsDancing(weapon)) return DanceAlready;
        if (c.Area == null || InventorySystem.SlotOf(c, weapon) < 0) return DanceNoWeapon;
        if (!_world.Inventory.Drop(weapon, new Location(c.Area.Id, c.Position, 0), c)) return DanceNoWeapon;
        weapon.Locals.Ints[DancingLeftLocal] = rounds;
        weapon.Locals.Ints[DancingOwnerLocal] = (int)c.Id;
        _world.After(RoundSeconds, () => DanceRound(weapon));
        return DanceStarted;
    }

    /// <summary>
    /// One round of a loose weapon: it attacks the wielder's foe (the target of the wielder's attack order, in the same area
    /// within 30 feet of the wielder) as the wielder would with it, then the dance counts down and, at the end, the weapon returns.
    /// Returns the attack's outcome, or null when it made none.
    /// </summary>
    public AttackOutcome? DanceRound(Item weapon)
    {
        if (weapon.IsDestroyed || !IsDancing(weapon)) return null;
        var c = _world.Get((uint)weapon.Locals.Ints.GetValueOrDefault(DancingOwnerLocal)) as Creature;
        if (c == null || c.IsDestroyed || HitPoints.IsDead(c) || c.Area == null || weapon.Area != c.Area) { DanceEnd(weapon, null); return null; }
        AttackOutcome? result = null;
        uint id = AttemptedTarget(c);
        if (id == GameObject.InvalidId) id = SwingTargetOf(c);
        if (_world.Get(id) is GameObject target && target != c && !target.IsDestroyed && target.Area == c.Area && !HitPoints.IsDead(target)
            && Distance2(c, target) <= 30f * CreatureRules.FeetToMeters + Radius(c) + (target is Creature tc ? Radius(tc) : 0))
        {
            if (target is Creature foe) BeginHostility(c, foe);
            var a = Rules.Context(c, target, weapon, false, Dice);
            a.NoAmmo = true;
            result = Resolve(a, 1f);
        }
        int left = weapon.Locals.Ints[DancingLeftLocal] - 1;
        if (left > 0) { weapon.Locals.Ints[DancingLeftLocal] = left; _world.After(RoundSeconds, () => DanceRound(weapon)); }
        else DanceEnd(weapon, c);
        return result;
    }

    /// <summary>The dance is over: the weapon returns to the wielder's main hand, or the pack when the hand is taken (stays where it lies when there is no wielder).</summary>
    void DanceEnd(Item weapon, Creature? c)
    {
        weapon.Locals.Ints.Remove(DancingLeftLocal);
        weapon.Locals.Ints.Remove(DancingOwnerLocal);
        if (c == null || c.IsDestroyed || HitPoints.IsDead(c) || weapon.IsDestroyed) return;
        if (_world.Inventory.MoveTo(weapon, c, c, force: true) is { } held && !c.Equipment.ContainsKey(EquipSlot.RightHand))
            _world.Inventory.Equip(c, held, EquipSlot.Index(EquipSlot.RightHand));
    }
}
