// Draconic Fist (Dragon Magic, monk 1, feat 29095): swift action; the next unarmed attack this round deals extra damage of the
// chosen energy (acid, cold, electricity, fire). A miss wastes it (OW_NEXT_HIT_KIND "unarmed;spend"). The sub-spell's Label
// ends in the energy.
void ZhExpire(int nSerial)
{
    if (GetLocalInt(OBJECT_SELF, "ZH_G11_DF_SERIAL") != nSerial) return;
    DeleteLocalInt(OBJECT_SELF, "ZH_G11_DF_TYPE");
}

void main()
{
    object oMe = OBJECT_SELF;
    string sKind = Get2DAString("spells", "Label", GetSpellId());
    sKind = GetSubString(sKind, 13, GetStringLength(sKind) - 13);   // after "ZH_G11_29095_"
    int nType = DAMAGE_TYPE_FIRE;
    if (sKind == "Acid") nType = DAMAGE_TYPE_ACID;
    else if (sKind == "Cold") nType = DAMAGE_TYPE_COLD;
    else if (sKind == "Electricity") nType = DAMAGE_TYPE_ELECTRICAL;
    SetLocalInt(oMe, "ZH_G11_DF_TYPE", nType);
    int nSerial = GetLocalInt(oMe, "ZH_G11_DF_SERIAL") + 1;
    SetLocalInt(oMe, "ZH_G11_DF_SERIAL", nSerial);
    string sList = GetLocalString(oMe, "OW_NEXT_HIT_SCRIPT");
    if (FindSubString(sList, "zh_g11_dfhit") < 0)
        SetLocalString(oMe, "OW_NEXT_HIT_SCRIPT", sList == "" ? "zh_g11_dfhit" : sList + ";zh_g11_dfhit");
    SetLocalString(oMe, "OW_NEXT_HIT_KIND", "unarmed;spend");
    DelayCommand(6.0, ZhExpire(nSerial));
}
