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
        ApplyShaken(source, victim, seconds);
    }

    /// <summary>
    /// Shaken (PHB 3.5): -2 on attack rolls, saving throws and skill checks, and on ability checks. It is a condition of the engine's
    /// (<see cref="ForkConditions.Shaken"/>): every piece is marked, so the creature counts as shaken for every ability check the engine
    /// throws, and OW_HasCondition and OW_EndCondition find and end it whole.
    /// </summary>
    void ApplyShaken(Creature source, Creature victim, float seconds)
    {
        var shaken = MakeEffect("ATTACK_DECREASE", source, 2, CombatK.AttackBonusMisc);
        shaken.Tag = ForkClassRules.ShakenTag;
        ApplyEffect(ForkConditions.MarkEffect(shaken, ForkConditions.Shaken, 0, 0), victim, seconds);
        ApplyEffect(ForkConditions.MarkEffect(MakeEffect("SAVING_THROW_DECREASE", source, NwRules.SaveAll, 2, NwRules.SaveTypeAll), ForkConditions.Shaken, 0, 0), victim, seconds);
        ApplyEffect(ForkConditions.MarkEffect(MakeEffect("SKILL_DECREASE", source, NwRules.SkillAll, 2), ForkConditions.Shaken, 0, 0), victim, seconds);
    }
}
