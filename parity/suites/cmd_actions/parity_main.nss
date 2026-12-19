// Script actions and ClearAllActions for a creature that SetCommandable(FALSE) locked.
//   cmd_seq (cmd_seq.nss): the stock henchman disarming sequence (x0_inc_henai bkAttemptToDisarmTrap):
//     ClearAllActions; ActionUseSkill(SKILL_DISABLE_TRAP); ActionDoCommand(done=1);
//     ActionDoCommand(SetCommandable(TRUE)); SetCommandable(FALSE);
//   cmd1 : commandable; sequence runs once (the stock path)
//   off1 : locked before the script runs
//   cmd2 : sequence, then the same sequence again 1 s later (heartbeat-like re-entry) while locked
//   off2 : locked first; two runs 1 s apart
//   clr1 : commandable, queue Wait(2 s)+DoCommand(done=1), ClearAllActions at 1.0 s  (control)
//   clr2 : same queue, SetCommandable(FALSE) at 0.5 s, ClearAllActions at 1.0 s
// Reads: GetCommandable / GetCurrentAction / done-local / GetIsTrapped.
#include "parity_inc"

object Actor(string sTag, float x, float y)
{
    object o = CreateObject(OBJECT_TYPE_CREATURE, "p_actor", PCentre(x, y));
    SetTag(o, sTag);
    SetAILevel(o, AI_LEVEL_NORMAL);
    ChangeToStandardFaction(o, STANDARD_FACTION_HOSTILE);
    int e; for (e = 5000; e <= 5012; e++) SetEventScript(o, e, "");
    ApplyEffectToObject(DURATION_TYPE_PERMANENT, EffectSkillIncrease(SKILL_DISABLE_TRAP, 50), o);
    return o;
}

object Trap(object a)
{
    vector v = GetPosition(a); v.x += 2.0;
    object t = CreateTrapAtLocation(16, Location(GetArea(a), v, 0.0), 1.0, "T_" + GetTag(a), STANDARD_FACTION_COMMONER, "", "");
    SetTrapDetectedBy(t, a, TRUE);
    return t;
}

void Report(string k, object a, object t)
{
    PLogI(k + ".cmd", GetCommandable(a));
    PLogI(k + ".act", GetCurrentAction(a));
    PLogI(k + ".done", GetLocalInt(a, "done"));
    PLogI(k + ".trapped", GetIsTrapped(t));
}

void Row(string k, int nLockFirst, int nReentry, float fY)
{
    object a = Actor("A_" + k, 0.0, fY);
    object t = Trap(a);
    SetLocalObject(a, "TRAP", t);
    SetLocalString(a, "KEY", k);
    PLogI(k + ".trapped0", GetIsTrapped(t));
    if (nLockFirst != 0) SetCommandable(FALSE, a);
    PLogI(k + ".cmd0", GetCommandable(a));
    DelayCommand(0.2, ExecuteScript("cmd_seq", a));
    if (nReentry != 0) DelayCommand(1.2, ExecuteScript("cmd_seq", a));
    DelayCommand(9.0, Report(k, a, t));
}

void ClearRow(string k, int nLock, float fY)
{
    object a = Actor("A_" + k, 0.0, fY);
    AssignCommand(a, ActionWait(2.0));
    AssignCommand(a, ActionDoCommand(SetLocalInt(a, "done", 1)));
    if (nLock != 0) DelayCommand(0.5, SetCommandable(FALSE, a));
    DelayCommand(1.0, AssignCommand(a, ClearAllActions(k == "clr3")));
    DelayCommand(5.0, PLogI(k + ".done", GetLocalInt(a, "done")));
    DelayCommand(5.0, PLogI(k + ".cmd", GetCommandable(a)));
    DelayCommand(5.0, PLogI(k + ".act", GetCurrentAction(a)));
}

void main()
{
    DelayCommand(1.0, Row("cmd1", 0, 0, -10.0));
    DelayCommand(1.0, Row("off1", 1, 0, -5.0));
    DelayCommand(1.0, Row("cmd2", 0, 1, 0.0));
    DelayCommand(1.0, Row("off2", 1, 1, 5.0));
    DelayCommand(1.0, ClearRow("clr1", 0, 10.0));
    DelayCommand(1.0, ClearRow("clr2", 1, 15.0));
    DelayCommand(1.0, ClearRow("clr3", 1, 20.0));
    DelayCommand(12.0, PDone());
}
