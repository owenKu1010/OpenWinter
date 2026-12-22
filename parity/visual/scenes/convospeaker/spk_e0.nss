#include "visual_inc"
void main()
{
    WriteTimestampedLogEntry("VISUAL|note|convospeaker|entry|self=" + GetTag(OBJECT_SELF) + "|name=" + GetName(OBJECT_SELF));
}
