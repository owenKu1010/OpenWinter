// Sense Prey (DotU, favored soul, feat 29091): tremorsense 5 ft (10th 20 ft, 15th 30 ft) for one round a class level, 3 a day.
void ZhEnd(object oMe, int nWas, int nStamp)
{
    if (GetLocalInt(oMe, "ZH_G11_SENSE") != nStamp) return;
    if (nWas > 0) SetLocalInt(oMe, "OW_TREMOR", nWas); else DeleteLocalInt(oMe, "OW_TREMOR");
    DeleteLocalInt(oMe, "ZH_G11_SENSE_WAS");
    SendMessageToPC(oMe, "颤动感知结束。");
}

void main()
{
    object oMe = OBJECT_SELF;
    int nLevel = GetLevelByClass(225, oMe);
    if (nLevel < 1) return;
    int nFeet = nLevel >= 15 ? 30 : nLevel >= 10 ? 20 : 5;
    int nStamp = GetLocalInt(oMe, "ZH_G11_SENSE") + 1;
    // using it again while it runs keeps the value from before the first use
    int nWas = GetLocalInt(oMe, "ZH_G11_SENSE_WAS");
    if (nWas == 0) { nWas = GetLocalInt(oMe, "OW_TREMOR") + 1; SetLocalInt(oMe, "ZH_G11_SENSE_WAS", nWas); }
    SetLocalInt(oMe, "ZH_G11_SENSE", nStamp);
    SetLocalInt(oMe, "OW_TREMOR", nWas - 1 > nFeet ? nWas - 1 : nFeet);
    DelayCommand(6.0 * nLevel, ZhEnd(oMe, nWas - 1, nStamp));
}
