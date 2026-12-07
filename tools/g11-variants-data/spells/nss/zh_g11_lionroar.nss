// Totem Manifestation, lion (CC, barbarian, feat 29057): everything within 30 ft saves Will (10 + half level + Str) or is shaken for a round a barbarian level.
void main()
{
    object oMe = OBJECT_SELF;
    int nLevel = GetLevelByClass(CLASS_TYPE_BARBARIAN, oMe);
    int nDC = 10 + nLevel / 2 + GetAbilityModifier(ABILITY_STRENGTH, oMe);
    location l = GetLocation(oMe);
    ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectVisualEffect(VFX_FNF_HOWL_WAR_CRY), oMe);
    object o = GetFirstObjectInShape(SHAPE_SPHERE, 9.15, l);
    while (GetIsObjectValid(o))
    {
        if (o != oMe && !GetIsDead(o))
        {
            SignalEvent(o, EventSpellCastAt(oMe, GetSpellId(), GetIsEnemy(o, oMe)));
            if (!GetIsImmune(o, IMMUNITY_TYPE_FEAR, oMe) && !WillSave(o, nDC, SAVING_THROW_TYPE_FEAR, oMe))
            {
                effect e = EffectLinkEffects(EffectAttackDecrease(2), EffectSavingThrowDecrease(SAVING_THROW_ALL, 2));
                e = EffectLinkEffects(e, EffectSkillDecrease(SKILL_ALL_SKILLS, 2));
                e = EffectLinkEffects(e, EffectVisualEffect(VFX_DUR_MIND_AFFECTING_FEAR));
                ApplyEffectToObject(DURATION_TYPE_TEMPORARY, SupernaturalEffect(e), o, 6.0 * nLevel);
            }
        }
        o = GetNextObjectInShape(SHAPE_SPHERE, 9.15, l);
    }
}
