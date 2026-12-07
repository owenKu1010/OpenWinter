// Soulwarp Strike (Su) (Complete Mage, monk 1, feat 29082): free action before the attack roll, once a round; a miss wastes it.
// The unarmed hit also leaves a living creature nauseated for 1 round, or sickened for 1 round on a Fortitude save.
void ZhReady()
{
    DeleteLocalInt(OBJECT_SELF, "ZH_G11_SOUL_ROUND");
}

void ZhExpire()
{
    DeleteLocalInt(OBJECT_SELF, "ZH_G11_SOUL_ON");
}

void main()
{
    object oMe = OBJECT_SELF;
    if (GetLocalInt(oMe, "ZH_G11_SOUL_ROUND"))
    {
        IncrementRemainingFeatUses(oMe, 29082);
        SendMessageToPC(oMe, "扭魂打击每轮只能用一次。");
        return;
    }
    SetLocalInt(oMe, "ZH_G11_SOUL_ROUND", 1);
    SetLocalInt(oMe, "ZH_G11_SOUL_ON", 1);
    string sList = GetLocalString(oMe, "OW_NEXT_HIT_SCRIPT");
    if (FindSubString(sList, "zh_g11_soulhit") < 0)
        SetLocalString(oMe, "OW_NEXT_HIT_SCRIPT", sList == "" ? "zh_g11_soulhit" : sList + ";zh_g11_soulhit");
    SetLocalString(oMe, "OW_NEXT_HIT_KIND", "unarmed;spend");
    DelayCommand(5.9, ZhExpire());
    DelayCommand(6.0, ZhReady());
}
