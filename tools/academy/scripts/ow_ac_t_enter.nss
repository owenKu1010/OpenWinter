// A station of the tutorial is reached.
#include "ow_inc"
#include "ow_ac_t_inc"
void main()
{
    object oPC = GetEnteringObject();
    if (GetIsPC(oPC)) DelayCommand(1.0, AcTutorMeet(GetLocalInt(OBJECT_SELF, "STATION"), oPC));
}
