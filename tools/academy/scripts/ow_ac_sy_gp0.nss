#include "ow_inc"
#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    object oArea = GetArea(oPC);
    int n = OW_GroundPatchRemove(oArea, 0);
    SetCustomToken(9040, IntToString(n));
    AcSay("patch remove " + IntToString(n));
}
