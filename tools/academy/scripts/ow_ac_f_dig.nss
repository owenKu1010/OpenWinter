#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    SetLocalInt(oPC, "OW_BURROW", 20); SetLocalInt(oPC, "OW_BURROW_WANT", 1);
    AcSay("ow_ac_f_dig");
}
