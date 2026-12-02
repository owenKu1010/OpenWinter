#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    SetLocalInt(oPC, "OW_FLY_WANT", 1);
    AcSay("ow_ac_f_up");
}
