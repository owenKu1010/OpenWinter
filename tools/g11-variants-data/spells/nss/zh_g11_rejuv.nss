// Spontaneous Rejuvenation (PHB2, druid, feat 29021): standard, give up a prepared spell; every ally within 30 ft (self included)
// regains hit points equal to its level each round for 3 rounds; does not stack. The player picks the spell (callback zh_g11_rejuv2).
#include "ow_inc"
void main()
{
    object oMe = OBJECT_SELF;
    if (GetIsPC(oMe) && OW_SpendPreparedAsk(oMe, "自发回春：放弃哪个法术？", "zh_g11_rejuv2", CLASS_TYPE_DRUID, 1) >= 0) return;
    SetLocalInt(oMe, "OW_SPENT_LEVEL", OW_SpendPrepared(oMe, CLASS_TYPE_DRUID, 1));
    ExecuteScript("zh_g11_rejuv2", oMe);
}
