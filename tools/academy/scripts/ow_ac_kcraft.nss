#include "ow_ac_inc"
void AcFeat(int nFeat)
{
    NWNXPushInt(nFeat);
    NWNXPushObject(GetPCSpeaker());
    NWNXCall("NWNX_Creature", "AddFeat");
}
void main()
{
    AcFeat(944); AcFeat(945); AcFeat(946);
    AcXP(10000);
    AcGold(5000);
    AcGive("x2_it_cfm_bscrl", 3); AcGive("x2_it_cfm_pbottl", 3); AcGive("x2_it_cfm_wand", 2);
}
