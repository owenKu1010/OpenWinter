using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

public sealed partial class CombatSystem
{
    /// <summary>
    /// Strike at the Core (Man-at-Arms 6): a creature a weapon of the Man-at-Arms hits makes a Fortitude save or loses a point
    /// of Constitution (as a weapon's on-hit ability drain; the old script put that property on the weapons).
    /// </summary>
    void ManAtArmsHit(AttackOutcome o)
    {
        var a = o.Context;
        int dc = ManAtArmsRules.StrikesCore(a);
        if (dc <= 0 || a.Target is not Creature t || t.IsDead) return;
        if (SavingThrow(t, NwRules.SaveFort, dc, NwRules.SaveTypeAll, a.Attacker) != 0) return;
        ApplyEffect(MakeEffect("ABILITY_DECREASE", a.Attacker, NwRules.AbilityCon, 1), t, -1);
    }
}
