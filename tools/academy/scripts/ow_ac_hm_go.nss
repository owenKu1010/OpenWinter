#include "ow_ac_new_inc"
void main()
{
    object oPC = GetPCSpeaker();
    int c = OW_ClaimHome(oPC);
    object oHome = OW_EnterHome(oPC);
    SetCustomToken(9100, IntToString(c));
    SetCustomToken(9101, GetIsObjectValid(oHome) ? "1" : "0");
    AcSay("home claim " + IntToString(c) + " enter " + GetTag(oHome));
}
