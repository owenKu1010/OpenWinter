// Conversations: a line whose script pauses the conversation, queues an action and resumes —
// ActionPauseConversation(); ActionDoCommand(...); ActionResumeConversation(); — the shape of the stock
// Chapter 2 ring hand-overs (m2q1a03alhlr_p22/p23/p24) and of many base scripts (nw_d1_templeheal,
// x0_d1_makeamulet). The readings say whether the engine carries on (evaluates the line's answers, reaches
// the next line) only after the queued actions and the resume ran.
// A: the pause is in an entry script; the paused line's first answer is gated by cp_cond_a, which logs the
//    local the queued action sets. B: the pause is in a reply script; the next line's script logs the local.
#include "visual_inc"

object Npc() { return GetObjectByTag("probe_npc"); }
void Log(string s) { WriteTimestampedLogEntry("VISUAL|" + s); }
void Key(int vk) { Log("key|" + IntToString(vk) + "|tap"); }

void Reset()
{
    object pc = GetFirstPC();
    SetLocalInt(GetModule(), "cp_done_a", 0);
    SetLocalInt(GetModule(), "cp_done_b", 0);
    AssignCommand(pc, ClearAllActions(TRUE));
    AssignCommand(pc, JumpToLocation(Location(GetArea(pc), Vector(8.0, 8.0, 0.0), 0.0)));
    object n = Npc();
    if (!GetIsObjectValid(n))
        n = CreateObject(OBJECT_TYPE_CREATURE, "nw_bandit001", Location(GetArea(pc), Vector(11.0, 8.0, 0.0), 180.0), FALSE, "probe_npc");
    ChangeToStandardFaction(n, STANDARD_FACTION_MERCHANT);
    SetPlotFlag(n, TRUE);
    AssignCommand(n, ClearAllActions(TRUE));
    AssignCommand(n, JumpToLocation(Location(GetArea(n), Vector(11.0, 8.0, 0.0), 180.0)));
}

void Start(string dlg) { AssignCommand(Npc(), ActionStartConversation(GetFirstPC(), dlg, FALSE, FALSE)); }

void main()
{
    object pc = GetEnteringObject();
    if (!GetIsPC(pc)) return;
    SetCameraMode(pc, CAMERA_MODE_TOP_DOWN);
    DelayCommand(1.0, VCamera(pc, 90.0, 12.0, 55.0));
    float t = 3.0;
    // A: "go" reaches the paused line; its answers are worked out while paused. "gated" is the first answer
    // when the condition sees the local at 1; otherwise "fallback" is the only one.
    DelayCommand(t, Reset());
    DelayCommand(t + 0.5, Start("cp_a"));
    DelayCommand(t + 2.5, Key(49));
    DelayCommand(t + 5.0, Key(49));
    DelayCommand(t + 7.0, Key(49));
    t += 10.0;
    // B: the reply's script pauses; the next line's script reads the local.
    DelayCommand(t, Reset());
    DelayCommand(t + 0.5, Start("cp_b"));
    DelayCommand(t + 2.5, Key(49));
    DelayCommand(t + 4.5, Key(49));
    DelayCommand(t + 6.0, VDone());
}
