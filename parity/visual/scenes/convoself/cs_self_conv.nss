#include "visual_inc"
// Probe OnConversation: Morag's 2q6_morag_4 shape (if the last speaker is not a PC and no listen
// pattern matched, clear actions and BeginConversation() with no target).
void Note(string s) { WriteTimestampedLogEntry("VISUAL|note|convoself|" + s); }
void main()
{
    object oShouter = GetLastSpeaker();
    int nMatch = GetListenPatternNumber();
    Note("conv|listen=" + IntToString(nMatch) + "|spkself=" + IntToString(oShouter == OBJECT_SELF)
        + "|spkpc=" + IntToString(GetIsPC(oShouter)) + "|spkvalid=" + IntToString(GetIsObjectValid(oShouter))
        + "|spk=" + GetTag(oShouter)
        + "|psvalid=" + IntToString(GetIsObjectValid(GetPCSpeaker())));
    if (!GetIsPC(oShouter))
    {
        if (nMatch == -1)
        {
            ClearAllActions();
            int b = BeginConversation();
            Note("begin=" + IntToString(b) + "|inconvself=" + IntToString(IsInConversation(OBJECT_SELF)));
        }
    }
    else
    {
        Note("else.pcshouter");
    }
}
