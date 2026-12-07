// Stand Fast (paladin 5, feat 29108), save half: allies within 20 ft add the paladin's divine grace (Charisma) to one kind of save for a round.
void main()
{
    object oMe = OBJECT_SELF;
    int nCha = GetAbilityModifier(ABILITY_CHARISMA, oMe);
    if (nCha < 1) { SendMessageToPC(oMe, "魅力调整值不足，没有可以分给盟友的加值。"); return; }
    string sName = GetStringLowerCase(Get2DAString("spells", "Label", GetSpellId()));
    int nSave = FindSubString(sName, "fort") >= 0 ? SAVING_THROW_FORT : FindSubString(sName, "ref") >= 0 ? SAVING_THROW_REFLEX : SAVING_THROW_WILL;
    location l = GetLocation(oMe);
    object o = GetFirstObjectInShape(SHAPE_SPHERE, 6.1, l);
    while (GetIsObjectValid(o))
    {
        if (o != oMe && !GetIsDead(o) && GetIsFriend(o, oMe))
            ApplyEffectToObject(DURATION_TYPE_TEMPORARY, ExtraordinaryEffect(EffectSavingThrowIncrease(nSave, nCha)), o, 6.0);
        o = GetNextObjectInShape(SHAPE_SPHERE, 6.1, l);
    }
}
