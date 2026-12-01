using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

public sealed partial class CombatSystem
{
    /// <summary>A hit with a weapon under Disrupting Weapon: the undead saves or is destroyed.</summary>
    void DisruptingHit(AttackOutcome o)
    {
        var a = o.Context;
        if (HunterOfTheDeadRules.DisruptDc(a) is not (> 0 and var dc) || a.Target is not Creature { IsDead: false } t
            || SavingThrow(t, NwRules.SaveWill, dc, NwRules.SaveTypeAll, a.Attacker) != 0) return;
        ApplyEffect(MakeEffect("DEATH", a.Attacker, 1, 1), t, 0);
        o.Killed = HitPoints.IsDead(t);
    }
}
