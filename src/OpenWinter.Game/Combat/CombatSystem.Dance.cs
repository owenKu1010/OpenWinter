using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Dancing weapons (request 165; DMG p.224 "Dancing"): a weapon with the item local int <see cref="DancingLocal"/> 1, in the
/// main hand, can be set free for <see cref="Rounds"/> rounds (<see cref="StartDance"/>): it leaves the hand for the backpack
/// and each round makes one attack of its own, as if its owner wielded it (the owner's attack bonus and damage), at the nearest
/// enemy within the owner's melee reach. After the last round it flies back to the owner's main hand if that is empty.
/// Tabletop rules only. The owner is free to fight with another weapon meanwhile.
/// </summary>
public sealed partial class CombatSystem
{
    public const string DancingLocal = "OW_DANCING", DanceLeftLocal = "OW_DANCE_LEFT", DanceItemLocal = "OW_DANCE_ITEM";
    public const int Rounds = 4, DanceNoWeapon = -1, DanceBusy = -2, DanceOldRules = 0, DanceStarted = 1;

    /// <summary>Whether the creature has a weapon dancing for it.</summary>
    public static bool Dancing(Creature c) => c.Locals.Ints.GetValueOrDefault(DanceLeftLocal) > 0;

    /// <summary>Sets the dancing weapon in the creature's main hand free. 1 started, 0 classic rules, -1 no dancing weapon in hand, -2 one is dancing already.</summary>
    public int StartDance(Creature c)
    {
        if (!ForkClassRules.Pnp(_world)) return DanceOldRules;
        if (Dancing(c)) return DanceBusy;
        if (!c.Equipment.TryGetValue(EquipSlot.RightHand, out var weapon) || weapon.Locals.Ints.GetValueOrDefault(DancingLocal) == 0) return DanceNoWeapon;
        if (!_world.Inventory.Unequip(c, weapon, force: true)) return DanceNoWeapon;
        c.Locals.Ints[DanceLeftLocal] = Rounds;
        c.Locals.Objects[DanceItemLocal] = weapon.Id;
        return DanceStarted;
    }

    /// <summary>One round of a dancing weapon: it strikes the nearest enemy in reach; when the rounds are up it returns to the hand.</summary>
    public void DanceRound(Creature c)
    {
        int left = c.Locals.Ints.GetValueOrDefault(DanceLeftLocal);
        if (left <= 0) return;
        var weapon = _world.Get<Item>(c.Locals.Objects.GetValueOrDefault(DanceItemLocal));
        if (weapon == null || weapon.IsDestroyed || c.IsDead) { EndDance(c, null); return; }
        if (c.Area is { } area && Creature is { } r)
        {
            Creature? best = null; float bestDist = float.MaxValue;
            foreach (var o in area.Objects)
            {
                if (o is not Creature e || e == c || e.IsDestroyed || HitPoints.IsDead(e) || !_world.Factions.IsEnemyOf(c, e)) continue;
                float d = Distance2(c, e);
                if (d > MeleeDistance(c, e) + ShotThreatReach || d >= bestDist) continue;
                best = e; bestDist = d;
            }
            if (best != null)
            {
                BeginHostility(c, best);
                Resolve(r.Context(c, best, weapon, false, Dice), 1f);
            }
        }
        if (--left <= 0) EndDance(c, weapon); else c.Locals.Ints[DanceLeftLocal] = left;
    }

    void EndDance(Creature c, Item? weapon)
    {
        c.Locals.Ints.Remove(DanceLeftLocal);
        c.Locals.Objects.Remove(DanceItemLocal);
        if (weapon != null && !weapon.IsDestroyed && !c.Equipment.ContainsKey(EquipSlot.RightHand)) _world.Inventory.Equip(c, weapon, 4);
    }
}
