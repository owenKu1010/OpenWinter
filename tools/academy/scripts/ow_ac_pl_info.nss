#include "ow_inc"
#include "ow_ac_inc"
void main()
{
    object oArea = GetArea(GetPCSpeaker());
    SetCustomToken(9030, OW_AreaPlane(oArea));
    int i;
    for (i = 2; i <= 9; i++) SetCustomToken(9030 + i, IntToString(OW_PlaneTrait(oArea, i)));
    string sLayer = GetLocalString(oArea, "OW_PLANE_LAYER");
    if (sLayer == "") sLayer = "-";
    SetCustomToken(9040, sLayer);
    SetCustomToken(9041, IntToString(GetLocalInt(oArea, "OW_PLANE_SPIRE_MILES")));
    AcSay("plane info " + OW_AreaPlane(oArea) + " element " + IntToString(OW_PlaneTrait(oArea, 5)) + " layer " + sLayer + " spire " + IntToString(GetLocalInt(oArea, "OW_PLANE_SPIRE_MILES")));
}
