#include "ow_inc"
#include "ow_ac_t_inc"
// A spell is cast at a target: the tutorial's ones (AC_PASS) tell their station.
void main()
{
    int nStation = GetLocalInt(OBJECT_SELF, "AC_PASS");
    if (nStation == 4 && GetIsPC(GetLastSpellCaster())) AcTutorPass(GetLastSpellCaster(), nStation);
    DelayCommand(0.2, ClearAllActions(TRUE));
}
