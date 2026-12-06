#include "ow_ac_new_inc"
// The rites desk: one dragon scale, 100 gold and the feat that opens the dragonborn's rite of rebirth (26678; tabletop rules).
void main()
{
    object oPC = GetPCSpeaker();
    object o = CreateItemOnObject("zh_it_mdscale", oPC);
    AcGold(100);
    AcAddFeat(oPC, 26678);
    AcLog("rite scale " + IntToString(GetIsObjectValid(o)) + " feat " + IntToString(GetHasFeat(26678, oPC)));
}
