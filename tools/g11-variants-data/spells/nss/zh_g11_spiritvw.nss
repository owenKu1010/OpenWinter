// View the Spirit World (CC, barbarian, feat 29059): once a day for half the barbarian level rounds: darkvision, see invisibility, +2 Search and Spot.
void main()
{
    object oMe = OBJECT_SELF;
    int nRounds = GetLevelByClass(CLASS_TYPE_BARBARIAN, oMe) / 2;
    if (nRounds < 1) nRounds = 1;
    effect e = EffectLinkEffects(EffectUltravision(), EffectSeeInvisible());
    e = EffectLinkEffects(e, EffectSkillIncrease(SKILL_SEARCH, 2));
    e = EffectLinkEffects(e, EffectSkillIncrease(SKILL_SPOT, 2));
    ApplyEffectToObject(DURATION_TYPE_TEMPORARY, SupernaturalEffect(e), oMe, 6.0 * nRounds);
}
