using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

public sealed partial class CombatSystem
{
    /// <summary>Request 416 (3): <paramref name="victim"/> is afraid of <paramref name="source"/> for some rounds: panicked (the frightened effect) or shaken (-2 on attacks, saves and skills; the Shaken tag).</summary>
    public void Frighten(Creature source, Creature victim, int rounds, bool panic)
    {
        float seconds = Math.Max(1, rounds) * RoundSeconds;
        if (panic) { ApplyEffect(MakeEffect("FRIGHTENED", source), victim, seconds); return; }
        var shaken = MakeEffect("ATTACK_DECREASE", source, 2, CombatK.AttackBonusMisc);
        shaken.Tag = ForkClassRules.ShakenTag;
        ApplyEffect(shaken, victim, seconds);
        ApplyEffect(MakeEffect("SAVING_THROW_DECREASE", source, NwRules.SaveAll, 2, NwRules.SaveTypeAll), victim, seconds);
        ApplyEffect(MakeEffect("SKILL_DECREASE", source, NwRules.SkillAll, 2), victim, seconds);
    }
}
