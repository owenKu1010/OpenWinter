// Overpowering Attack (PHB2, fighter 16, feat 29025): full round, one attack at full bonus; it and the attacks until the next turn deal double damage.
#include "ow_inc"
void main()
{
    object oMe = OBJECT_SELF, oT = GetSpellTargetObject();
    if (!GetIsObjectValid(oT) || oT == oMe) return;
    ApplyEffectToObject(DURATION_TYPE_TEMPORARY, TagEffect(ExtraordinaryEffect(EffectVisualEffect(VFX_DUR_CESSATE_NEUTRAL)), "OW_DOUBLE_DAMAGE"), oMe, 6.0);
    if (OW_FreeAttack(oMe, oT) < 0) SendMessageToPC(oMe, "够不着目标。");
}
