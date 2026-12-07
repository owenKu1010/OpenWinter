using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Breaking a locked door or container open with a Strength check (tabletop rules; the book's "burst open"): a standard action, d20 + the
/// Strength modifier + the size modifier (+4 a size above Medium, -4 a size below) + what the creature adds to a Strength check (<see cref="ForkClassRules.AbilityCheck"/>:
/// a shaken one loses 2) + the fork_variant BreakStr bonus (Dungeon Crasher) against the break DC: the object's int <see cref="BreakDcLocal"/> when it has
/// one, else by its hardness (5 and less 16, up to 7 23, more 28: a good wooden door, a strong one, stone and iron). A success unlocks it; a door
/// is then smashed (<see cref="DoorService.Break"/>), a container is left shut but unlocked. A natural 20 gives way, a natural 1 holds.
/// </summary>
public sealed partial class CombatSystem
{
    public const int ForceOpened = 1, ForceHeld = 0, ForceNoAction = -1, ForceCannot = -2, ForceClassic = -5;
    public const string BreakDcLocal = "OW_BREAK_DC";

    /// <summary>The break DC of a door or container: its own OW_BREAK_DC, else by its hardness.</summary>
    public static int BreakDc(GameObject target)
    {
        if (target.Locals.Ints.TryGetValue(BreakDcLocal, out int own) && own > 0) return own;
        int hardness = target switch { Door d => d.Hardness, Placeable p => p.Hardness, _ => 5 };
        return hardness <= 5 ? 16 : hardness <= 7 ? 23 : 28;
    }

    /// <summary>The Strength check to burst a locked door or container open: <see cref="ForceOpened"/>, <see cref="ForceHeld"/>, <see cref="ForceNoAction"/>, <see cref="ForceCannot"/> or <see cref="ForceClassic"/>.</summary>
    public int ForceOpen(Creature c, GameObject target)
    {
        if (!ForkClassRules.Pnp(_world)) return ForceClassic;
        if (c.IsDead || target.IsDestroyed || target is not (Door or Placeable) || target is not ILockable { IsLocked: true } lockable
            || target is Door { Broken: true } || c.Area == null || c.Area != target.Area) return ForceCannot;
        if (System.Numerics.Vector3.Distance(c.Position, target.Position) > MeleeReach(c, target) + 1.5f) return ForceCannot;
        if (!TurnEconomy.Spend(_world, c, TurnEconomy.Standard)) return ForceNoAction;
        int die = ForkConditions.D20?.Invoke() ?? Random.Shared.Next(1, 21), dc = BreakDc(target);
        int total = die + CreatureRules.Modifier(CreatureRules.AbilityScore(_world, c, NwRules.AbilityStr)) + 4 * (c.Size - 3)
            + ForkClassRules.AbilityCheck(_world, c, NwRules.AbilityStr, rolled: true) + Progression.ForkVariantEffects.BreakStr(_world, c);
        bool gives = die == 20 || die != 1 && total >= dc;
        if (!gives && OpenWinter.Game.Rules.ForkOnceEffect.TakeReroll(_world, c, OpenWinter.Game.Rules.ForkOnceBonus.Check))   // request 564 item 7
        {
            int again = ForkConditions.D20?.Invoke() ?? Random.Shared.Next(1, 21);
            total += again - die;
            die = again;
            gives = die == 20 || die != 1 && total >= dc;
        }
        if (!gives && OpenWinter.Game.Rules.ForkLuckFeats.Take(_world, c, "strengthbreak"))   // request 736-4
        {
            int again = ForkConditions.D20?.Invoke() ?? Random.Shared.Next(1, 21);
            total += again - die;
            die = again;
            gives = die == 20 || die != 1 && total >= dc;
        }
        if (c.HasPlayer) _world.Output?.SendMessage(c, $"破门：{total} 对 DC {dc}，" + (gives ? "撞开了。" : "纹丝不动。"));
        if (!gives) return ForceHeld;
        lockable.IsLocked = false;
        _world.MarkChanged(target);
        _world.RunEvent(target, "OnUnlock", new EventContext().Set("UnlockedBy", c.Id));
        if (target is Door door) DoorService.Break(_world, door, c.Id);
        return ForceOpened;
    }
}
