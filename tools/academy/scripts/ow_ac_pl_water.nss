#include "ow_inc"
#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    int nRes = OW_PlaneTravel(oPC, "water", OBJECT_INVALID, OW_PLANE_PRECISE | OW_PLANE_WITH_PLAYERS | OW_PLANE_IGNORE_ANCHOR);
    AcSay("plane water travel " + IntToString(nRes));
}
