// Callback of zh_g11_rejuv: OW_SPENT_LEVEL is the level of the spell given up (-1 cancelled or none).
void main()
{
    object oMe = OBJECT_SELF;
    int nLevel = GetLocalInt(oMe, "OW_SPENT_LEVEL");
    if (nLevel < 1) { SendMessageToPC(oMe, "没有放弃法术。"); return; }
    location l = GetLocation(oMe);
    object o = GetFirstObjectInShape(SHAPE_SPHERE, 9.1, l);
    while (GetIsObjectValid(o))
    {
        if (!GetIsDead(o) && (o == oMe || GetIsFriend(o, oMe)))
        {
            effect e = GetFirstEffect(o);
            while (GetIsEffectValid(e))
            {
                if (GetEffectTag(e) == "ZH_G11_REJUV") RemoveEffect(o, e);
                e = GetNextEffect(o);
            }
            ApplyEffectToObject(DURATION_TYPE_TEMPORARY, TagEffect(SupernaturalEffect(EffectRegenerate(nLevel, 6.0)), "ZH_G11_REJUV"), o, RoundsToSeconds(3));
            ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectVisualEffect(VFX_IMP_HEALING_S), o);
        }
        o = GetNextObjectInShape(SHAPE_SPHERE, 9.1, l);
    }
}
