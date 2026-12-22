#include "parity_inc"
void main()
{
    PLog("sign.dlg.fire", "1");
    PLog("sign.dlg.speaker", GetTag(GetLastSpeaker()));
    PLog("sign.dlg.begin", IntToString(BeginConversation("cs_talk")));
}
