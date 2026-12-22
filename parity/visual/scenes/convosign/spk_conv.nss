#include "visual_inc"
// OnConversation of the probe creature: the stock nw_c2_default4 shape (record, then BeginConversation()).
void main()
{
    WriteTimestampedLogEntry("VISUAL|note|convosign|npc.conv|listen=" + IntToString(GetListenPatternNumber())
        + "|spkself=" + IntToString(GetLastSpeaker() == OBJECT_SELF)
        + "|began=" + IntToString(BeginConversation()));
}
