using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// A weapon set against a charge (request 522; PHB p.113 "Ready", p.116 spear and longspear: "if you ready it against a charge,
/// it deals double damage"). A creature whose main weapon has fork_weaponuse SetAgainstCharge 1 sets it with
/// <see cref="SetAgainstCharge"/> (a standard action); for a round, until it moves more than a step or attacks, the first
/// enemy charging at it that comes within the weapon's reach is struck at once (the readied attack, not an attack of opportunity),
/// double damage if it hits. Any charge counts (the charge maneuver, a player's or a creature's own); a ranged weapon can't be
/// set. The engine sets nothing for creatures nobody plays: a script's or an AI's business. Tabletop rules only.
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

    /// <summary>Whether <paramref name="c"/> has a weapon set against a charge now.</summary>
    public bool IsBraced(Creature c) => TryState(c) is { Braced: not null };

    /// <summary>A creature charges: whoever has set a weapon against it, and reaches and sees it, strikes now, for double damage.</summary>
    public void StrikeCharger(Creature charger)
    {
        if (charger.Area is not { } area || Creature is not { } r) return;
        foreach (var o in area.Objects.ToArray())
        {
            if (charger.IsDead || charger.Area != area) return;
            if (o is not Creature c || c == charger || TryState(c) is not { Braced: { } braced } s) continue;
            if (_world.RuleTime > braced.Until || c.IsDead || Vector3.Distance(c.Position, braced.From) > ReadyStep)
            {
                s.Braced = null;
                continue;
            }
            if (!CanAttack(c) || !_world.Factions.IsEnemyOf(c, charger) || !CombatHooks.CanSee(_world, c, charger)) continue;
            if (r.Weapons(c).Main is not { } weapon || !ForkWeapons.SetsAgainstCharge(_world, weapon)) { s.Braced = null; continue; }
            if (Distance2(c, charger) > MeleeReach(c, charger)) continue;
            s.Braced = null;
            bool idle = TargetOf(c) == GameObject.InvalidId && !(c.Actions.Count > 0 && c.Actions[0] is AttackAction);
            var a = Rules.Context(c, charger, weapon, false, Dice);
            a.AgainstCharge = true;
            Resolve(a);
            if (idle && !c.IsDead && !charger.IsDead && !HitPoints.IsDead(charger))
                c.Actions.Insert(0, new AttackAction { Target = charger.Id });
        }
    }
}
