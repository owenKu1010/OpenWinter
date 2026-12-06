#include "ow_inc"
#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    object oArea = GetArea(oPC);
    int n = OW_StatusClear(oPC, "ac_test");
    SetCustomToken(9040, IntToString(n));
    AcSay("status clear " + IntToString(n));
}
