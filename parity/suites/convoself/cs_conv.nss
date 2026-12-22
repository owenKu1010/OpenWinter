#include "parity_inc"
// OnConversation probe: what context does ActionStartConversation leave for the script?
void main()
{
    object sh = GetLastSpeaker();
    object ps = GetPCSpeaker();
    string k = "conv." + GetTag(OBJECT_SELF);
    PLog(k + ".fire", "1");
    PLog(k + ".listen", IntToString(GetListenPatternNumber()));
    PLog(k + ".spk_self", IntToString(sh == OBJECT_SELF));
    PLog(k + ".spk_pc", IntToString(GetIsPC(sh)));
    PLog(k + ".spk_valid", IntToString(GetIsObjectValid(sh)));
    PLog(k + ".spk_tag", GetTag(sh));
    PLog(k + ".ps_valid", IntToString(GetIsObjectValid(ps)));
    PLog(k + ".ps_tag", GetTag(ps));
    int b = BeginConversation("cs_talk");
    PLog(k + ".begin", IntToString(b));
    PLog(k + ".inconv", IntToString(IsInConversation(OBJECT_SELF)));
}
