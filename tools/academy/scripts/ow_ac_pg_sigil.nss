#include "ow_ac_new_inc"
// The Sigil door's OnUsed (it runs after the portal took the user): a portal home beside the player in Sigil.
void main() { object oPC = GetLastUsedBy(); DelayCommand(1.0, AcBackGate(oPC, GetArea(OBJECT_SELF), GetLocalString(OBJECT_SELF, "BACK_NAME"), GetLocalString(OBJECT_SELF, "BACK_DESC"))); }
