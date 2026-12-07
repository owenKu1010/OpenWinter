#include "ow_ac_lg_inc"
void main()
{
    ApplyEffectToObject(DURATION_TYPE_PERMANENT, EffectCurse(1, 1, 1, 1, 1, 1), GetPCSpeaker());
    AcLog("legend cursed");
}
