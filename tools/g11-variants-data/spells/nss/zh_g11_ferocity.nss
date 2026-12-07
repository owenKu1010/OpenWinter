// Ferocity (City, barbarian, feat 29102): immediate. Str and Dex +4 (11th +6, 20th +8), -2 on ranged attacks within 30 ft, for
// 4 (11th 5, 17th 6) + Constitution modifier rounds; then sickened until the encounter ends (not from 17th). 14th: +1 dodge AC
// and Reflex while ferocious (17th +2).
#include "ow_inc"
const string ZH_TAG = "ZH_G11_FEROCITY";

void ZhEnd(object oMe, int nSerial)
{
    if (GetLocalInt(oMe, ZH_TAG) != nSerial) return;
    OW_Revoke(oMe, "g11ferocity/");
    if (GetLevelByClass(CLASS_TYPE_BARBARIAN, oMe) < 17 && !GetIsDead(oMe))
        ApplyEffectToObject(DURATION_TYPE_PERMANENT, TagEffect(ExtraordinaryEffect(OW_EffectSickened()), "OW_UNTIL_ENCOUNTER_END"), oMe);
}

void main()
{
    object oMe = OBJECT_SELF;
    effect e = GetFirstEffect(oMe);
    while (GetIsEffectValid(e))
    {
        if (GetEffectTag(e) == ZH_TAG) { SendMessageToPC(oMe, "你已经处于凶暴状态。"); return; }
        e = GetNextEffect(oMe);
    }
    int nLevel = GetLevelByClass(CLASS_TYPE_BARBARIAN, oMe);
    int nBonus = nLevel >= 20 ? 8 : nLevel >= 11 ? 6 : 4;
    int nRounds = (nLevel >= 17 ? 6 : nLevel >= 11 ? 5 : 4) + GetAbilityModifier(ABILITY_CONSTITUTION, oMe);
    if (nRounds < 1) nRounds = 1;
    float fDur = RoundsToSeconds(nRounds);
    effect eAll = EffectLinkEffects(EffectAbilityIncrease(ABILITY_STRENGTH, nBonus), EffectAbilityIncrease(ABILITY_DEXTERITY, nBonus));
    eAll = EffectLinkEffects(eAll, EffectVisualEffect(VFX_DUR_CESSATE_POSITIVE));
    if (nLevel >= 14)
    {
        int nDodge = nLevel >= 17 ? 2 : 1;
        eAll = EffectLinkEffects(eAll, EffectACIncrease(nDodge, AC_DODGE_BONUS));
        eAll = EffectLinkEffects(eAll, EffectSavingThrowIncrease(SAVING_THROW_REFLEX, nDodge));
    }
    ApplyEffectToObject(DURATION_TYPE_TEMPORARY, TagEffect(ExtraordinaryEffect(eAll), ZH_TAG), oMe, fDur);
    OW_Grant(oMe, "g11ferocity/1", "Attack|Ranged,Within30", "untyped", -2);
    int nSerial = GetLocalInt(oMe, ZH_TAG) + 1;
    SetLocalInt(oMe, ZH_TAG, nSerial);
    DelayCommand(fDur, ZhEnd(oMe, nSerial));
}
