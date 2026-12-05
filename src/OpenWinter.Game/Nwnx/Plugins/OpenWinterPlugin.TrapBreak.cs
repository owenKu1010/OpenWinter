using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Dungeon Scape's Trap Breaker and Dungeon Crasher (DS-01, DS-06; fork_variant columns TrapBreak, TrapGuard, BreakStr, WallSlam).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>TrapBreak (push the creature, then the trap; pops 1 disarmed, 2 missed and the trap went off, 0 cannot, -1 no standard action, -5 classic rules).</summary>
    [NwnxFunc("OpenWinter", "TrapBreak")]
    static void TrapBreakCall(NwnxCall n)
    {
        var trap = n.PopObject();
        var c = n.PopObject<Creature>();
        n.Push(c == null || trap == null ? CombatSystem.BreakNo : n.World.System<CombatSystem>().BreakTrap(c, trap));
    }

    /// <summary>TrapGuard (push the creature; pops the bonus to its saving throws against traps and to its armour class against a trap's attack).</summary>
    [NwnxFunc("OpenWinter", "TrapGuard")]
    static void TrapGuardCall(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkVariantEffects.TrapGuard(n.World, c) : 0);

    /// <summary>BreakBonus (push the creature; pops the bonus to its Strength check to break a door, a wall or the like).</summary>
    [NwnxFunc("OpenWinter", "BreakBonus")]
    static void BreakBonusCall(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkVariantEffects.BreakStr(n.World, c) : 0);
}
