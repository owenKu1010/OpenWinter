#include "parity_inc"
void main()
{
    PLog("dlg." + GetTag(OBJECT_SELF), IntToString(GetLocalInt(OBJECT_SELF, "e")));
    SetLocalInt(OBJECT_SELF, "e", GetLocalInt(OBJECT_SELF, "e") + 1);
}
