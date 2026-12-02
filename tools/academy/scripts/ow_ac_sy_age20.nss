#include "ow_inc"
#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    object oArea = GetArea(oPC);
    int a = OW_Age(oPC);
    int n = OW_AgeBy(oPC, 20);
    SetCustomToken(9040, IntToString(n));
    AcSay("age " + IntToString(n));
    AcSay("age years " + IntToString(a) + " to " + IntToString(OW_Age(oPC)) + " category " + IntToString(OW_Age(oPC, OW_AGE_CATEGORY)));
}
