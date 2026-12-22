#include "visual_inc"
// Dialog entry probe: which line is playing and who does the dialog see as the PC speaker / last speaker?
void main()
{
    int n = GetLocalInt(OBJECT_SELF, "ln");
    SetLocalInt(OBJECT_SELF, "ln", n + 1);
    WriteTimestampedLogEntry("VISUAL|note|convoself|dlg=" + IntToString(n) + "|self=" + GetTag(OBJECT_SELF)
        + "|psvalid=" + IntToString(GetIsObjectValid(GetPCSpeaker()))
        + "|ps=" + GetName(GetPCSpeaker())
        + "|last=" + GetTag(GetLastSpeaker())
        + "|inconv_pc=" + IntToString(IsInConversation(GetFirstPC()))
        + "|inconv_self=" + IntToString(IsInConversation(OBJECT_SELF)));
}
