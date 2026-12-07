using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Throwing a melee weapon, and weapons that come back (request 165). PHB p.113 "Improvised Weapons": a melee weapon
/// thrown has a 10-foot range increment, reaches five of them, and takes -4; DMG p.226 "Throwing": a weapon with the
/// item local int <see cref="ThrowingLocal"/> 1 is thrown without the -4. Thrown, it lands by the target, unless it has
/// <see cref="ReturningLocal"/> 1 (DMG p.226 "Returning"), when it comes back to the hand. A thrown weapon (dagger, axe)
/// that returns isn't used up either. A Kensai's signature weapon has both as powers of its owner (<see cref="KensaiRules.Throws"/>,
/// <see cref="KensaiRules.ComesBack"/>). Tabletop rules only.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Item local int 1: a melee weapon made for throwing (no -4 when thrown).</summary>
    public const string ThrowingLocal = "OW_THROWING";
    /// <summary>Item local int 1: a thrown weapon comes back to the one who threw it.</summary>
    public const string ReturningLocal = "OW_RETURNING";
    public const int ThrowOldRules = 0, ThrowHit = 1, ThrowMiss = 2, ThrowNoWeapon = -1, ThrowTooFar = -2, ThrowNoTarget = -3;
    const float ImprovisedIncrementFeet = 10f;
    const int ImprovisedIncrements = 5, ImprovisedPenalty = 4;

    /// <summary>Whether this thrown weapon comes back (tabletop rules only).</summary>
    public bool Returns(Item? weapon) => weapon != null && weapon.Locals.Ints.GetValueOrDefault(ReturningLocal) != 0 && ForkClassRules.Pnp(_world);

    /// <summary>
    /// <paramref name="c"/> throws the melee weapon in its main hand at <paramref name="target"/>: one ranged attack (a
    /// standard action). 1 hit, 2 missed, 0 classic rules, -1 no melee weapon in hand, -2 farther than five range
    /// increments (50 feet), -3 no target.
    /// </summary>
    public int ThrowMelee(Creature c, GameObject? target, AttackOutcome? outcome = null)
    {
        if (!ForkClassRules.Pnp(_world)) return ThrowOldRules;
        if (target == null || target == c || target.IsDestroyed || target.Area != c.Area || c.Area == null || HitPoints.IsDead(target)) return ThrowNoTarget;
        if (Creature is not { } r || r.Weapons(c).Main is not { } weapon || r.Stats(weapon).Ranged || r.Stats(weapon).Creature) return ThrowNoWeapon;
        float increment = ImprovisedIncrementFeet * CreatureRules.FeetToMeters * ForkGravity.RangeFactor(_world, c);   // request 168
        float distance = Distance2(c, target);
        // Request 522 (PHB p.116, the spear): a melee weapon with a range increment of its own in fork_weaponrange is made for throwing, with that increment, its own number of increments, and no -4.
        bool own = ForkWeaponRange.Increment(_world, c, weapon) > 0;
        float farthest = own ? ForkWeaponRange.MaxRange(_world, c, weapon, null, thrown: true) : increment * ImprovisedIncrements;
        if (distance > farthest + Radius(c) + (target is Creature tc ? Radius(tc) : 0)) return ThrowTooFar;
        TurnEconomy.Note(_world, c, TurnEconomy.Standard);
        if (target is Creature foe) BeginHostility(c, foe);
        var a = Rules.Context(c, target, weapon, false, Dice);
        a.Ranged = a.Thrown = a.NoAmmo = true;
        bool made = own || weapon.Locals.Ints.GetValueOrDefault(ThrowingLocal) != 0 || KensaiRules.Throws(a);
        bool back = Returns(weapon) || KensaiRules.ComesBack(a);
        a.Penalty += (own ? 0 : 2 * (int)(distance / increment)) + (made ? 0 : ImprovisedPenalty);   // an own increment is charged by ForkWeaponRange.AttackModifier
        var o = Resolve(a, 1f);
        if (!back && !weapon.IsDestroyed)
            _world.Inventory.Drop(weapon, new Location(target.Area!.Id, target.Position, 0), c);
        else if (back && !weapon.IsDestroyed)
            SendBack(c, weapon);
        return o.Hit ? ThrowHit : ThrowMiss;
    }

    /// <summary>
    /// A returning weapon has been thrown (DMG p.226: "It returns to the thrower just before the thrower's next turn, and therefore can't
    /// be used again until then"): it leaves the hand for the pack, where it can't be worn or used (<see cref="ForkItemLock.InFlight"/>),
    /// and a round later comes back to the main hand, or stays in the pack when the hand is taken. Tabletop rules only.
    /// </summary>
    public void SendBack(Creature c, Item weapon)
    {
        if (weapon.IsDestroyed || ForkItemLock.InFlight(weapon)) return;
        if (_world.Inventory.Owner(weapon) != c) return;
        if (InventorySystem.SlotOf(c, weapon) >= 0) _world.Inventory.Unequip(c, weapon, force: true);
        ForkItemLock.SetInFlight(weapon, true);
        _world.After(RoundSeconds, () => ComeBack(c, weapon), persist: false);
    }

    /// <summary>The returning weapon arrives (a round after the throw): back in the main hand if it is empty.</summary>
    public void ComeBack(Creature c, Item weapon)
    {
        if (!ForkItemLock.InFlight(weapon)) return;
        ForkItemLock.SetInFlight(weapon, false);
        if (weapon.IsDestroyed || c.IsDestroyed || HitPoints.IsDead(c) || _world.Inventory.Owner(weapon) != c) return;
        if (!c.Equipment.ContainsKey(EquipSlot.RightHand)) _world.Inventory.Equip(c, weapon, EquipSlot.Index(EquipSlot.RightHand), force: true);
    }
}
