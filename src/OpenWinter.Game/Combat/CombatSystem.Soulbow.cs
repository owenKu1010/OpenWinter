using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

public sealed partial class CombatSystem
{
    /// <summary>
    /// A mind arrow that hit (Complete Psionic 36-37): the psychic strike it carried is spent (its dice are in the damage
    /// already), Knife to the Soul takes its ability points, and a wounding arrow a point of Constitution. A suppression
    /// arrow dispels (Expanded Psionics Handbook 167: as a targeted dispel psionics, three arrows a day), and an arrow named
    /// to dislocate sends away a target that fails a Will save (DC 17): 1-100 miles off, which here is out of the area for
    /// good. Players and plot creatures stay where they are.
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
        bool dislocate = SoulbowRules.TakeDislocation(a);
        if (o.Killed || t.IsDead) return;
        if (points > 0) ApplyEffect(MakeEffect("ABILITY_DECREASE", a.Attacker, ability, points), t, -1);
        if (Creature is { } r && !r.IsCriticalImmune(a) && SoulbowRules.Wounds(a))
            ApplyEffect(MakeEffect("ABILITY_DECREASE", a.Attacker, NwRules.AbilityCon, 1), t, -1);
        if (SoulbowRules.TakeSuppression(a))
        {
            o.Feedback.Add("Suppression");
            var dispel = MakeEffect("DISPELMAGICALL", a.Attacker, SoulbowRules.SuppressionLevel);
            dispel.CasterLevel = SoulbowRules.SuppressionLevel;
            ApplyEffect(dispel, t, 0);
        }
        if (dislocate)
        {
            o.Feedback.Add("Dislocator");
            if (CreatureRules.RollSave(_world, t, NwRules.SaveWill, SoulbowRules.DislocatorDc, versus: a.Attacker, random: n => a.Dice.Roll(n) - 1) == CreatureRules.SaveFailed
                && !t.IsPC && !t.Plot && t.Area != null)
            {
                t.Actions.Clear();
                Movement.Stop(t);
                _world.ToLimbo(t);
            }
        }
    }
}
