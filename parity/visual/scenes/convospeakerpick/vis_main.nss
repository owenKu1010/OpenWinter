#include "visual_inc"
// convospeakerpick: which entry does the engine pick when a reply offers two entries that
// differ only by their Speaker tag ("sp_t" line vs the owner's own line), and the tagged
// creature stands at some distance from the player? Measured on nwmain, 25 Dec 2026:
//   the speaker's line is shown while the tagged creature is within 12.2 m of the PLAYER
//   (12.15 m speaks, 12.2 m does not); farther than that, dead, in another area or absent,
//   the line is skipped and the next entry (the owner's) is shown.
// The dialog logs which entry was shown (picked_speaker / picked_owner).
object Npc() { return GetObjectByTag("probe_npc"); }
void Key(int k) { WriteTimestampedLogEntry("VISUAL|key|" + IntToString(k) + "|tap"); }
void Spawn(string name, float px)
{
    WriteTimestampedLogEntry("VISUAL|note|convospeakerpick|case|" + name);
    object a = GetArea(GetFirstPC());
    object s = CreateObject(OBJECT_TYPE_CREATURE, "nw_bandit002", Location(a, Vector(px, 8.0, 0.0), 180.0), FALSE, "sp_t");
    ChangeToStandardFaction(s, STANDARD_FACTION_MERCHANT);
    SetPlotFlag(s, TRUE);
    vector q = GetPosition(s);
    WriteTimestampedLogEntry("VISUAL|note|convospeakerpick|placed|" + name
        + "|sx=" + FloatToString(q.x, 0, 2) + "|sy=" + FloatToString(q.y, 0, 2));
}
void Talk(string name)
{
    object s = GetObjectByTag("sp_t");
    object n = Npc();
    object pc = GetFirstPC();
    WriteTimestampedLogEntry("VISUAL|note|convospeakerpick|pos|" + name
        + "|dPcSpk=" + FloatToString(GetDistanceBetween(s, pc), 0, 2)
        + "|dOwnerSpk=" + FloatToString(GetDistanceBetween(s, n), 0, 2)
        + "|dPcOwner=" + FloatToString(GetDistanceBetween(pc, n), 0, 2));
    AssignCommand(n, ActionStartConversation(pc, "sp_dlg", FALSE, FALSE));
}
void Kill()
{
    int n = 0;
    while (n < 20)
    {
        object o = GetObjectByTag("sp_t", n);
        if (GetIsObjectValid(o)) { SetPlotFlag(o, FALSE); DestroyObject(o, 0.0); }
        n++;
    }
}
void Run(string name, float px, float t0)
{
    DelayCommand(t0, Kill());
    DelayCommand(t0 + 0.6, Spawn(name, px));
    DelayCommand(t0 + 1.6, Talk(name));
    DelayCommand(t0 + 3.6, Key(49));
    DelayCommand(t0 + 5.6, Key(49));
    DelayCommand(t0 + 7.4, Kill());
}
void main()
{
    object pc = GetEnteringObject(); if (!GetIsPC(pc)) return;
    SetPlotFlag(pc, TRUE);
    SetCameraMode(pc, CAMERA_MODE_TOP_DOWN);
    DelayCommand(1.0, VCamera(pc, 90.0, 12.0, 55.0));
    object a = GetArea(pc);
    object n = CreateObject(OBJECT_TYPE_CREATURE, "nw_bandit001", Location(a, Vector(13.0, 8.0, 0.0), 180.0), FALSE, "probe_npc");
    ChangeToStandardFaction(n, STANDARD_FACTION_MERCHANT);
    SetPlotFlag(n, TRUE);
    SetEventScript(n, EVENT_SCRIPT_CREATURE_ON_DIALOGUE, "sp_conv");
    // PC at (8,8); speaker east of the PC at PC distance d (owner at 13,8).
    Run("pc11.6", 19.6, 4.0);
    Run("pc12.0", 20.0, 14.0);
    Run("pc12.15", 20.15, 24.0);
    Run("pc12.2", 20.2, 34.0);
    Run("pc12.5", 20.5, 44.0);
    Run("pc15", 23.0, 54.0);
    DelayCommand(66.0, WriteTimestampedLogEntry("VISUAL|note|convospeakerpick|done"));
    DelayCommand(67.0, VDone());
}
