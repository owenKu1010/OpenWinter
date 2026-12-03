#include "ow_ac_a_inc"
void main()
{
    object oPC = GetPCSpeaker();
    AcFoesGone(GetArea(oPC));
    AcHeal();
    AcClear();
    DeleteLocalInt(oPC, "AC_A_TIER");
    DeleteLocalInt(oPC, "AC_A_COUNT");
    AcJump("WP_A_START");
}
