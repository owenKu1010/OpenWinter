#include "ow_inc"
#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    object oArea = GetArea(oPC);
    int n = OW_StatusSet(oPC, "ac_test", "", 1, "Academy test", "one line", "tried from the desk");
    SetCustomToken(9040, IntToString(n));
    AcSay("status " + IntToString(n));
}
