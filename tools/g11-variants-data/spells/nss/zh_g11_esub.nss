// Evoker Energy Substitution (Unearthed Arcana, feat 28537): free action before casting. The sub-spell's Label ends in the
// energy; the next spell with an energy descriptor cast from a slot deals that energy instead (OW_SUDDEN_META: Energy
// Substitution is bit 22, the energy 1 acid .. 5 sonic sits from bit 23). Choosing again replaces the energy.
void main()
{
    object oMe = OBJECT_SELF;
    string sKind = Get2DAString("spells", "Label", GetSpellId());
    sKind = GetSubString(sKind, 13, GetStringLength(sKind) - 13);   // after "ZH_G11_28537_"
    int nType = 5;
    string sName = "音波";
    if (sKind == "Acid")             { nType = 1; sName = "强酸"; }
    else if (sKind == "Cold")        { nType = 2; sName = "寒冷"; }
    else if (sKind == "Electricity") { nType = 3; sName = "电击"; }
    else if (sKind == "Fire")        { nType = 4; sName = "火焰"; }
    int nPending = GetLocalInt(oMe, "OW_SUDDEN_META") & ~(7 << 23);
    SetLocalInt(oMe, "OW_SUDDEN_META", nPending | 4194304 | (nType << 23));
    SendMessageToPC(oMe, "能量转化：下一个带能量描述语的法术改为" + sName + "。");
}
