#include "ow_inc"
#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    object oArea = GetArea(oPC);
    object oKnight = GetObjectByTag("TG_Y_KNIGHT");
    OW_SetOrder(oKnight, "academy", 1);
    int n = OW_SetOrder(oPC, "academy", 3);
    SetCustomToken(9040, IntToString(n));
    AcSay("order me " + IntToString(n));
}
