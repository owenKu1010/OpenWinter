#include "ow_inc"
#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    int bDone = OW_PowerPointsSpend(oPC, 5);
    AcSay("psi spend " + IntToString(bDone) + " temp " + IntToString(OW_PsiTempPointsLeft(oPC)));
}
