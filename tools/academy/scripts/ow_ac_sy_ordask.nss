#include "ow_inc"
#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    object oArea = GetArea(oPC);
    object oKnight = GetObjectByTag("TG_Y_KNIGHT");
    int n = OW_OrderOwes(oPC, oKnight);
    SetCustomToken(9040, IntToString(n));
    AcSay("order owes " + IntToString(n));
    AcSay("order member valid " + IntToString(GetIsObjectValid(OW_OrderMember(oPC, 0))));
}
