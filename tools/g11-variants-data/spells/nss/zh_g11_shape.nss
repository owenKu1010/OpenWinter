// Shapeshift (PHB2 druid): swift, at will. The spell row's Label says which form (ZH_G11_SHAPE_<kind>); END changes back.
// The fork_form row gives body, Strength, natural armour, attacks and feats; this adds saves, immunities and the attack/damage
// bonus (druid level / 4) and magic natural weapons (level 4+). Effects tagged OW_FORM_<LABEL> leave with the form.
#include "ow_inc"

void WatchMagic(object oMe, string sForm)
{
    if (GetLocalString(oMe, "OW_FORM") == sForm) { DelayCommand(6.0, WatchMagic(oMe, sForm)); return; }
    effect e = GetFirstEffect(oMe);
    while (GetIsEffectValid(e))
    {
        if (GetEffectTag(e) == "OW_WEAPON_COUNTS_AS:Magic" && GetEffectCreator(e) == oMe) RemoveEffect(oMe, e);
        e = GetNextEffect(oMe);
    }
}

void Give(object oMe, effect e, string sForm)
{
    ApplyEffectToObject(DURATION_TYPE_PERMANENT, TagEffect(SupernaturalEffect(e), "OW_FORM_" + GetStringUpperCase(sForm)), oMe);
}

void main()
{
    object oMe = OBJECT_SELF;
    string sKind = GetStringUpperCase(Get2DAString("spells", "Label", GetSpellId()));
    sKind = GetSubString(sKind, 14, GetStringLength(sKind) - 14);   // after "ZH_G11_SHAPE_"
    if (sKind == "END") { OW_ShiftForm(oMe, ""); return; }

    int nLevel = GetLevelByClass(CLASS_TYPE_DRUID, oMe);
    string sForm;
    int nFort = 0, nRef = 0, nWill = 0, nImmune = -1;
    if (sKind == "PRED")      sForm = nLevel >= 4 ? "zh_shape_pred4" : "zh_shape_pred";
    else if (sKind == "AIR")  { sForm = nLevel >= 7 ? "zh_shape_air7" : "zh_shape_air"; nRef = 2; }
    else if (sKind == "BEAST") { sForm = nLevel >= 10 ? "zh_shape_beast10" : "zh_shape_beast"; nFort = 4; }
    else if (sKind == "TREE") { sForm = nLevel >= 14 ? "zh_shape_tree14" : "zh_shape_tree"; nFort = 4; nWill = 4; }
    else
    {
        string sElem = sKind == "EAIR" ? "air" : sKind == "EEARTH" ? "earth" : sKind == "EFIRE" ? "fire" : "water";
        sForm = (nLevel >= 18 ? "zh_shape18_" : "zh_shape_") + sElem;
        nFort = 4; nRef = 4; nWill = 4;
        nImmune = sKind == "EAIR" ? DAMAGE_TYPE_ELECTRICAL : sKind == "EEARTH" ? DAMAGE_TYPE_ACID : sKind == "EFIRE" ? DAMAGE_TYPE_FIRE : DAMAGE_TYPE_COLD;
    }

    int nDid = OW_ShiftForm(oMe, sForm);
    if (nDid != 1)
    {
        if (nDid != -2) SendMessageToPC(oMe, "现在还不能化身为这种形态。");
        return;
    }
    if (nFort > 0) Give(oMe, EffectSavingThrowIncrease(SAVING_THROW_FORT, nFort), sForm);
    if (nRef > 0)  Give(oMe, EffectSavingThrowIncrease(SAVING_THROW_REFLEX, nRef), sForm);
    if (nWill > 0) Give(oMe, EffectSavingThrowIncrease(SAVING_THROW_WILL, nWill), sForm);
    if (nImmune >= 0)
    {
        Give(oMe, EffectDamageImmunityIncrease(nImmune, 100), sForm);
        Give(oMe, EffectImmunity(IMMUNITY_TYPE_CRITICAL_HIT), sForm);
    }
    int nBonus = nLevel / 4;
    if (nBonus > 5) nBonus = 5;
    if (nBonus > 0)
    {
        Give(oMe, EffectAttackIncrease(nBonus), sForm);
        Give(oMe, EffectDamageIncrease(nBonus, DAMAGE_TYPE_BLUDGEONING), sForm);   // DAMAGE_BONUS_1..5 are 1..5
        ApplyEffectToObject(DURATION_TYPE_PERMANENT, TagEffect(SupernaturalEffect(EffectVisualEffect(VFX_DUR_CESSATE_NEUTRAL)), "OW_WEAPON_COUNTS_AS:Magic"), oMe);
        DelayCommand(6.0, WatchMagic(oMe, sForm));
    }
}
