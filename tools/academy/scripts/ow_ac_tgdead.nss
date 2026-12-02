// A target dies: it comes back after a round.
#include "ow_ac_tg_inc"

void main()
{
    object oSpot = GetWaypointByTag("SP_" + GetSubString(GetTag(OBJECT_SELF), 3, 20));
    AssignCommand(GetModule(), DelayCommand(6.0, AcTargetBack(oSpot)));
}
