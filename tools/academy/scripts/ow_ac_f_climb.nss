#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    SetLocalInt(oPC, "OW_CLIMB", 1); SetLocalInt(oPC, "OW_CEILING", 1);
    AcSay("ow_ac_f_climb");
}
