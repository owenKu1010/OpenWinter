#include "visual_inc"
// Entry / reply scripts share one probe: which object does the dialog run on, is the player part of it, and
// which node is running (entry = "e", reply = "r")?
void main()
{
    int n = GetLocalInt(OBJECT_SELF, "ln");
    SetLocalInt(OBJECT_SELF, "ln", n + 1);
    WriteTimestampedLogEntry("VISUAL|note|convosign|node" + IntToString(n)
        + "|self=" + GetTag(OBJECT_SELF)
        + "|psvalid=" + IntToString(GetIsObjectValid(GetPCSpeaker()))
        + "|ps=" + GetName(GetPCSpeaker())
        + "|last=" + GetTag(GetLastSpeaker())
        + "|inconv_pc=" + IntToString(IsInConversation(GetFirstPC()))
        + "|inconv_self=" + IntToString(IsInConversation(OBJECT_SELF)));
}
