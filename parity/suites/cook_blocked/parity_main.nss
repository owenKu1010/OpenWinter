// Follow the cook scene's shape on the original: a walker ordered to a far point runs into a BUSY creature standing
// on its straight line. Question: does the original's walker walk round the busy creature (as coll_move's "round"
// lane shows), or stop dead with OnBlocked like OpenWinter did when its path search failed at the start cell?
// Rows:
//   A: walker from (14,4) to (34,4), busy blocker right on the line at (20,4), then SETCOMMANDABLE(FALSE) 1 s after the order
//      (act_q1dkobold_1's shape) - does it still get there?
//   B: the same without the lock - does it walk round and arrive?
//   C: two busy blockers close on the line (footpad on the line + another 0.6 m to the side), with the lock.
//   D: SIX busy creatures in a ring around the walker itself, radius 1.05 m (the cook's real start: the cooks start
//      cell covered by obstacle circles, 17/25 cells around it blocked) - does the walker get out at all?
#include "parity_inc"
#include "parity_time"

object Area() { return GetObjectByTag("PARITY_AREA"); }
location L(float x, float y) { return Location(Area(), Vector(x, y, 0.0), 0.0); }

object Mk(string sRes, string k, float x, float y)
{
    object o = CreateObject(OBJECT_TYPE_CREATURE, sRes, L(x, y), FALSE, k);
    SetAILevel(o, AI_LEVEL_NORMAL);
    return o;
}

void Pos(string k, float fTol)
{
    object o = GetObjectByTag(k);
    vector p = GetPosition(o);
    PLogF(k + ".x", p.x, fTol);
    PLogF(k + ".y", p.y, fTol);
    PLogI(k + ".action", GetCurrentAction(o));
    PLogI(k + ".cmd", GetCommandable(o));
}

void Setup()
{
    Mk("p_gob", "walkA", 14.0, 4.0); Mk("p_gob", "blockerA", 20.0, 4.0);
    CreateObject(OBJECT_TYPE_WAYPOINT, "nw_waypoint001", L(34.0, 4.0), FALSE, "goalA");
    Mk("p_gob", "walkB", 14.0, 10.0); Mk("p_gob", "blockerB", 20.0, 10.0);
    CreateObject(OBJECT_TYPE_WAYPOINT, "nw_waypoint001", L(34.0, 10.0), FALSE, "goalB");
    Mk("p_gob", "walkC", 14.0, 16.0); Mk("p_gob", "blockerC1", 20.0, 16.0); Mk("p_gob", "blockerC2", 20.8, 16.6);
    CreateObject(OBJECT_TYPE_WAYPOINT, "nw_waypoint001", L(34.0, 16.0), FALSE, "goalC");
    Mk("p_gob", "walkF", 14.0, 28.0); Mk("p_gob", "blockerF1", 20.0, 28.0); Mk("p_gob", "blockerF2", 20.8, 28.6);
    Mk("p_gob", "walkG", 14.0, 34.0);
    Mk("p_gob", "blockerG1", 15.05, 34.0); Mk("p_gob", "blockerG2", 14.525, 34.909); Mk("p_gob", "blockerG3", 13.475, 34.909);
    Mk("p_gob", "blockerG4", 12.95, 34.0); Mk("p_gob", "blockerG5", 13.475, 33.091); Mk("p_gob", "blockerG6", 14.525, 33.091);
    Mk("p_gob", "walkD", 14.0, 22.0);
    // six busy creatures in a ring of radius 1.05 m around walkD (hexagon, no trig: fixed offsets)
    Mk("p_gob", "blockerD1", 15.05, 22.00);
    Mk("p_gob", "blockerD2", 14.525, 22.909);
    Mk("p_gob", "blockerD3", 13.475, 22.909);
    Mk("p_gob", "blockerD4", 12.95, 22.00);
    Mk("p_gob", "blockerD5", 13.475, 21.091);
    Mk("p_gob", "blockerD6", 14.525, 21.091);
    CreateObject(OBJECT_TYPE_WAYPOINT, "nw_waypoint001", L(34.0, 22.0), FALSE, "goalD");
}

void Busy(string k) { AssignCommand(GetObjectByTag(k), ActionWait(120.0)); }

// act_q1dkobold_1's shape: AssignCommand(ActionMoveToObject(exit, TRUE)) and 1 s later SetCommandable(FALSE) on the walker.
void OrderA()
{
    object o = GetObjectByTag("walkA");
    AssignCommand(o, ActionMoveToObject(GetObjectByTag("goalA"), TRUE));
    DelayCommand(1.0, SetCommandable(FALSE, o));
}

void OrderB()
{
    AssignCommand(GetObjectByTag("walkB"), ActionMoveToObject(GetObjectByTag("goalB"), TRUE));
}

void OrderC()
{
    object o = GetObjectByTag("walkC");
    AssignCommand(o, ActionMoveToObject(GetObjectByTag("goalC"), TRUE));
    DelayCommand(1.0, SetCommandable(FALSE, o));
}

void OrderD()
{
    object o = GetObjectByTag("walkD");
    AssignCommand(o, ActionMoveToObject(GetObjectByTag("goalD"), TRUE));
    DelayCommand(1.0, SetCommandable(FALSE, o));
}

void PollD(int i)
{
    object o = GetObjectByTag("walkD");
    vector p = GetPosition(o);
    PLogI("pollD." + IntToString(i) + ".action", GetCurrentAction(o));
    PLog("pollD." + IntToString(i) + ".x", FloatToString(p.x, 0, 2));
}

void StartPollD()
{
    int i;
    for (i = 0; i < 28; i++) DelayCommand(IntToFloat(i) * 0.5, PollD(i));
}

void OpenRing()
{
    DestroyObject(GetObjectByTag("blockerD1"));
}

void ReportD(string when)
{
    object o = GetObjectByTag("walkD");
    vector p = GetPosition(o);
    PLog(when + ".walkD.x", FloatToString(p.x, 0, 3));
    PLog(when + ".walkD.y", FloatToString(p.y, 0, 3));
    PLogI(when + ".walkD.action", GetCurrentAction(o));
}

// Lane F: same bump-on-the-line as C, but ordered with ActionMoveToLocation (not ActionMoveToObject),
// to tell whether the difference is the action kind.
void OrderF()
{
    object o = GetObjectByTag("walkF");
    AssignCommand(o, ActionMoveToLocation(GetLocation(GetObjectByTag("goalC")), TRUE));
    DelayCommand(1.0, SetCommandable(FALSE, o));
}

// Lane G: surrounded ring like D, but ordered with ActionMoveToLocation.
void OrderG()
{
    object o = GetObjectByTag("walkG");
    AssignCommand(o, ActionMoveToLocation(GetLocation(GetObjectByTag("goalD")), TRUE));
    DelayCommand(1.0, SetCommandable(FALSE, o));
}

void Report()
{
    Pos("walkA", 0.05); Pos("walkB", 0.05); Pos("walkC", 0.05); Pos("walkD", 0.05);
    Pos("walkF", 0.05); Pos("walkG", 0.05);
    Pos("blockerA", 0.05); Pos("blockerB", 0.05); Pos("blockerC1", 0.05); Pos("blockerC2", 0.05);
    Pos("blockerD1", 0.05); Pos("blockerD2", 0.05); Pos("blockerD3", 0.05); Pos("blockerD4", 0.05);
    Pos("blockerD5", 0.05); Pos("blockerD6", 0.05);
}

void main()
{
    PStart();
    DelayCommand(0.5, Setup());
    DelayCommand(6.0, Busy("blockerA"));
    DelayCommand(6.1, OrderA());
    DelayCommand(6.0, Busy("blockerB"));
    DelayCommand(6.1, OrderB());
    DelayCommand(6.0, Busy("blockerC1"));
    DelayCommand(6.0, Busy("blockerC2"));
    DelayCommand(6.1, OrderC());
    DelayCommand(6.0, Busy("blockerD1")); DelayCommand(6.0, Busy("blockerD2")); DelayCommand(6.0, Busy("blockerD3"));
    DelayCommand(6.0, Busy("blockerD4")); DelayCommand(6.0, Busy("blockerD5")); DelayCommand(6.0, Busy("blockerD6"));
    DelayCommand(6.1, OrderD());
    DelayCommand(6.3, StartPollD());
    DelayCommand(6.0, Busy("blockerF1")); DelayCommand(6.0, Busy("blockerF2"));
    DelayCommand(6.1, OrderF());
    DelayCommand(6.0, Busy("blockerG1")); DelayCommand(6.0, Busy("blockerG2")); DelayCommand(6.0, Busy("blockerG3"));
    DelayCommand(6.0, Busy("blockerG4")); DelayCommand(6.0, Busy("blockerG5")); DelayCommand(6.0, Busy("blockerG6"));
    DelayCommand(6.1, OrderG());
    DelayCommand(12.0, ReportD("m12"));
    DelayCommand(20.0, OpenRing());
    DelayCommand(24.0, Report());
    DelayCommand(24.0, ReportD("m24"));
    DelayCommand(34.0, ReportD("m34"));
    DelayCommand(34.1, PDone());
}
