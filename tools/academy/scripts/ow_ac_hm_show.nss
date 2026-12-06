#include "ow_ac_new_inc"
void main()
{
    object oPC = GetPCSpeaker();
    SetCustomToken(9101, IntToString(OW_HasHome(oPC)));
    AcSay("home has " + IntToString(OW_HasHome(oPC)));
}
