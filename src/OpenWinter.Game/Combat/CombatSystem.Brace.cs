using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// A weapon set against a charge (request 522; PHB p.113 "Ready", p.116 spear and longspear: "if you ready it against a charge,
/// it deals double damage"). A creature whose main weapon has fork_weaponuse SetAgainstCharge 1 sets it with
/// <see cref="SetAgainstCharge"/> (a standard action) for a round (until it moves more than a step). The blow itself is
/// the one <see cref="MeetCharge"/> already makes when a charge comes at one who is readied (an idle creature, or OW_SET_CHARGE 1):
/// a braced creature counts as readied even while it fights, so a script or a player's menu can ask for it. One strike, double
/// damage once. A ranged weapon can't be set. Tabletop rules only.
/// </summary>
public sealed partial class CombatSystem
{
    public const int BraceOldRules = 0, BraceSet = 1, BraceNoWeapon = -1, BraceCannot = -2;

    /// <summary>Sets the main weapon against a charge. 1 set, 0 classic rules, -1 no weapon that can be set, -2 it can't act.</summary>
    public int SetAgainstCharge(Creature c)
    {
        if (!ForkClassRules.Pnp(_world)) return BraceOldRules;
        if (Creature is not { } r || r.Weapons(c).Main is not { } weapon || r.Stats(weapon).Ranged || !ForkWeapons.SetsAgainstCharge(_world, weapon)) return BraceNoWeapon;
        if (c.IsDead || c.Area == null || !CanAttack(c) || IsGrappling(c)) return BraceCannot;
        TurnEconomy.Note(_world, c, TurnEconomy.Standard);
        State(c).Braced = (_world.RuleTime + RoundSeconds, c.Position);
        ForkManeuvers.Tell(_world, c, "You set your weapon against a charge.");
        return BraceSet;
    }

    /// <summary>
    /// Whether <paramref name="c"/> has set its weapon on purpose: for a round, until it moves more than a step. The strike
    /// itself is <see cref="MeetCharge"/>'s (<see cref="SetWeapon"/> counts a braced creature as readied even while it fights).
    /// </summary>
    public bool IsBraced(Creature c)
    {
        if (TryState(c) is not { Braced: { } braced } s) return false;
        if (_world.RuleTime <= braced.Until && !c.IsDead && Vector3.Distance(c.Position, braced.From) <= ReadyStep) return true;
        s.Braced = null;
        return false;
    }

    /// <summary>
    /// A creature charges <paramref name="target"/>: whoever else has set a weapon against a charge (<see cref="SetAgainstCharge"/>),
    /// reaches and sees the charger, strikes once now, double damage (the flag <see cref="AttackContext.SetAgainstCharge"/>).
    /// The target itself is <see cref="MeetCharge"/>'s, so nobody strikes twice for one charge.
    /// </summary>
    public void StrikeCharger(Creature charger, Creature target)
    {
        if (charger.Area is not { } area || Creature is not { } r) return;
        foreach (var o in area.Objects.ToArray())
        {
            if (charger.IsDead || charger.Area != area) return;
            if (o is not Creature c || c == charger || c == target || !IsBraced(c)) continue;
            if (!CanAttack(c) || !_world.Factions.IsEnemyOf(c, charger) || !CombatHooks.CanSee(_world, c, charger)) continue;
            if (r.Weapons(c).Main is not { } weapon || !ForkWeapons.SetsAgainstCharge(_world, weapon)) { State(c).Braced = null; continue; }
            if (Distance2(c, charger) > MeetCharge_Reach(c, charger)) continue;
            State(c).Braced = null;
            var a = Rules.Context(c, charger, weapon, false, Dice);
            a.SetAgainstCharge = true;
            Resolve(a);
        }
    }

    float MeetCharge_Reach(Creature c, Creature charger) => MeleeReach(c, charger);
}
