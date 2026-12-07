// Elusive Attack (PHB2, fighter 6, feat 29023): full round, one attack at full bonus, +2 dodge AC until the next turn (11th +4, 16th +6).
#include "ow_inc"
void main()
{
    object oMe = OBJECT_SELF, oT = GetSpellTargetObject();
    if (!GetIsObjectValid(oT) || oT == oMe) return;
    int nLevel = GetLevelByClass(CLASS_TYPE_FIGHTER, oMe);
    int nAC = nLevel >= 16 ? 6 : nLevel >= 11 ? 4 : 2;
    ApplyEffectToObject(DURATION_TYPE_TEMPORARY, ExtraordinaryEffect(EffectACIncrease(nAC, AC_DODGE_BONUS)), oMe, 6.0);
    if (OW_FreeAttack(oMe, oT) < 0) SendMessageToPC(oMe, "够不着目标。");
}
