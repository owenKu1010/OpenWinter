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

    /// <summary>TrapAttack (push the trap, then the victim; pops 1 hit, 0 miss, -1 the trap makes no attack roll or the rules are classic): the trap's attack roll against the victim's armour class, trap sense and trap guard added; the engine rolls it itself when a trap with an attack bonus goes off, this is for a script's own trap.</summary>
    [NwnxFunc("OpenWinter", "TrapAttack")]
    static void TrapAttackCall(NwnxCall n)
    {
        var victim = n.PopObject<Creature>();
        var trap = n.PopObject();
        n.Push(trap == null || victim == null ? WorldObjects.TrapSystem.AttackNone : WorldObjects.TrapSystem.Attack(n.World, trap, victim));
    }

    /// <summary>ForceOpen (push the creature, then the door or placeable; pops 1 it gave way, 0 held, -1 no standard action, -2 cannot be tried, -5 classic rules).</summary>
    [NwnxFunc("OpenWinter", "ForceOpen")]
    static void ForceOpenCall(NwnxCall n)
    {
        var target = n.PopObject();
        var c = n.PopObject<Creature>();
        n.Push(c == null || target == null ? CombatSystem.ForceCannot : n.World.System<CombatSystem>().ForceOpen(c, target));
    }
}
