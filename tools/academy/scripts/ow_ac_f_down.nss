#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    DeleteLocalInt(oPC, "OW_FLY_WANT");
    AcSay("ow_ac_f_down");
}
