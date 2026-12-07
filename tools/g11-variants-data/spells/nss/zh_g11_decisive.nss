// Decisive Strike (PHB2, monk, feat 29028): full round, one unarmed or kama attack at -2 (5th -1, 9th none); a hit deals double damage, and so does the rest until the next turn.
#include "ow_inc"
void main()
{
    object oMe = OBJECT_SELF, oT = GetSpellTargetObject();
    if (!GetIsObjectValid(oT) || oT == oMe) return;
    object oW = GetItemInSlot(INVENTORY_SLOT_RIGHTHAND, oMe);
    if (GetIsObjectValid(oW) && GetBaseItemType(oW) != BASE_ITEM_KAMA) { SendMessageToPC(oMe, "要徒手或用武僧特殊武器。"); return; }
    int nLevel = GetLevelByClass(CLASS_TYPE_MONK, oMe);
    int nPen = nLevel >= 9 ? 0 : nLevel >= 5 ? 1 : 2;
    if (nPen > 0) ApplyEffectToObject(DURATION_TYPE_TEMPORARY, TagEffect(ExtraordinaryEffect(EffectAttackDecrease(nPen)), "OW_NEXT_ATTACK"), oMe, 6.0);
    ApplyEffectToObject(DURATION_TYPE_TEMPORARY, TagEffect(ExtraordinaryEffect(EffectVisualEffect(VFX_DUR_CESSATE_NEUTRAL)), "OW_NEXT_ATTACK|DOUBLE"), oMe, 6.0);
    int nHit = OW_FreeAttack(oMe, oT);
    if (nHit < 0) SendMessageToPC(oMe, "够不着目标。");
    else if (nHit > 0) ApplyEffectToObject(DURATION_TYPE_TEMPORARY, TagEffect(ExtraordinaryEffect(EffectVisualEffect(VFX_DUR_CESSATE_POSITIVE)), "OW_DOUBLE_DAMAGE"), oMe, 6.0);
}
