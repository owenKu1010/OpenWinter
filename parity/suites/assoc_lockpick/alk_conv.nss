// Logs every OnConversation (associate shout) the creature gets: the listen pattern number and the speaker.
#include "parity_inc"

void main()
{
    object m = GetModule();
    int n = GetLocalInt(m, "ALK_N_" + GetTag(OBJECT_SELF)) + 1;
    SetLocalInt(m, "ALK_N_" + GetTag(OBJECT_SELF), n);
    PLog("conv." + GetTag(OBJECT_SELF) + "." + IntToString(n), IntToString(GetListenPatternNumber()) + "/" + GetTag(GetLastSpeaker()));
}
