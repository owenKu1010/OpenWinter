// Pool of Healing (CC, cleric 7, feat 29062): heals the target up to what the pool still holds; positive energy against the undead.
#include "ow_inc"
void main()
{
    object oMe = OBJECT_SELF, oT = GetSpellTargetObject();
    if (!GetIsObjectValid(oT)) oT = oMe;
    int nLeft = OW_HealPoolLeft(oMe, 29062);
    if (nLeft <= 0) { SendMessageToPC(oMe, "医疗之池今天已经用完。"); return; }
    int nSpent = OW_HealPoolHeal(oMe, 29062, oT, nLeft);
    SendMessageToPC(oMe, "医疗之池用去" + IntToString(nSpent) + "点，剩下" + IntToString(OW_HealPoolLeft(oMe, 29062)) + "点。");
}
