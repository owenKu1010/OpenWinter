#include "ow_ac_new_inc"
// The components desk: a spell component pouch and a holy symbol (any item with these tags counts).
// The names come from the desk's local strings (scripts are ASCII only).
void main()
{
    object oPC = GetPCSpeaker();
    object o = CreateItemOnObject("nw_it_msmlmisc06", oPC, 1, "OW_COMPONENT_POUCH");
    SetName(o, GetLocalString(OBJECT_SELF, "POUCH_NAME"));
    SetDescription(o, GetLocalString(OBJECT_SELF, "POUCH_DESC"));
    o = CreateItemOnObject("nw_it_msmlmisc06", oPC, 1, "OW_HOLY_SYMBOL");
    SetName(o, GetLocalString(OBJECT_SELF, "SYMBOL_NAME"));
    SetDescription(o, GetLocalString(OBJECT_SELF, "SYMBOL_DESC"));
    AcLog("components given " + IntToString(GetIsObjectValid(GetItemPossessedBy(oPC, "OW_COMPONENT_POUCH"))));
}
