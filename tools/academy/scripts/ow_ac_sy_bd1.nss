#include "ow_inc"
#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    object oArea = GetArea(oPC);
    int n = OW_SetAreaBounds(oArea, Vector(25.0, 25.0, 0.0), 12.0);
    SetCustomToken(9040, IntToString(n));
    AcSay("bounds " + IntToString(n));
}
