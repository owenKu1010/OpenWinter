// Fiendish Flamewreath (PHB2, warlock 8, feat 29031): 1d6 fire (13th 2d6, 18th 5d6) to whoever hits in melee, 2 minutes; again to end it.
const string ZH_TAG = "ZH_G11_FLAMEWREATH";

void ZhShield(object oMe, int nDice)
{
    ApplyEffectToObject(DURATION_TYPE_TEMPORARY, TagEffect(SupernaturalEffect(EffectDamageShield(0, nDice, DAMAGE_TYPE_FIRE)), ZH_TAG + ";NOREACH"), oMe, 120.0);
}

void main()
{
    object oMe = OBJECT_SELF;
    int bOn = FALSE;
    effect e = GetFirstEffect(oMe);
    while (GetIsEffectValid(e))
    {
        if (FindSubString(GetEffectTag(e), ZH_TAG) == 0) { RemoveEffect(oMe, e); bOn = TRUE; }
        e = GetNextEffect(oMe);
    }
    if (bOn) { SendMessageToPC(oMe, "炼狱火环熄灭了。"); return; }
    int nLevel = GetLevelByClass(112, oMe);
    if (nLevel >= 18) { ZhShield(oMe, DAMAGE_BONUS_2d6); ZhShield(oMe, DAMAGE_BONUS_2d6); ZhShield(oMe, DAMAGE_BONUS_1d6); }
    else if (nLevel >= 13) ZhShield(oMe, DAMAGE_BONUS_2d6);
    else ZhShield(oMe, DAMAGE_BONUS_1d6);
    ApplyEffectToObject(DURATION_TYPE_TEMPORARY, TagEffect(SupernaturalEffect(EffectVisualEffect(VFX_DUR_LIGHT_ORANGE_5)), ZH_TAG), oMe, 120.0);
}
