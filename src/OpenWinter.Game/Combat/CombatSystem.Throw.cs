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
        if (distance > increment * ImprovisedIncrements + Radius(c) + (target is Creature tc ? Radius(tc) : 0)) return ThrowTooFar;
        TurnEconomy.Note(_world, c, TurnEconomy.Standard);
        if (target is Creature foe) BeginHostility(c, foe);
        var a = Rules.Context(c, target, weapon, false, Dice);
        a.Ranged = a.Thrown = a.NoAmmo = true;
        bool made = weapon.Locals.Ints.GetValueOrDefault(ThrowingLocal) != 0 || KensaiRules.Throws(a);
        bool back = Returns(weapon) || KensaiRules.ComesBack(a);
        a.Penalty += 2 * (int)(distance / increment) + (made ? 0 : ImprovisedPenalty);
        var o = Resolve(a, 1f);
        if (!back && !weapon.IsDestroyed)
            _world.Inventory.Drop(weapon, new Location(target.Area!.Id, target.Position, 0), c);
        return o.Hit ? ThrowHit : ThrowMiss;
    }
}
