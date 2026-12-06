#include "ow_ac_new_inc"
// The craft desk: every crafting feat (potion, scroll, wand, construct, wondrous, arms and armor, rod, staff, ring),
// with XP and gold enough for a flesh golem (10,500). The caster level the tabletop rules ask for is the character's own.
void main()
{
    object oPC = GetPCSpeaker();
    AcAddFeat(oPC, 944); AcAddFeat(oPC, 945); AcAddFeat(oPC, 946); AcAddFeat(oPC, 2920); AcAddFeat(oPC, 2925);
    AcAddFeat(oPC, 2926); AcAddFeat(oPC, 2927); AcAddFeat(oPC, 2928); AcAddFeat(oPC, 2929);
    AcXP(20000);
    AcGold(20000);
    AcLog("craft feats " + IntToString(GetHasFeat(2920, oPC) + GetHasFeat(2925, oPC) + GetHasFeat(2926, oPC) + GetHasFeat(2928, oPC)));
}
