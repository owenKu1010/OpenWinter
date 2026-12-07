// Counterattack (PHB2, fighter 12, feat 29024): full round, one melee attack at the highest bonus; until the next turn one free
// counterattack against a foe that attacks in melee.
#include "ow_inc"
void main()
{
    object oMe = OBJECT_SELF, oT = GetSpellTargetObject();
    if (!GetIsObjectValid(oT) || oT == oMe) return;
    if (OW_FreeAttack(oMe, oT) < 0) { SendMessageToPC(oMe, "够不着目标。"); return; }
    SetLocalInt(oMe, "OW_COUNTERATTACK", 1);
    DelayCommand(6.0, DeleteLocalInt(oMe, "OW_COUNTERATTACK"));
}
