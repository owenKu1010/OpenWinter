// Aura of Protection (Unearthed Arcana, abjurer, feat 28534): standard action; deflection AC and resistance saving throw bonus
// equal to the Intelligence modifier for 1 minute, ending with the first attack against the caster or the first saving throw
// (which still gets the bonus).
#include "ow_inc"

void main()
{
    object oMe = OBJECT_SELF;
    int nInt = GetAbilityModifier(ABILITY_INTELLIGENCE, oMe);
    if (nInt < 1) return;
    effect e = GetFirstEffect(oMe);
    while (GetIsEffectValid(e))
    {
        if (GetEffectTag(e) == "OW_UNTIL_ATTACK_OR_SAVE" && GetEffectSpellId(e) == GetSpellId()) RemoveEffect(oMe, e);
        e = GetNextEffect(oMe);
    }
    effect eLink = EffectLinkEffects(EffectACIncrease(nInt, AC_DEFLECTION_BONUS),
                                     OW_EffectBonusType(EffectSavingThrowIncrease(SAVING_THROW_ALL, nInt), "resistance"));
    ApplyEffectToObject(DURATION_TYPE_TEMPORARY, TagEffect(SupernaturalEffect(eLink), "OW_UNTIL_ATTACK_OR_SAVE"), oMe, 60.0);
}
