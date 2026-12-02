#include "ow_inc"
#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    object oArea = GetArea(oPC);
    SetCustomToken(9041, IntToString(OW_Age(oPC)));
    SetCustomToken(9042, IntToString(OW_Age(oPC, OW_AGE_CATEGORY, -1)));
    SetCustomToken(9043, IntToString(OW_Age(oPC, OW_AGE_PHYSICAL)));
    SetCustomToken(9044, IntToString(OW_GetFatigue(oPC)));
    SetCustomToken(9045, IntToString(OW_CampaignHours()));
    AcSay("show fatigue " + IntToString(OW_GetFatigue(oPC)) + " hours " + IntToString(OW_CampaignHours()));
}
