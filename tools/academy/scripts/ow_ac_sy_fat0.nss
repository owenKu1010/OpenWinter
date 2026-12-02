#include "ow_inc"
#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    object oArea = GetArea(oPC);
    int n = OW_Fatigue(oPC, 0);
    SetCustomToken(9040, IntToString(n));
    AcSay("fatigue " + IntToString(n));
}
