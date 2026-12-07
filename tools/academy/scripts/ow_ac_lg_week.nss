#include "ow_ac_lg_inc"
void main()
{
    SetTime(GetTimeHour() + 168, GetTimeMinute(), GetTimeSecond(), 0);
    AcLog("legend week passed");
}
