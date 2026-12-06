#include "ow_ac_new_inc"
void main()
{
    object oPC = GetPCSpeaker();
    int bOn = OW_SystemOn("INCARNUM");
    int n = GetLevelByClass(76, oPC) + GetLevelByClass(77, oPC) + GetLevelByClass(78, oPC);
    SetCustomToken(9107, IntToString(bOn));
    SetCustomToken(9108, IntToString(OW_IsClassic()));
    SetCustomToken(9109, IntToString(n));
    AcSay("incarnum on " + IntToString(bOn) + " classic " + IntToString(OW_IsClassic()) + " levels " + IntToString(n));
}
