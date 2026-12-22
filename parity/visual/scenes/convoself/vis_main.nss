#include "visual_inc"
// Original semantics of ActionStartConversation(OBJECT_SELF) from a creature, with a real PC present.
// Case A: action queued via AssignCommand. Case B: ExecuteScript on the creature that calls
// ActionStartConversation(OBJECT_SELF) directly (Morag 2q6k_morag_d's shape). Case C: control, the
// creature asks the PC directly.
void Note(string s) { WriteTimestampedLogEntry("VISUAL|note|convoself|" + s); }
object Npc() { return GetObjectByTag("probe_npc"); }

object Spawn(string sTag, float fX)
{
    object pc = GetFirstPC();
    object n = CreateObject(OBJECT_TYPE_CREATURE, "cs_self", Location(GetArea(pc), Vector(fX, 8.0, 0.0), 180.0), FALSE, sTag);
    ChangeToStandardFaction(n, STANDARD_FACTION_MERCHANT);
    SetPlotFlag(n, TRUE);
    return n;
}
void SelfTalk(object n) { AssignCommand(n, ActionStartConversation(n, "", FALSE, FALSE)); Note("self.queued"); }
void Poll(string sAt, object n)
{
    object pc = GetFirstPC();
    Note(sAt + "|inconv_pc=" + IntToString(IsInConversation(pc)) + "|inconv_npc=" + IntToString(IsInConversation(n))
        + "|pcAction=" + IntToString(GetCurrentAction(pc)) + "|npcAction=" + IntToString(GetCurrentAction(n)));
}
void ControlAsk(object n) { AssignCommand(n, ActionStartConversation(GetFirstPC(), "cs_talk", FALSE, FALSE)); Note("control.queued"); }
void Kill(object n) { SetPlotFlag(n, FALSE); DestroyObject(n); }


void SetupA() { Spawn("probe_a", 10.0); Note("setupA"); }
void SetupB() { Spawn("probe_b", 12.0); Note("setupB"); }
void SetupC() { Spawn("probe_c", 14.0); Note("setupC"); }
void GoB() { Note("B.exec"); ExecuteScript("cs_goself", GetObjectByTag("probe_b")); }
void GoA() { SelfTalk(GetObjectByTag("probe_a")); }
void GoC() { ControlAsk(GetObjectByTag("probe_c")); }
void PollA(string sAt) { Poll(sAt, GetObjectByTag("probe_a")); }
void PollB(string sAt) { Poll(sAt, GetObjectByTag("probe_b")); }
void PollC(string sAt) { Poll(sAt, GetObjectByTag("probe_c")); }
void KillA() { Kill(GetObjectByTag("probe_a")); }
void KillB() { Kill(GetObjectByTag("probe_b")); }

void main()
{
    object pc = GetEnteringObject(); if (!GetIsPC(pc)) return;
    SetPlotFlag(pc, TRUE);
    SetCameraMode(pc, CAMERA_MODE_TOP_DOWN);
    DelayCommand(1.0, VCamera(pc, 90.0, 12.0, 55.0));
    // Case A: AssignCommand(n, ActionStartConversation(n, ...))
    DelayCommand(2.0, SetupA());
    DelayCommand(3.0, GoA());
    DelayCommand(3.2, PollA("A1"));
    DelayCommand(4.5, PollA("A2"));
    DelayCommand(5.5, VShot("A_assign"));

    DelayCommand(8.0, KillA());
    // Case B: ExecuteScript on the creature, ActionStartConversation(OBJECT_SELF)
    DelayCommand(9.0, SetupB());
    DelayCommand(10.0, GoB());
    DelayCommand(10.2, PollB("B1"));
    DelayCommand(11.5, PollB("B2"));
    DelayCommand(12.5, VShot("B_exec"));

    DelayCommand(15.0, KillB());
    // Case C: control, creature asks the PC directly
    DelayCommand(16.0, SetupC());
    DelayCommand(17.0, GoC());
    DelayCommand(17.2, PollC("C1"));
    DelayCommand(18.5, PollC("C2"));
    DelayCommand(19.5, VShot("C_control"));
    DelayCommand(21.0, VDone());
}
