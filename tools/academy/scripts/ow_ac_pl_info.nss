#include "ow_inc"
#include "ow_ac_inc"
void main()
{
    object oArea = GetArea(GetPCSpeaker());
    SetCustomToken(9030, OW_AreaPlane(oArea));
    int i;
    for (i = 2; i <= 9; i++) SetCustomToken(9030 + i, IntToString(OW_PlaneTrait(oArea, i)));
    AcSay("plane info " + OW_AreaPlane(oArea));
}
