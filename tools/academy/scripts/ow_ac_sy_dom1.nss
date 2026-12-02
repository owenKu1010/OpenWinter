#include "ow_inc"
#include "ow_ac_inc"
void AcDomEnd(object oPC)
{
    int n = OW_Dominate(oPC, OBJECT_INVALID);
    WriteTimestampedLogEntry("VISUAL|note|academy|dominate ended " + IntToString(n) + " lord valid " + IntToString(GetIsObjectValid(OW_GetDominatedBy(oPC))));
}
void main()
{
    object oPC = GetPCSpeaker();
    object oLord = GetObjectByTag("TG_Y_LORD");
    int n = OW_Dominate(oPC, oLord);
    SetCustomToken(9040, IntToString(n));
    AcSay("dominate " + IntToString(n));
    AcSay("dominated by valid " + IntToString(GetIsObjectValid(OW_GetDominatedBy(oPC))));
    DelayCommand(20.0, AcDomEnd(oPC));
}
