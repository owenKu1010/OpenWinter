#include "ow_inc"
#include "ow_ac_t_inc"
void main()
{
    object oPC = GetEnteringObject();
    if (GetIsPC(oPC)) AcTutorPass(oPC, GetLocalInt(OBJECT_SELF, "STATION"));
}
