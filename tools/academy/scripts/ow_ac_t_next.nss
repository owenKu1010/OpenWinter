// On to the next station, done with this one or not.
#include "ow_inc"
#include "ow_ac_t_inc"
void main() { AcTutorGo(GetPCSpeaker(), StringToInt(GetStringRight(GetLocalString(OBJECT_SELF, "NEXT"), 1))); }
