#include "ow_inc"
#include "ow_ac_t_inc"
void main()
{
    SetLocalInt(GetPCSpeaker(), "AC_T_NEW", TRUE);
    AcTutorLog(GetPCSpeaker(), "new");
    AcTutorGo(GetPCSpeaker(), 1);
}
