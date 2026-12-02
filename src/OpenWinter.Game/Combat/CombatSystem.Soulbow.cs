using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

public sealed partial class CombatSystem
{
    /// <summary>
    /// A mind arrow that hit (Complete Psionic 36-37; the psychic strike it carried is <see cref="SoulknifeHit"/>'s): a
    /// wounding arrow takes a point of Constitution. A suppression
    /// arrow is a targeted dispel psionics (Expanded Psionics Handbook 167; three arrows a day): each power on the target
    /// goes on 1d20 + 15 against 11 + its manifester level, and spells are left alone. An arrow named to dislocate sends
    /// away a target that fails a Will save (DC 17): 1-100 miles off, which here is a round a mile away from play
    /// (<see cref="World.SendAway"/>, request 93; players and plot creatures too) and then back where it stood.
    /// </summary>
    void SoulbowHit(AttackOutcome o)
    {
        var a = o.Context;
        if (!SoulbowRules.IsShot(a) || a.Target is not Creature t) return;
        bool dislocate = SoulbowRules.TakeDislocation(a);
        if (o.Killed || t.IsDead) return;
        if (Creature is { } r && !r.IsCriticalImmune(a) && SoulbowRules.Wounds(a))
            ApplyEffect(MakeEffect("ABILITY_DECREASE", a.Attacker, NwRules.AbilityCon, 1), t, -1);
        if (SoulbowRules.TakeSuppression(a))
        {
            o.Feedback.Add("Suppression");
            Suppress(a, t);
        }
        if (dislocate)
        {
            o.Feedback.Add("Dislocator");
            if (CreatureRules.RollSave(_world, t, NwRules.SaveWill, SoulbowRules.DislocatorDc, versus: a.Attacker, random: n => a.Dice.Roll(n) - 1) == CreatureRules.SaveFailed
                && t.Area != null)
                _world.SendAway(t, (float)(a.Dice.Roll(100) * SoulbowRules.DislocationSecondsAMile));
        }
    }

    /// <summary>
    /// A targeted dispel psionics from a suppression weapon (Expanded Psionics Handbook 167): each power on the target goes on
    /// 1d20 + 15 against 11 + its manifester level; spells are left alone.
    /// </summary>
    void Suppress(AttackContext a, Creature t)
    {
        var fx = _world.System<EffectSystem>();
        var powers = t.Effects.Where(e => SoulbowRules.Suppressible(_world, e))
            .GroupBy(e => e.LinkId.Length > 0 ? e.LinkId : "spell " + e.SpellId)
            .Select(g => (Level: g.Max(e => e.CasterLevel), Effects: g.ToHashSet()))
            .ToList();
        foreach (var p in powers)
            if (a.Dice.Roll(20) + SoulbowRules.SuppressionCheck >= 11 + p.Level) fx.RemoveWhere(t, p.Effects.Contains);
    }
}
