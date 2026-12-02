#include "ow_ac_tg_inc"
void main()
{
    WriteTimestampedLogEntry("VISUAL|note|academy|targets back");
    AcTargetsBack(GetArea(GetPCSpeaker()));
}
