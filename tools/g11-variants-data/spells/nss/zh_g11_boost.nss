// Ability boosts that last 1 minute a class level: CW variant paladin Divine Might (+4 Str/Wis/Cha) and variant ranger Nature's
// Blessing (+4 Con/Dex/Wis), UA transmuter Enhance Attribute (+2). The spell Label: ZH_G11_BOOST_<PAL|RAN|TRA>_<STR..CHA>.
void main()
{
    object oMe = OBJECT_SELF;
    string sLabel = GetStringUpperCase(Get2DAString("spells", "Label", GetSpellId()));
    string sWho = GetSubString(sLabel, 13, 3), sAb = GetStringRight(sLabel, 3);
    int nClass = sWho == "PAL" ? CLASS_TYPE_PALADIN : sWho == "RAN" ? CLASS_TYPE_RANGER : CLASS_TYPE_WIZARD;
    int nAb = sAb == "STR" ? ABILITY_STRENGTH : sAb == "DEX" ? ABILITY_DEXTERITY : sAb == "CON" ? ABILITY_CONSTITUTION :
              sAb == "INT" ? ABILITY_INTELLIGENCE : sAb == "WIS" ? ABILITY_WISDOM : ABILITY_CHARISMA;
    int nLevel = GetLevelByClass(nClass, oMe);
    if (nLevel < 1) nLevel = 1;
    effect e = GetFirstEffect(oMe);
    while (GetIsEffectValid(e))
    {
        if (GetEffectTag(e) == "ZH_G11_BOOST") RemoveEffect(oMe, e);
        e = GetNextEffect(oMe);
    }
    ApplyEffectToObject(DURATION_TYPE_TEMPORARY, TagEffect(ExtraordinaryEffect(EffectAbilityIncrease(nAb, sWho == "TRA" ? 2 : 4)), "ZH_G11_BOOST"), oMe, TurnsToSeconds(nLevel));
    ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectVisualEffect(VFX_IMP_IMPROVE_ABILITY_SCORE), oMe);
}
