// Deity's Favor (PHB2, favored soul 3, feat 29033, run by fork_aftercast): after a favored soul spell, an ally it affects (the
// target, else the caster) gains temporary hit points of 3 x spell level for 1 minute a spell level; 12th: every ally affected.
// Replaces what is left of an earlier one.
void ZhGive(object o, int nLevel)
{
    if (!GetIsObjectValid(o) || GetIsDead(o)) return;
    effect e = GetFirstEffect(o);
    while (GetIsEffectValid(e))
    {
        if (GetEffectTag(e) == "ZH_G11_FAVOR") RemoveEffect(o, e);
        e = GetNextEffect(o);
    }
    ApplyEffectToObject(DURATION_TYPE_TEMPORARY, TagEffect(SupernaturalEffect(EffectTemporaryHitpoints(3 * nLevel)), "ZH_G11_FAVOR"), o, TurnsToSeconds(nLevel));
}

void main()
{
    object oMe = OBJECT_SELF;
    int nLevel = GetLocalInt(oMe, "OW_CAST_LEVEL");
    if (GetLocalInt(oMe, "OW_CAST_CLASS") != 225 || nLevel < 1) return;
    int nAllies = GetLocalInt(oMe, "OW_CAST_ALLIES");
    object oTarget = GetLocalObject(oMe, "OW_CAST_TARGET");
    int i;
    if (GetLevelByClass(225, oMe) >= 12)
    {
        for (i = 0; i < nAllies; i++) ZhGive(GetLocalObject(oMe, "OW_CAST_ALLY_" + IntToString(i)), nLevel);
        return;
    }
    if (GetIsObjectValid(oTarget) && (oTarget == oMe || GetIsFriend(oTarget, oMe))) ZhGive(oTarget, nLevel);
    else if (nAllies > 0) ZhGive(GetLocalObject(oMe, "OW_CAST_ALLY_0"), nLevel);
}
