#include "ow_inc"
#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    object oArea = GetArea(oPC);
    int n = OW_GroundPatchRect(oArea, Vector(10.0, 20.0, 0.0), Vector(40.0, 28.0, 0.0), 1);
    SetCustomToken(9040, IntToString(n));
    AcSay("patch " + IntToString(n));
}
