#include "visual_inc"
// A player uses a useable placeable (ActionInteractObject → OnUsed) whose OnUsed script calls
// ActionStartConversation(OBJECT_SELF), the stock sign script shape (2q4_gen_sign / 2Q6G_Sign_Used).
// Case B: a creature asks itself (ActionStartConversation(OBJECT_SELF)), the stock cutscene shape.
// Case C: the same creature shape with a dialog whose last answer leads nowhere (like the cutscene's last line).
// Polls every 0.25 s read how far each dialog has got (ln = nodes run so far on that object: entries and replies
// share the counter), so how long each line, answer and the ending take can be read off the note sequence.
void Note(string s) { WriteTimestampedLogEntry("VISUAL|note|convosign|" + s); }

void Setup()
{
    object pc = GetFirstPC();
    object p = CreateObject(OBJECT_TYPE_PLACEABLE, "spk_sign", Location(GetArea(pc), Vector(23.0, 15.0, 0.0), 180.0), FALSE, "SPK_SIGN");
    Note("sign|valid=" + IntToString(GetIsObjectValid(p)) + "|useable=" + IntToString(GetUseableFlag(p)));
    object n = CreateObject(OBJECT_TYPE_CREATURE, "cs_self", Location(GetArea(pc), Vector(24.0, 17.0, 0.0), 180.0), FALSE, "SPK_NPC");
    Note("npc|valid=" + IntToString(GetIsObjectValid(n)));
    object e = CreateObject(OBJECT_TYPE_CREATURE, "cs_end", Location(GetArea(pc), Vector(24.0, 19.0, 0.0), 180.0), FALSE, "SPK_END");
    Note("end|valid=" + IntToString(GetIsObjectValid(e)));
}
void UseIt()
{
    Note("use|queued");
    AssignCommand(GetFirstPC(), ActionInteractObject(GetObjectByTag("SPK_SIGN")));
}
void NpcTalk()
{
    object n = GetObjectByTag("SPK_NPC");
    Note("npctalk|queued");
    AssignCommand(n, ActionStartConversation(n, "", FALSE, FALSE));
}
void EndTalk()
{
    object n = GetObjectByTag("SPK_END");
    Note("endtalk|queued");
    AssignCommand(n, ActionStartConversation(n, "", FALSE, FALSE));
}
void Poll(string c)
{
    object p = GetObjectByTag("SPK_SIGN"); object n = GetObjectByTag("SPK_NPC"); object e = GetObjectByTag("SPK_END");
    Note("poll|" + c + "|sign=" + IntToString(GetLocalInt(p, "ln")) + "|signConv=" + IntToString(IsInConversation(p))
        + "|npc=" + IntToString(GetLocalInt(n, "ln")) + "|npcConv=" + IntToString(IsInConversation(n))
        + "|end=" + IntToString(GetLocalInt(e, "ln")) + "|endConv=" + IntToString(IsInConversation(e))
        + "|pcConv=" + IntToString(IsInConversation(GetFirstPC())));
}

void main()
{
    object pc = GetEnteringObject(); if (!GetIsPC(pc)) return;
    SetPlotFlag(pc, TRUE);
    SetCameraMode(pc, CAMERA_MODE_TOP_DOWN);
    DelayCommand(1.0, VCamera(pc, 90.0, 12.0, 55.0));
    DelayCommand(2.0, Setup());
    DelayCommand(4.0, UseIt());
    int i;
    for (i = 0; i < 28; i++) DelayCommand(4.25 + i * 0.25, Poll("A"));
    DelayCommand(12.0, NpcTalk());
    for (i = 0; i < 36; i++) DelayCommand(12.25 + i * 0.25, Poll("B"));
    DelayCommand(22.0, EndTalk());
    for (i = 0; i < 28; i++) DelayCommand(22.25 + i * 0.25, Poll("C"));
    DelayCommand(30.5, VShot("a_end"));
    DelayCommand(31.0, VDone());
}
