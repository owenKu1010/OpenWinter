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

    /// <summary>Creature int (request 544): 0 or unset = standing, 1 = kneeling, 2 = sitting. Prone is the knockdown effect, not this local.</summary>
    public const string PostureLocal = "OW_POSTURE";
    public const int Standing = 0, Kneeling = 1, Sitting = 2;

    /// <summary>fork_proneclass.2da (request 538): Feat, StandCost, NoAoO, NoPenalty, ChargeThrough, Unburdened; blank or **** = none.</summary>
    public const string Table = "fork_proneclass";

    /// <summary>The rows of fork_proneclass.2da that hold for the creature now: it has the feat (uses ignored), and for Unburdened 1 wears light armour or none and carries no more than a light load.</summary>
    static IEnumerable<int> Rows(World w, Creature c)
    {
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
        {
            int feat = t.GetInt(i, "Feat", -1);
            if (feat < 0 || !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            if (t.GetInt(i, "Unburdened", 0) == 1 && !DervishRules.Unburdened(w, c, shieldToo: false)) continue;
            yield return i;
        }
    }

    /// <summary>The creature's locals and the rows of the table give the same answer: the local wins where it is set, the rows add.</summary>
    static int Fold(World w, Creature c, string column, string local, bool bits)
    {
        int value = c.Locals.Ints.GetValueOrDefault(local);
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0 || t.ColumnIndex(column) < 0) return value;
        foreach (int i in Rows(w, c))
        {
            int v = t.GetInt(i, column, 0);
            if (bits) value |= v; else if (value == 0) value = v;
        }
        return value;
    }

    public static bool Prone(Creature c) => c.Effects.Any(e => e.Type == CombatK.EffectKnockdown);

    public static bool NoPenalty(World w, Creature c) => ForkClassRules.Pnp(w) && Fold(w, c, "NoPenalty", NoPenaltyLocal, false) == 1;

    /// <summary>Kneeling or sitting (request 544, PHB p.311), not prone: -2 on its own melee attacks, +2 for melee attackers, -2 for ranged ones; <see cref="NoPenalty"/> waives all of it.</summary>
    public static bool Crouched(World w, Creature c) =>
        ForkClassRules.Pnp(w) && !Prone(c) && c.Locals.Ints.GetValueOrDefault(PostureLocal) is Kneeling or Sitting && !NoPenalty(w, c);

    /// <summary>The attacker's roll modifier from a crouched defender (request 544).</summary>
    public static int DefenderBonus(World w, AttackContext a) => a.Target is Creature t && Crouched(w, t) ? (a.Ranged ? -2 : 2) : 0;

    /// <summary>Creature's charges: bits 1 difficult terrain, 2 allies (the local int and the table, request 538).</summary>
    public static int ChargeThrough(World w, Creature c) => ForkClassRules.Pnp(w) ? Fold(w, c, "ChargeThrough", ChargeThroughLocal, true) : c.Locals.Ints.GetValueOrDefault(ChargeThroughLocal);

    /// <summary>The prone attacker's -4 on a melee attack (tabletop rules).</summary>
    public static int AttackerPenalty(World w, AttackContext a) =>
        !a.Ranged && ForkClassRules.Pnp(w) && Prone(a.Attacker) && !NoPenalty(w, a.Attacker) ? -4 : !a.Ranged && Crouched(w, a.Attacker) ? -2 : 0;

    /// <summary>
    /// The last knockdown on <paramref name="c"/> has ended: under the tabletop rules it stands up, spending the action
    /// <see cref="StandUpCostLocal"/> names (a move action by default) and provoking attacks of opportunity unless
    /// <see cref="NoAoOLocal"/> is 1. Returns how many attacks it provoked, or -1 if it didn't stand up here.
    /// </summary>
    public static int StandUp(World w, Creature c)
    {
        if (!ForkClassRules.Pnp(w) || c.IsDestroyed || c.IsDead || c.Area == null || Prone(c) || CreatureRules.IsHelpless(c)) return -1;
        int cost = Fold(w, c, "StandCost", StandUpCostLocal, false);
        if (cost == TurnEconomy.None) cost = TurnEconomy.Move;
        TurnEconomy.Note(w, c, cost);
        if (Fold(w, c, "NoAoO", NoAoOLocal, false) == 1) return 0;
        return w.System<CombatSystem>().ProvokeAttacksOfOpportunity(c, "stand up").Count;
    }
}
