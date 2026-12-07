using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Combat;

public sealed partial class CombatSystem
{
    /// <summary>
    /// An opposed grapple check for scripts (request 456 item 31): the first rolls its grapple modifier (base attack, Strength,
    /// size, feats, fork_grapplemod rows, OW_GRAPPLE_BONUS) plus <paramref name="bonus"/> against the second's, which also counts
    /// what is set against it. 1 the first wins, 0 the second, -1 not played (classic rules, a missing creature).
    /// </summary>
    public int GrappleCheck(Creature a, Creature b, int bonus) =>
        !ForkClassRules.Pnp(_world) ? -1
        : WinsOpposed(GrappleBonus(a, foe: b) + bonus, GrappleBonus(b, resisting: true, foe: a), out _, out _, a, b, OpenWinter.Game.Rules.ForkOnceBonus.Attack) ? 1 : 0;
}
