#include "ow_inc"
#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    int nNow = OW_PowerPointsOf(oPC);
    int nMax = OW_PowerPointsOf(oPC, 1);
    int nLevel = OW_PowerPointsOf(oPC, 3);
    SetCustomToken(9050, IntToString(nNow));
    SetCustomToken(9051, IntToString(nMax));
    SetCustomToken(9052, IntToString(nLevel));
    AcSay("psi points " + IntToString(nNow) + "/" + IntToString(nMax) + " level " + IntToString(nLevel));
}
