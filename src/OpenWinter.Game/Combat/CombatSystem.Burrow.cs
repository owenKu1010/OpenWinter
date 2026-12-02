using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

public sealed partial class CombatSystem
{
    /// <summary>It fights with a ranged weapon.</summary>
    public bool Shoots(Creature c) => Creature is { } r && r.Weapons(c).Main is { } main && r.Stats(main).Ranged;

    /// <summary>
    /// A burrower comes up (tabletop rules): each foe within reach that is fighting, or feels where it is, strikes at it
    /// as with a readied action. It counts as an attack of opportunity, so it takes one of the foe's for the round.
    /// Anyone else is taken by surprise.
    /// </summary>
    public void StrikeSurfacing(Creature burrower)
    {
        if (burrower.Area is not { } area) return;
        foreach (var o in area.Objects.ToArray())
        {
            if (burrower.IsDead || burrower.Area != area) return;
            if (o is not Creature c || c == burrower || c.IsDead || c.Plot || !CanAttack(c) || !_world.Factions.IsEnemyOf(c, burrower)) continue;
            if (!c.InCombat && !ForkBurrow.Pinpoints(_world, c, burrower)) continue;
            if (Shoots(c)) continue;
            if (Distance2(c, burrower) > MeleeReach(c, burrower) || !CombatHooks.CanSee(_world, c, burrower)) continue;
            AttackOfOpportunity(c, burrower);
        }
    }
}
