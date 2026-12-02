using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Combat;

public sealed partial class CombatSystem
{
    /// <summary>
    /// A mind blade (or a soulbow's mind arrow) that hit with a psychic strike charged (Expanded Psionics Handbook 27): the
    /// strike is spent (its dice are in the damage already) and Knife to the Soul deals its ability points. Against what
    /// has no mind the strike stays charged, as it does after a miss.
    /// </summary>
    void SoulknifeHit(AttackOutcome o)
    {
        var a = o.Context;
        var (dice, ability, points) = SoulknifeRules.Strike(a);
        if (dice <= 0 && points <= 0) return;
        SoulknifeRules.Spend(a);
        o.Feedback.Add("Psychic Strike");
        if (points > 0 && !o.Killed && a.Target is Creature t && !t.IsDead)
            ApplyEffect(MakeEffect("ABILITY_DECREASE", a.Attacker, ability, points), t, -1);
    }
}
