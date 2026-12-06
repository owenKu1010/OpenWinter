#include "ow_ac_new_inc"
// The graft desk: opens the player's own graft panel, on the player.
void main()
{
    object oPC = GetPCSpeaker();
    AcLog("graft panel " + IntToString(OW_GraftPanel(oPC)));
}
