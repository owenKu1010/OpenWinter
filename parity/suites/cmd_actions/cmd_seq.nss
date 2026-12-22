// Script actions for a creature SetCommandable(FALSE) locked it, in the shape of the stock henchman
// disarming sequence (x0_inc_henai bkAttemptToDisarmTrap):
//   ClearAllActions; ActionUseSkill(SKILL_DISABLE_TRAP, trap); ActionDoCommand(done=1);
//   ActionDoCommand(SetCommandable(TRUE)); SetCommandable(FALSE);
// Logs GetCommandable as it starts, after ClearAllActions, and after queueing.
#include "parity_inc"

void main()
{
    object o = OBJECT_SELF;
    object t = GetLocalObject(o, "TRAP");
    string k = GetLocalString(o, "KEY");
    PLogI(k + ".in.cmd", GetCommandable(o));
    ClearAllActions();
    PLogI(k + ".in.afterclear", GetCommandable(o));
    ActionUseSkill(SKILL_DISABLE_TRAP, t);
    ActionDoCommand(SetLocalInt(o, "done", 1));
    ActionDoCommand(SetCommandable(TRUE, o));
    SetCommandable(FALSE, o);
    PLogI(k + ".in.afterqueue", GetCommandable(o));
}
