// Adrenaline Boost (PHB2, marshal 4, feat 29026): temporary hit points equal to the marshal level to allies within 30 ft (twice for those below half), 1 minute a level.
const string ZH_TAG = "ZH_G11_ADRENALINE";

void main()
{
    object oMe = OBJECT_SELF;
    int nLevel = GetLevelByClass(59, oMe);
    location l = GetLocation(oMe);
    object o = GetFirstObjectInShape(SHAPE_SPHERE, 9.15, l);
    while (GetIsObjectValid(o))
    {
        if (o != oMe && GetIsFriend(o, oMe) && !GetIsDead(o) && GetAbilityScore(o, ABILITY_INTELLIGENCE) >= 3)
        {
            effect e = GetFirstEffect(o);
            while (GetIsEffectValid(e))
            {
                if (GetEffectTag(e) == ZH_TAG) RemoveEffect(o, e);
                e = GetNextEffect(o);
            }
            int nHP = GetCurrentHitPoints(o) * 2 < GetMaxHitPoints(o) ? 2 * nLevel : nLevel;
            ApplyEffectToObject(DURATION_TYPE_TEMPORARY, TagEffect(ExtraordinaryEffect(EffectTemporaryHitpoints(nHP)), ZH_TAG), o, TurnsToSeconds(nLevel));
            ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectVisualEffect(VFX_IMP_HOLY_AID), o);
        }
        o = GetNextObjectInShape(SHAPE_SPHERE, 9.15, l);
    }
}
