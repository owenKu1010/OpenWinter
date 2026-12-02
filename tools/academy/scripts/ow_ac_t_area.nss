// Someone enters the tutorial: who has been through it goes on to the hall, others meet the first helper.
#include "ow_inc"
#include "ow_ac_t_inc"
void main()
{
    object oPC = GetEnteringObject();
    if (!GetIsPC(oPC)) return;
    if (!GetLocalInt(oPC, "AC_T_HERE") && AcTutorOver(oPC))
    {
        AcTutorLog(oPC, "known");
        AssignCommand(oPC, DelayCommand(1.0, JumpToObject(GetWaypointByTag("WP_H_START"))));
        return;
    }
    SetLocalInt(oPC, "AC_T_HERE", TRUE);
    AcTutorJournal(oPC, 1);
    if (GetDistanceBetween(oPC, GetWaypointByTag("WP_T_START")) < 10.0) DelayCommand(3.0, AcTutorMeet(0, oPC));
}
