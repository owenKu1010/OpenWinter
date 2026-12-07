using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Trap Breaker (DS-01, Dungeon Scape "Barbarian: Trap Breaker"; fork_variant column TrapBreak = 1): a trap the barbarian has found can be tried
/// with a melee attack instead of Disable Trap, the attack roll against the trap's disarm DC (the roll of 20 and more wins, a roll of 1 loses). Only
/// a trap with moving parts counts: not a magical one (traps.2da ForkMagic 1) and not one the table marks too simple (traps.2da ForkSimple 1). A miss
/// sets the trap off on the attacker. A standard action. Tabletop rules only.
/// </summary>
public sealed partial class CombatSystem
{
    public const int BreakDisarmed = 1, BreakMissed = 2, BreakNo = 0, BreakNoAction = -1, BreakClassic = -5;

    /// <summary>The attack on a trap: <see cref="BreakDisarmed"/>, <see cref="BreakMissed"/> (it went off), <see cref="BreakNo"/> (cannot), <see cref="BreakNoAction"/> or <see cref="BreakClassic"/>.</summary>
    public int BreakTrap(Creature c, GameObject trapObject)
    {
        if (Creature is not { } r || !OpenWinter.Game.Rules.ForkRaceGaps.Tabletop(_world)) return BreakClassic;
        if (c.IsDead || !Progression.ForkVariantEffects.TrapBreak(_world, c) || trapObject is not ITrappable { IsTrapped: true } t || trapObject.IsDestroyed || !t.Trap.Disarmable
            || c.Area == null || c.Area != trapObject.Area || !TrapSystem.Shows(_world, trapObject, c)) return BreakNo;
        var table = _world.Resources.TwoDA("traps");
        if (table.GetInt(t.TrapBaseType, "ForkMagic", 0) != 0 || table.GetInt(t.TrapBaseType, "ForkSimple", 0) != 0) return BreakNo;
        var main = NaturalWeapons.Melee(_world, r, c);
        if (main != null && r.Stats(main).Ranged) return BreakNo;
        if (MeleeDistance(c, trapObject) > MeleeReach(c, trapObject)) return BreakNo;
        if (!TurnEconomy.Spend(_world, c, TurnEconomy.Standard)) return BreakNoAction;
        int roll = Dice.Roll(20), dc = Math.Max(1, t.TrapDisarmDCValue);
        int total = roll + Rules.AttackBonus(Rules.Context(c, trapObject, main, false, Dice));
        bool hit = roll == 20 || roll != 1 && total >= dc;
        if (c.HasPlayer) _world.Output?.SendMessage(c, $"Trap Breaker: {total} vs. DC {dc}: " + (hit ? "the trap is smashed." : "the trap goes off."));
        if (hit) { TrapSystem.Disarm(_world, trapObject, c); return BreakDisarmed; }
        if (t.Trap.Active && !c.Plot) { TrapSystem.Fire(_world, trapObject, c); TrapSystem.Spent(_world, trapObject); }
        return BreakMissed;
    }
}
