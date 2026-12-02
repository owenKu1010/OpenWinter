#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    SetLocalInt(oPC, "OW_FLY_SPEED", 60); SetLocalInt(oPC, "OW_FLY_MAN", 4); SetLocalInt(oPC, "OW_FLY_HD", 0);
    AcSay("ow_ac_f_wing");
}
