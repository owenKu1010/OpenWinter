#include "ow_ac_lg_inc"
// The trinket is the token the engine looks for (tag ow_thieftoken): carried, the leadership bonus counts.
void main()
{
    object oPC = GetPCSpeaker();
    if (!GetIsObjectValid(GetItemPossessedBy(oPC, "ow_thieftoken")))
    {
        object o = CreateItemOnObject("nw_it_msmlmisc13", oPC, 1, "ow_thieftoken");
        SetName(o, GetLocalString(OBJECT_SELF, "TOKEN_NAME"));
        AcLog("legend token " + IntToString(GetIsObjectValid(o)));
    }
    AcLegendDone("court_of_thieves");
}
