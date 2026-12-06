#include "ow_ac_new_inc"
// The variants desk: the variants of the player's first class (token 9121; "-" when none).
void main()
{
    object oPC = GetPCSpeaker();
    string s = OW_GetClassVariants(oPC, GetClassByPosition(1, oPC));
    SetCustomToken(9121, s == "" ? "-" : s);
    AcLog("variants [" + s + "]");
}
