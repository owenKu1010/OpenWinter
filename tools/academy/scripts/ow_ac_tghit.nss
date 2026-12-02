#include "ow_inc"
#include "ow_ac_t_inc"
// A target is struck at: the tutorial's dummy (AC_PASS) tells its station. Not in ow_ac_tgcalm, which is the heartbeat too:
// the last attacker is remembered, and the station would pass again by itself when it is seen a second time.
void main()
{
    int nStation = GetLocalInt(OBJECT_SELF, "AC_PASS");
    if (nStation == 3 && GetIsPC(GetLastAttacker())) AcTutorPass(GetLastAttacker(), nStation);
    DelayCommand(0.2, ClearAllActions(TRUE));
}
