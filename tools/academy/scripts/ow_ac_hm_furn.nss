#include "ow_ac_new_inc"
// The desk's local strings CHAIR_NAME and CHAIR_DESC name it (scripts are ASCII only).
// A piece of furniture as an item: tag OW_FURN_..., local string OW_FURN_PLACE = the placeable it is set down as.
void main()
{
    object oPC = GetPCSpeaker();
    object o = CreateItemOnObject("nw_it_msmlmisc06", oPC, 1, "OW_FURN_AC_CHAIR");
    SetName(o, GetLocalString(OBJECT_SELF, "CHAIR_NAME"));
    SetDescription(o, GetLocalString(OBJECT_SELF, "CHAIR_DESC"));
    SetLocalString(o, "OW_FURN_PLACE", "plc_chair");
    AcSay("furniture " + GetTag(o));
}
