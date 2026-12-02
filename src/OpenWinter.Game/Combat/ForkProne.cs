using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Lying prone and getting up (tabletop rules, request 91; PHB p.142, p.154, p.311). A knocked-down creature is prone
/// while its knockdown lasts; when the last one ends it stands up, which is a move action that provokes attacks of
/// opportunity unless its locals say otherwise (Kip Up, the thief-acrobat's free stand). A prone creature takes -4 on
/// its melee attacks and is +4 easier to hit in melee, unless <see cref="NoPenaltyLocal"/> waives both. A charge may go
/// through difficult terrain or past allies when <see cref="ChargeThroughLocal"/> says so. The classic rules keep the
/// original: none of this applies.
/// </summary>
public static class ForkProne
{
    /// <summary>Creature int: the action standing up costs, as a <see cref="TurnEconomy"/> number (0 or unset = move; 5 = free).</summary>
    public const string StandUpCostLocal = "OW_STANDUP_COST";
    /// <summary>Creature int 1: standing up provokes no attacks of opportunity.</summary>
    public const string NoAoOLocal = "OW_STANDUP_NO_AOO";
    /// <summary>Creature int 1: lying prone costs it nothing (no -4 on its melee attacks, no +4 for melee attackers).</summary>
    public const string NoPenaltyLocal = "OW_PRONE_NO_PENALTY";
    /// <summary>Creature int, bits added: 1 = its charges cross difficult terrain, 2 = its charges pass its allies.</summary>
    public const string ChargeThroughLocal = "OW_CHARGE_THROUGH";

    public static bool Prone(Creature c) => c.Effects.Any(e => e.Type == CombatK.EffectKnockdown);

    public static bool NoPenalty(World w, Creature c) => ForkClassRules.Pnp(w) && c.Locals.Ints.GetValueOrDefault(NoPenaltyLocal) == 1;

    /// <summary>The prone attacker's -4 on a melee attack (tabletop rules).</summary>
    public static int AttackerPenalty(World w, AttackContext a) =>
        !a.Ranged && ForkClassRules.Pnp(w) && Prone(a.Attacker) && a.Attacker.Locals.Ints.GetValueOrDefault(NoPenaltyLocal) != 1 ? -4 : 0;

    /// <summary>
    /// The last knockdown on <paramref name="c"/> has ended: under the tabletop rules it stands up, spending the action
    /// <see cref="StandUpCostLocal"/> names (a move action by default) and provoking attacks of opportunity unless
    /// <see cref="NoAoOLocal"/> is 1. Returns how many attacks it provoked, or -1 if it didn't stand up here.
    /// </summary>
    public static int StandUp(World w, Creature c)
    {
        if (!ForkClassRules.Pnp(w) || c.IsDestroyed || c.IsDead || c.Area == null || Prone(c) || CreatureRules.IsHelpless(c)) return -1;
        int cost = c.Locals.Ints.GetValueOrDefault(StandUpCostLocal);
        if (cost == TurnEconomy.None) cost = TurnEconomy.Move;
        TurnEconomy.Note(w, c, cost);
        if (c.Locals.Ints.GetValueOrDefault(NoAoOLocal) == 1) return 0;
        return w.System<CombatSystem>().ProvokeAttacksOfOpportunity(c, "stand up").Count;
    }
}
