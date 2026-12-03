#include "ow_inc"
#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    OW_PsiTempPoints(oPC, 20, 600.0, "ow_ac");
    AcSay("psi temp " + IntToString(OW_PsiTempPointsLeft(oPC)));
}
