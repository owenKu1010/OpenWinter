#include "visual_inc"
// Where does a dialog entry's Speaker tag resolve when a waypoint and a creature share the tag?
// map_m2qk02 has the waypoint 2Q6K_MORAG (exported with the copied area); the probe creature's blueprint also
// has the tag 2Q6K_MORAG, and it starts its own conversation with an entry whose Speaker is that tag.
// Which name does the player's chat line show?
void Note(string s) { WriteTimestampedLogEntry("VISUAL|note|convospeaker|" + s); }

object Npc()
{
    int n = 0;
    while (n < 10)
    {
        object o = GetObjectByTag("2Q6K_MORAG", n);
        if (GetIsObjectValid(o) && GetObjectType(o) == OBJECT_TYPE_CREATURE) return o;
        n++;
    }
    return OBJECT_INVALID;
}

void Setup()
{
    object pc = GetFirstPC();
    int n = 0;
    while (n < 10)
    {
        object o = GetObjectByTag("2Q6K_MORAG", n);
        if (GetIsObjectValid(o)) Note("obj" + IntToString(n) + "|tag=" + GetTag(o) + "|name=" + GetName(o) + "|type=" + IntToString(GetObjectType(o)));
        n++;
    }
    object c = CreateObject(OBJECT_TYPE_CREATURE, "cs_spk", Location(GetArea(pc), Vector(40.0, 22.0, 0.0), 180.0));
    Note("created=" + IntToString(GetIsObjectValid(c)) + "|name=" + GetName(c) + "|tag=" + GetTag(c));
    n = 0;
    while (n < 10)
    {
        object o = GetObjectByTag("2Q6K_MORAG", n);
        if (GetIsObjectValid(o)) Note("after" + IntToString(n) + "|name=" + GetName(o) + "|type=" + IntToString(GetObjectType(o)));
        n++;
    }
}
void SelfTalk()
{
    object c = Npc();
    Note("ask|valid=" + IntToString(GetIsObjectValid(c)) + "|name=" + GetName(c) + "|type=" + IntToString(GetObjectType(c)));
    AssignCommand(c, ActionStartConversation(c, "", FALSE, FALSE));
}

void main()
{
    object pc = GetEnteringObject(); if (!GetIsPC(pc)) return;
    SetPlotFlag(pc, TRUE);
    SetCameraMode(pc, CAMERA_MODE_TOP_DOWN);
    DelayCommand(1.0, VCamera(pc, 90.0, 12.0, 55.0));
    DelayCommand(2.0, Setup());
    DelayCommand(4.0, SelfTalk());
    DelayCommand(6.0, VShot("speaker"));
    DelayCommand(12.0, VDone());
}
