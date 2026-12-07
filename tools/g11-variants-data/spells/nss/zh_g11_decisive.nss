// Decisive Strike (PHB2, monk, feat 29028): full round, one unarmed or kama attack at -2 (5th -1, 9th none); a hit deals double damage, and so does the rest until the next turn.
#include "ow_inc"
void ZhEnd(object oMe) { OW_Revoke(oMe, "g11decisive/"); }

void ZhDouble(object oMe)
{
    ApplyEffectToObject(DURATION_TYPE_TEMPORARY, TagEffect(ExtraordinaryEffect(EffectVisualEffect(VFX_DUR_CESSATE_POSITIVE)), "OW_DOUBLE_DAMAGE"), oMe, 6.0);
}

// the nearest other living foe within reach
object ZhSecond(object oMe, object oFirst)
{
    int n = 1;
    object o = GetNearestCreature(CREATURE_TYPE_IS_ALIVE, TRUE, oMe, n);
    while (GetIsObjectValid(o) && GetDistanceBetween(oMe, o) <= 3.0)
    {
        if (o != oFirst && GetIsEnemy(o, oMe)) return o;
        o = GetNearestCreature(CREATURE_TYPE_IS_ALIVE, TRUE, oMe, ++n);
    }
    return OBJECT_INVALID;
}

void main()
{
    object oMe = OBJECT_SELF, oT = GetSpellTargetObject();
    if (!GetIsObjectValid(oT) || oT == oMe) return;
    object oW = GetItemInSlot(INVENTORY_SLOT_RIGHTHAND, oMe);
    if (GetIsObjectValid(oW) && GetBaseItemType(oW) != BASE_ITEM_KAMA) { SendMessageToPC(oMe, "要徒手或用武僧特殊武器。"); return; }
    int nLevel = GetLevelByClass(CLASS_TYPE_MONK, oMe);
    int nPen = nLevel >= 9 ? 0 : nLevel >= 5 ? 1 : 2;
    // 740-6: stunning fist DC +2 until the next turn; from 11th two attacks on different foes.
    OW_Grant(oMe, "g11decisive/1", "StunDC", "untyped", 2);
    DelayCommand(6.0, ZhEnd(oMe));
    if (nPen > 0) ApplyEffectToObject(DURATION_TYPE_TEMPORARY, TagEffect(ExtraordinaryEffect(EffectAttackDecrease(nPen)), "ZH_G11_DECISIVE"), oMe, 6.0);
    ApplyEffectToObject(DURATION_TYPE_TEMPORARY, TagEffect(ExtraordinaryEffect(EffectVisualEffect(VFX_DUR_CESSATE_NEUTRAL)), "OW_NEXT_ATTACK|DOUBLE"), oMe, 6.0);
    int nHit = OW_FreeAttack(oMe, oT);
    if (nHit < 0) SendMessageToPC(oMe, "够不着目标。");
    else if (nHit > 0) ZhDouble(oMe);
    if (nLevel >= 11)
    {
        object o = ZhSecond(oMe, oT);
        if (GetIsObjectValid(o))
        {
            ApplyEffectToObject(DURATION_TYPE_TEMPORARY, TagEffect(ExtraordinaryEffect(EffectVisualEffect(VFX_DUR_CESSATE_NEUTRAL)), "OW_NEXT_ATTACK|DOUBLE"), oMe, 6.0);
            if (OW_FreeAttack(oMe, o) > 0 && nHit <= 0) ZhDouble(oMe);
        }
    }
    effect e = GetFirstEffect(oMe);
    while (GetIsEffectValid(e))
    {
        if (GetEffectTag(e) == "ZH_G11_DECISIVE") RemoveEffect(oMe, e);
        e = GetNextEffect(oMe);
    }
}
