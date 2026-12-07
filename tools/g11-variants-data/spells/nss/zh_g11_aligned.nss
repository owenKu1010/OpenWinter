// Aligned Strike (CC, fighter, feat 28520): the weapon counts as one of one's own alignment against damage reduction.
// A free action; each use moves to the next choice: law/chaos axis, good/evil axis, off.
const string ZH_TAG = "OW_WEAPON_COUNTS_AS:";

void main()
{
    object oMe = OBJECT_SELF;
    string sLaw = GetAlignmentLawChaos(oMe) == ALIGNMENT_LAWFUL ? "Lawful" : GetAlignmentLawChaos(oMe) == ALIGNMENT_CHAOTIC ? "Chaotic" : "";
    string sGood = GetAlignmentGoodEvil(oMe) == ALIGNMENT_GOOD ? "Good" : GetAlignmentGoodEvil(oMe) == ALIGNMENT_EVIL ? "Evil" : "";
    string sWas = "";
    effect e = GetFirstEffect(oMe);
    while (GetIsEffectValid(e))
    {
        string sTag = GetEffectTag(e);
        if (GetStringLeft(sTag, GetStringLength(ZH_TAG)) == ZH_TAG && (sTag == ZH_TAG + sLaw || sTag == ZH_TAG + sGood))
        {
            sWas = GetStringRight(sTag, GetStringLength(sTag) - GetStringLength(ZH_TAG));
            RemoveEffect(oMe, e);
        }
        e = GetNextEffect(oMe);
    }
    string sNext = sWas == "" ? (sGood != "" ? sGood : sLaw) : (sWas == sGood ? sLaw : "");
    if (sNext == "")
    {
        SendMessageToPC(oMe, sWas == "" ? "绝对中立的角色没有可用的阵营。" : "阵营之击已停止。");
        return;
    }
    ApplyEffectToObject(DURATION_TYPE_PERMANENT, TagEffect(SupernaturalEffect(EffectVisualEffect(VFX_DUR_CESSATE_NEUTRAL)), ZH_TAG + sNext), oMe);
    string sName = sNext == "Good" ? "善良" : sNext == "Evil" ? "邪恶" : sNext == "Lawful" ? "守序" : "混乱";
    SendMessageToPC(oMe, "武器现在视为" + sName + "。");
}
