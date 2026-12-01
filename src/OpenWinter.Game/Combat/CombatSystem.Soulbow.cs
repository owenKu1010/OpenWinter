using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

public sealed partial class CombatSystem
{
    /// <summary>
    /// A mind arrow that hit (Complete Psionic 36-37): the psychic strike it carried is spent (its dice are in the damage
    /// already), Knife to the Soul takes its ability points, and a wounding arrow a point of Constitution.
    /// </summary>
    void SoulbowHit(AttackOutcome o)
    {
        var a = o.Context;
        if (!SoulbowRules.IsShot(a) || a.Target is not Creature t) return;
        var (dice, ability, points) = SoulbowRules.Strike(a);
        if (dice > 0 || points > 0)
        {
            a.Attacker.Locals.Ints.Remove(SoulbowRules.StrikeLocal);
            o.Feedback.Add("Psychic Strike");
        }
        if (o.Killed || t.IsDead) return;
        if (points > 0) ApplyEffect(MakeEffect("ABILITY_DECREASE", a.Attacker, ability, points), t, -1);
        if (Creature is { } r && !r.IsCriticalImmune(a) && SoulbowRules.Wounds(a))
            ApplyEffect(MakeEffect("ABILITY_DECREASE", a.Attacker, NwRules.AbilityCon, 1), t, -1);
    }
}
