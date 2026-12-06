using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Loading a crossbow (tabletop rules; PHB weapon descriptions and Rapid Reload). fork_weaponuse.2da says which shooters
/// are loaded again after each shot and at what cost (<see cref="ForkWeapons.ReloadCost"/>): a move action leaves one shot
/// a round, a full-round action one shot every other round, a free action all of them; loading draws attacks of
/// opportunity from everyone threatening the shooter, with Rapid Reload too. A weapon starts a fight loaded. The classic
/// rules keep their one shot a round and nothing else.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Whether this shooter has to be loaded before the creature's next shot with it.</summary>
    public bool NeedsReload(Creature c, Item weapon) =>
        TryState(c) is { } s && s.Unloaded == weapon.Id && ForkWeapons.ReloadCost(_world, c, weapon) != ForkWeapons.ReloadNone;

    /// <summary>After a shot: true when the weapon has to be loaded again. A weapon with a magazine (fork_weaponuse Magazine) only when the magazine is empty.</summary>
    bool MagazineSpent(CombatState s, Item weapon)
    {
        int shots = ForkWeapons.Magazine(_world, weapon);
        if (shots <= 0) return true;
        if (++s.MagazineShots < shots) return false;
        s.MagazineShots = 0;
        return true;
    }

    /// <summary>The weapon is loaded (a script's or a rule's doing): the next shot needs no loading.</summary>
    public void MarkLoaded(Creature c) { if (TryState(c) is { } s) s.Unloaded = GameObject.InvalidId; }

    /// <summary>
    /// Before a shot: loads the weapon if its last shot left it empty. False when there is no shot now: the loading took
    /// the round (a full-round action), or an attack of opportunity it drew stopped the shooter.
    /// </summary>
    bool ReloadBeforeShot(Creature c, CombatState s, Item weapon)
    {
        if (s.ReloadRound == s.RoundStart && s.RoundStart >= 0) return false;   // this round went on loading
        if (s.Unloaded != weapon.Id) return true;
        int cost = ForkWeapons.ReloadCost(_world, c, weapon);
        s.Unloaded = GameObject.InvalidId;
        if (cost == ForkWeapons.ReloadNone) return true;
        if (!ForkWeaponRange.CanLoad(_world, c, weapon))
        {
            s.Unloaded = weapon.Id;
            ForkManeuvers.Tell(_world, c, "You need a free hand to load this weapon.");
            return false;
        }
        if (c.Area != null)
            foreach (var o in c.Area.Objects.ToList())
                if (o is Creature foe && Threatens(foe, c)) AttackOfOpportunity(foe, c);
        if (c.IsDead || HitPoints.IsDead(c) || !CanAttack(c)) { s.Unloaded = weapon.Id; return false; }
        if (cost == ForkWeapons.ReloadFullRound)
        {
            TurnEconomy.Note(_world, c, TurnEconomy.FullRound);
            s.ReloadRound = s.RoundStart;
            ForkManeuvers.Tell(_world, c, "You load your weapon (a full-round action).");
            return false;
        }
        if (cost == ForkWeapons.ReloadMove) TurnEconomy.Note(_world, c, TurnEconomy.Move);
        return true;
    }
}
