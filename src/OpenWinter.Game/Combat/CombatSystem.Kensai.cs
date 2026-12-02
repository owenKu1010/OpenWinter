using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

public sealed partial class CombatSystem
{
    const int DisruptionDc = 14;

    /// <summary>A hit with a signature weapon: vorpal, wounding and disruption (Dungeon Master's Guide 224-226).</summary>
    void KensaiHit(AttackOutcome o)
    {
        var a = o.Context;
        if (a.Target is not Creature t || t.IsDead || Creature is not { } r) return;
        // tabletop: a creature without a head can't lose it (classic: only immunity to critical hits, as NWN)
        if (KensaiRules.Vorpal(o) && (!ForkRaceGaps.Tabletop(_world) || ForkRaceGaps.HasHead(_world, t))
            || KensaiRules.Disrupts(a) && SavingThrow(t, NwRules.SaveWill, DisruptionDc, NwRules.SaveTypeAll, a.Attacker) == 0)
        {
            ApplyEffect(MakeEffect("DEATH", a.Attacker, 1, 1), t, 0);
            o.Killed = HitPoints.IsDead(t);
        }
        else if (!r.IsCriticalImmune(a) && KensaiRules.Wounds(a))
            ApplyEffect(MakeEffect("ABILITY_DECREASE", a.Attacker, NwRules.AbilityCon, 1), t, -1);
    }
}
