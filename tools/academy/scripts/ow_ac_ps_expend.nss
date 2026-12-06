#include "ow_inc"
#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    OW_PsionicFocus(oPC, OW_PSIONIC_FOCUS_EXPEND);
    AcSay("psi focus " + IntToString(OW_PsionicFocus(oPC)));
}
