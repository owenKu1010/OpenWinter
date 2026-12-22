// How long does ActionUseSkill(SKILL_OPEN_LOCK) take, and when does the lock change?
// Four masters beside their own locked chest:
//   s  Open Lock 10, DC 2   (succeeds)
//   f  Open Lock 10, DC 50  (fails)
//   h  Open Lock 10, DC 100 (way out of reach)
//   u  Open Lock 0,  DC 5   (untrained)
// The action is issued at t = 2 s; every 0.2 s a "<locked>/<action>" sample is appended to the row's sequence
// (28 samples), and the seconds from issue to "action no longer 13" / "unlocked" are logged with PSince.
#include "parity_inc"
#include "parity_time"

void Act();
void Sample(int i);
void Report();

location L(float x, float y) { return Location(GetObjectByTag("PARITY_AREA"), Vector(x, y, 0.0), 0.0); }

object M(string k) { return GetLocalObject(GetModule(), "M_" + k); }
object T(string k) { return GetLocalObject(GetModule(), "T_" + k); }

void Note(string k, object m, object t)
{
    object mo = GetModule();
    string state = IntToString(GetLocked(t)) + "/" + IntToString(GetCurrentAction(m));
    SetLocalString(mo, "SEQ_" + k, GetLocalString(mo, "SEQ_" + k) + (GetLocalString(mo, "SEQ_" + k) == "" ? "" : " ") + state);
    if (GetLocalInt(mo, "END_" + k) == 0 && GetCurrentAction(m) != 13)
    {
        SetLocalInt(mo, "END_" + k, 1);
        SetLocalFloat(mo, "ENDT_" + k, PSince() - GetLocalFloat(mo, "T0"));
    }
    if (GetLocalInt(mo, "OPEN_" + k) == 0 && GetLocked(t) == 0)
    {
        SetLocalInt(mo, "OPEN_" + k, 1);
        SetLocalFloat(mo, "OPENT_" + k, PSince() - GetLocalFloat(mo, "T0"));
    }
}

void Act()
{
    string k;
    int j;
    string keys = "sfhu";
    for (j = 0; j < 4; j++)
    {
        k = GetSubString(keys, j, 1);
        AssignCommand(M(k), ActionUseSkill(SKILL_OPEN_LOCK, T(k)));
    }
    SetLocalFloat(GetModule(), "T0", PNow());
}

void Sample(int i)
{
    string keys = "sfhu";
    int j;
    for (j = 0; j < 4; j++) Note(GetSubString(keys, j, 1), M(GetSubString(keys, j, 1)), T(GetSubString(keys, j, 1)));
}

void Report()
{
    object mo = GetModule();
    string keys = "sfhu";
    int j;
    for (j = 0; j < 4; j++)
    {
        string k = GetSubString(keys, j, 1);
        PLog(k + ".seq", GetLocalString(mo, "SEQ_" + k));
        if (GetLocalInt(mo, "END_" + k) == 1) PLogF(k + ".action_end", GetLocalFloat(mo, "ENDT_" + k), 0.25);
        else PLog(k + ".action_end", "never");
        if (GetLocalInt(mo, "OPEN_" + k) == 1) PLogF(k + ".unlocked", GetLocalFloat(mo, "OPENT_" + k), 0.25);
        else PLog(k + ".unlocked", "no");
    }
    PDone();
}

void main()
{
    object s = CreateObject(OBJECT_TYPE_CREATURE, "pl_master", L(10.0, 10.0), FALSE, "MS");
    object f = CreateObject(OBJECT_TYPE_CREATURE, "pl_master", L(10.0, 14.0), FALSE, "MF");
    object h = CreateObject(OBJECT_TYPE_CREATURE, "pl_master", L(10.0, 18.0), FALSE, "MH");
    object u = CreateObject(OBJECT_TYPE_CREATURE, "pl_zero", L(10.0, 22.0), FALSE, "MU");
    SetAILevel(s, AI_LEVEL_NORMAL);
    SetAILevel(f, AI_LEVEL_NORMAL);
    SetAILevel(h, AI_LEVEL_NORMAL);
    SetAILevel(u, AI_LEVEL_NORMAL);
    object mo = GetModule();
    SetLocalObject(mo, "M_s", s); SetLocalObject(mo, "M_f", f); SetLocalObject(mo, "M_h", h); SetLocalObject(mo, "M_u", u);
    SetLocalObject(mo, "T_s", GetObjectByTag("T_S")); SetLocalObject(mo, "T_f", GetObjectByTag("T_F"));
    SetLocalObject(mo, "T_h", GetObjectByTag("T_H")); SetLocalObject(mo, "T_u", GetObjectByTag("T_U"));
    PLogI("rank.have", GetSkillRank(SKILL_OPEN_LOCK, s));
    PLogI("rank.zero", GetSkillRank(SKILL_OPEN_LOCK, u));
    int i;
    for (i = 0; i < 28; i++) DelayCommand(2.05 + 0.2 * i, Sample(i));
    DelayCommand(2.0, Act());
    DelayCommand(9.0, Report());
}
