// Attacks against a target behind a closed door.
// A: door shut; attacker ordered ActionAttack from 1.6 m away (never saw the target); the door opens at 14 s.
// B: door open; the pair fights; the door is shut at 12 s and opened again at 18 s.
// C: no door control.
// D: an archer ordered ActionAttack on a target behind a shut door.
// E: no door, target invisible (the original still swings).
// Logs line of sight, every swing and hit with its geometry, and the state at the end.
#include "parity_inc"
#include "parity_time"

object Area() { return GetObjectByTag("PARITY_AREA"); }
location L(float x, float y, float f = 0.0) { return Location(Area(), Vector(x, y, 0.0), f); }

void Pair(string k, string res, float x, float y0, float y1)
{
    object a = CreateObject(OBJECT_TYPE_CREATURE, res, L(x, y0, 90.0), FALSE, k + "_A");
    object t = CreateObject(OBJECT_TYPE_CREATURE, "dm_fighter", L(x, y1, 270.0), FALSE, k + "_T");
    SetLocalString(a, "K", k + ".A");
    SetLocalString(t, "K", k + ".T");
    SetEventScript(a, EVENT_SCRIPT_CREATURE_ON_MELEE_ATTACKED, "dm_swing");
    SetEventScript(t, EVENT_SCRIPT_CREATURE_ON_MELEE_ATTACKED, "dm_swing");
    SetEventScript(a, EVENT_SCRIPT_CREATURE_ON_DAMAGED, "dm_hit");
    SetEventScript(t, EVENT_SCRIPT_CREATURE_ON_DAMAGED, "dm_hit");
    ChangeToStandardFaction(a, STANDARD_FACTION_HOSTILE);
    ChangeToStandardFaction(t, STANDARD_FACTION_COMMONER);
    SetIsTemporaryEnemy(t, a);
    SetIsTemporaryEnemy(a, t);
    SetImmortal(a, TRUE);
    SetImmortal(t, TRUE);
}

void State(string k)
{
    object a = GetObjectByTag(k + "_A"), t = GetObjectByTag(k + "_T");
    if (!GetIsObjectValid(a) || !GetIsObjectValid(t)) { PLogI(k + ".valid", 0); return; }
    PLogF(k + ".ay", GetPosition(a).y, 0.15);
    PLogF(k + ".dist", GetDistanceBetween(a, t), 0.15);
    PLogI(k + ".action", GetCurrentAction(a));
    PLogI(k + ".combat", GetIsInCombat(a));
    PLogI(k + ".target", GetIsObjectValid(GetAttackTarget(a)) ? 1 : 0);
    PLogI(k + ".los", LineOfSightObject(a, t));
    PLogI(k + ".seen", GetObjectSeen(t, a));
}

void Sample(string k) { State(k); }

void Report()
{
    State("A"); State("B"); State("C"); State("D"); State("E");
    string ks = "A B C D E ";
    while (ks != "")
    {
        int p = FindSubString(ks, " ");
        string k = GetStringLeft(ks, p);
        ks = GetSubString(ks, p + 1, 100);
        PLogI(k + ".swings", GetLocalInt(GetModule(), "SW_" + k));
        PLogI(k + ".hits", GetLocalInt(GetModule(), "HIT_" + k));
    }
    PLogI("A.door.open", GetIsOpen(GetObjectByTag("D_CLOSED")));
    PLogI("B.door.open", GetIsOpen(GetObjectByTag("D_LATE")));
    PLogI("D.door.open", GetIsOpen(GetObjectByTag("D_ARCH")));
}

void Start(string k) { AssignCommand(GetObjectByTag(k + "_A"), ActionAttack(GetObjectByTag(k + "_T"))); }

void Toggle(string tag)
{
    object d = GetObjectByTag(tag);
    if (GetIsOpen(d)) AssignCommand(d, ActionCloseDoor(d));
    else AssignCommand(d, ActionOpenDoor(d));
}

void Setup()
{
    Pair("A", "dm_fighter", 10.0, 9.2, 10.8);   // shut door at (10,10) between them all along
    Pair("B", "dm_fighter", 30.0, 9.2, 10.8);   // door row at (30,10): open now, shut at 12 s, open at 18 s
    Pair("C", "dm_fighter", 20.0, 9.2, 10.8);   // control: no door
    Pair("D", "dm_archer", 34.0, 9.2, 10.8);    // archer behind a shut door
    Pair("E", "dm_fighter", 24.0, 4.0, 5.6);    // no door, invisible target
    ApplyEffectToObject(DURATION_TYPE_PERMANENT, EffectInvisibility(0), GetObjectByTag("E_T"));
}

void SampleLate()
{
    State("A");
    State("B");
}

void main()
{
    PStart();
    DelayCommand(0.5, Setup());
    DelayCommand(1.0, Start("A"));
    DelayCommand(1.0, Start("B"));
    DelayCommand(1.0, Start("C"));
    DelayCommand(1.0, Start("D"));
    DelayCommand(1.0, Start("E"));
    // B's door opens then closes again while the fight is on.
    DelayCommand(2.0, Toggle("D_LATE"));
    DelayCommand(2.5, Sample("B"));
    DelayCommand(6.0, Sample("B"));
    int i;
    for (i = 0; i < 12; i++) DelayCommand(6.0 + 0.5 * i, SampleLate());
    DelayCommand(12.0, Toggle("D_LATE"));    // B: shut
    DelayCommand(12.5, SampleLate());
    DelayCommand(14.0, Toggle("D_CLOSED"));  // A: open
    DelayCommand(14.5, SampleLate());
    DelayCommand(18.0, Toggle("D_LATE"));    // B: open again
    DelayCommand(18.5, SampleLate());
    for (i = 0; i < 14; i++) DelayCommand(19.0 + 0.5 * i, SampleLate());
    DelayCommand(28.0, Report());
    DelayCommand(32.0, PDone());
}
