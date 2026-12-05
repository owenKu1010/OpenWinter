#include "ow_ac_inc"
void main()
{
    object oItem = CreateItemOnObject("nw_it_mpotion002", GetPCSpeaker(), 1, "AC_PORTAL_KEY");
    AcSay("portal key " + (GetIsObjectValid(oItem) ? "yes" : "no"));
}
