#include "visual_inc"
// What the original does with a script-held looping pose when the player leaves the area and comes back:
// a neutral creature (probe_holder, all event scripts stripped, uncommandable like the prologue's Drogan) is laid
// down with PlayAnimation(ANIMATION_LOOPING_DEAD_BACK, 1.0, 9999.0) on an open floor (generated tde01 area, no walls
// in the camera's view), then the player jumps to a second generated area and back, twice. A waypoint tagged
// HPR_HOME marks the spot to return to. Shots: lying_a before any travel, back1 and back2 after each return.
// Notes carry the player's area, the holder's area, position and action at each step.
object Holder() { return GetObjectByTag("probe_holder"); }
void Note(string s) { WriteTimestampedLogEntry("VISUAL|note|heldpose_reload|" + s); }
void Strip(object o) { object r = GetItemInSlot(INVENTORY_SLOT_RIGHTHAND, o); if (GetIsObjectValid(r)) DestroyObject(r); }
void Quiet(object o) { int i; for (i = 5000; i <= 5012; i++) SetEventScript(o, i, ""); SetCommandable(FALSE, o); }

void State(string phase) {
    object pc = GetFirstPC(); object h = Holder();
    int valid = GetIsObjectValid(h);
    Note("state|" + phase + "|pcArea=" + GetTag(GetArea(pc))
        + (valid ? "|found=1|hArea=" + GetTag(GetArea(h)) + "|hp=" + IntToString(GetCurrentHitPoints(h))
                     + "|action=" + IntToString(GetCurrentAction(h))
                     + "|pos=" + FloatToString(GetPosition(h).x, 0, 1) + "," + FloatToString(GetPosition(h).y, 0, 1)
                     + "|cmd=" + IntToString(GetCommandable(h))
                 : "|found=0"));
}

void Spawn() {
    object pc = GetFirstPC();
    vector p = GetPosition(pc);
    CreateObject(OBJECT_TYPE_WAYPOINT, "nw_waypoint001", Location(GetArea(pc), p, 180.0), FALSE, "HPR_HOME");
    object h = CreateObject(OBJECT_TYPE_CREATURE, "nw_bandit001", Location(GetArea(pc), p + Vector(2.2, 0.0, 0.0), 270.0), FALSE, "probe_holder");
    ChangeToStandardFaction(h, STANDARD_FACTION_COMMONER);
    SetImmortal(h, TRUE); SetPlotFlag(h, FALSE); Strip(h);
    Note("spawn|hp=" + IntToString(GetCurrentHitPoints(h)));
    // Drogan's state: a long looping pose, then uncommandable with its event scripts cleared.
    DelayCommand(0.05, AssignCommand(h, PlayAnimation(ANIMATION_LOOPING_DEAD_BACK, 1.0, 9999.0)));
    DelayCommand(0.5, Quiet(h));
    DelayCommand(1.0, State("posed"));
}

void Travel() {
    object p = GetFirstPC();
    object a = GetObjectByTag("HPR_HALLS");
    Note("travel|away|areaValid=" + IntToString(GetIsObjectValid(a)));
    if (GetIsObjectValid(a)) {
        object w = GetObjectByTag("HPR_AWAY");
        if (!GetIsObjectValid(w))
            w = CreateObject(OBJECT_TYPE_WAYPOINT, "nw_waypoint001", Location(a, Vector(10.0, 10.0, 0.0), 180.0), FALSE, "HPR_AWAY");
        AssignCommand(p, ClearAllActions(TRUE));
        AssignCommand(p, JumpToObject(w));
    }
}

void Home() {
    object p = GetFirstPC();
    Note("travel|home");
    AssignCommand(p, ClearAllActions(TRUE));
    AssignCommand(p, JumpToObject(GetObjectByTag("HPR_HOME")));
}

void main() {
    object pc = GetEnteringObject();
    if (!GetIsPC(pc) || GetLocalInt(GetModule(), "HPR_STARTED")) return;
    SetLocalInt(GetModule(), "HPR_STARTED", 1);
    VBegin(pc); VHidePC(pc);
    SetImmortal(pc, TRUE);
    DelayCommand(1.0, VCamera(pc, 90.0, 8.0, 62.0));
    DelayCommand(2.0, Spawn());
    DelayCommand(3.0, VShot("lying_a"));
    DelayCommand(3.5, State("before_travel"));
    // Trip 1: away to the other area, back.
    DelayCommand(4.0, Travel());
    DelayCommand(6.0, State("away1"));
    DelayCommand(8.0, Home());
    DelayCommand(14.0, State("back1_a"));
    DelayCommand(15.0, VShot("back1"));
    // Trip 2: away again, back.
    DelayCommand(17.0, Travel());
    DelayCommand(19.0, State("away2"));
    DelayCommand(21.0, Home());
    DelayCommand(27.0, State("back2_a"));
    DelayCommand(28.0, VShot("back2"));
    DelayCommand(30.0, VDone());
}
