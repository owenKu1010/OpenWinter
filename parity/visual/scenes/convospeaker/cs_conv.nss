#include "visual_inc"
void main()
{
    WriteTimestampedLogEntry("VISUAL|note|convospeaker|conv|listen=" + IntToString(GetListenPatternNumber())
        + "|spkself=" + IntToString(GetLastSpeaker() == OBJECT_SELF)
        + "|began=" + IntToString(BeginConversation()));
}
