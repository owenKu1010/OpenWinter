#include "ow_ac_new_inc"
// The graft desk: the Graft Flesh (construct) feat, which asks no race, with gold and XP to make a graft.
void main()
{
    object oPC = GetPCSpeaker();
    AcAddFeat(oPC, 29141);
    AcXP(5000);
    AcGold(20000);
    AcLog("graft feat " + IntToString(GetHasFeat(29141, oPC)));
}
