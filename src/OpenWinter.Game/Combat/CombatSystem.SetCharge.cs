using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Setting a weapon against a charge (tabletop rules; PHB p.113 "Weapon Qualities", p.157 "Readying to Set Against a
/// Charge"): one holding a weapon that can be set (fork_weaponuse SetAgainstCharge 1: the spear, the longspear, the
/// trident and the like) and readied strikes the charger first, as it comes into reach, for double damage.
/// In real time "readied" is a creature holding its action: standing ready with no attack of its own under way (no
/// target, no attack action), or a script's local int <see cref="SetChargeLocal"/> = 1 (one that means to hold its
/// spear even while it fights), or one that set it on purpose with OpenWinter.BraceAgainstCharge (<see cref="IsBraced"/>). It has to see the charger and reach it; the strike is not an attack of opportunity.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Creature local int: 1 = holds its weapon set against a charge even while it fights (the AI, scripts).</summary>
    public const string SetChargeLocal = "OW_SET_CHARGE";

    /// <summary>The weapon it holds set against a charge, or null (classic rules, no such weapon, busy fighting).</summary>
    public Item? SetWeapon(Creature c)
    {
        if (!ForkClassRules.Pnp(_world) || Creature is not { } r || r.Weapons(c).Main is not { } weapon || r.Stats(weapon).Ranged
            || !ForkWeapons.SetsAgainstCharge(_world, weapon)) return null;
        bool idle = TargetOf(c) == GameObject.InvalidId && !(c.Actions.Count > 0 && c.Actions[0] is AttackAction);
        return idle || c.Locals.Ints.GetValueOrDefault(SetChargeLocal) == 1 || IsBraced(c) ? weapon : null;
    }

    /// <summary>
    /// A charge reaches its target: if the target has a weapon set against it and reaches and sees the charger, it strikes
    /// first, double damage on a hit. False when the charger can no longer go on (down, or unable to attack).
    /// </summary>
    public bool MeetCharge(Creature charger, Creature target)
    {
        if (charger == target || target.IsDead || HitPoints.IsDead(target) || SetWeapon(target) is not { } weapon) return true;
        if (!CanAttack(target) || InGrapple(target) || !CombatHooks.CanSee(_world, target, charger)
            || Distance2(target, charger) > MeleeReach(target, charger)) return true;
        var a = Rules.Context(target, charger, weapon, false, Dice);
        a.SetAgainstCharge = true;
        TellBoth(target, charger, "Set against the charge: the first blow, double damage.");
        Resolve(a);
        return !charger.IsDead && !HitPoints.IsDead(charger) && CanAttack(charger);
    }
}
