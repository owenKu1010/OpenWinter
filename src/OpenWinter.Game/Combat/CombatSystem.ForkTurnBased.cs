using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

public sealed partial class CombatSystem
{
    /// <summary>What is added to a creature's initiative roll: the same as <see cref="TellInitiative"/> adds (to be merged with it).</summary>
    public int InitiativeModifier(Creature c)
    {
        int bonus = CreatureRules.AbilityModifier(_world, c, NwRules.AbilityDex);
        if (HasFeat(c, FeatImprovedInitiative)) bonus += RI("IMPROVED_INITIATIVE_BONUS", 4);
        if (HasFeat(c, FeatEpicSuperiorInitiative)) bonus += RI("EPIC_SUPERIOR_INITIATIVE_BONUS", 8);
        if (HasFeat(c, FeatBlooded)) bonus += RI("BLOODED_INITIATIVE_BONUS", 2);
        if (HasFeat(c, FeatThug)) bonus += RI("THUG_INITIATIVE_BONUS", 2);
        bonus += c.Overrides?.InitiativeModifier ?? 0;
        if (ForkClassRules.Pnp(_world)) bonus += ForkClassRules.AbilityCheckPenalty(c);
        return bonus + DervishRules.InitiativeBonus(_world, c) + ForkRogueClassRules.InitiativeBonus(_world, c);
    }
}
