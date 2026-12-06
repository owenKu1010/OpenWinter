#include "ow_ac_new_inc"
// The variants desk: tries to give the player the fighter variant Thug (fork_variant); the answer code goes to token 9120.
// 1 given, -2 not that class, -4 had it, -5 conflicts, -6 too late (taken at level 1), -7 classic rules or variants off.
void main()
{
    object oPC = GetPCSpeaker();
    int n = OW_AddClassVariant(oPC, CLASS_TYPE_FIGHTER, "Thug");
    SetCustomToken(9120, IntToString(n));
    AcLog("variant thug " + IntToString(n));
}
