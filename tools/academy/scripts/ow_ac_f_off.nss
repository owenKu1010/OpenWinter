#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    DeleteLocalInt(oPC, "OW_FLY_SPEED"); DeleteLocalInt(oPC, "OW_FLY_MAN"); DeleteLocalInt(oPC, "OW_FLY_HD"); DeleteLocalInt(oPC, "OW_FLY_WANT"); DeleteLocalInt(oPC, "OW_BURROW"); DeleteLocalInt(oPC, "OW_BURROW_WANT"); DeleteLocalInt(oPC, "OW_CLIMB"); DeleteLocalInt(oPC, "OW_CEILING");
    AcSay("ow_ac_f_off");
}
