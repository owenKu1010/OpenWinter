// A station of reading is read: it is passed, and on to the next one.
#include "ow_inc"
#include "ow_ac_t_inc"
void main()
{
    object oPC = GetPCSpeaker();
    AcTutorPass(oPC, GetLocalInt(OBJECT_SELF, "STATION"));
    AcTutorGo(oPC, StringToInt(GetStringRight(GetLocalString(OBJECT_SELF, "NEXT"), 1)));
}
