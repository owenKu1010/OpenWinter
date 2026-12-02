#include "ow_inc"
#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    object oArea = GetArea(oPC);
    int n = OW_GroundPatchRect(oArea, Vector(10.0, 30.0, 0.0), Vector(40.0, 38.0, 0.0), 2);
    SetCustomToken(9040, IntToString(n));
    AcSay("patch " + IntToString(n));
}
