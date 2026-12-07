// Hymn of Fortification (CC, bard variant): as protection from evil on the bard and allies within 30 ft, concentration up to
// 2 minutes. Same effects as the protection spells against evil: AC and saves +2, immunity to mind effects.
#include "ow_inc"
void main()
{
    object oMe = OBJECT_SELF;
    int nEvent = GetLocalInt(oMe, "OW_SONG_EVENT");
    if (nEvent != 1 && nEvent != 2) return;
    effect eAll = EffectLinkEffects(VersusAlignmentEffect(EffectACIncrease(2, AC_DEFLECTION_BONUS), ALIGNMENT_ALL, ALIGNMENT_EVIL),
                                    VersusAlignmentEffect(EffectSavingThrowIncrease(SAVING_THROW_ALL, 2), ALIGNMENT_ALL, ALIGNMENT_EVIL));
    eAll = EffectLinkEffects(eAll, VersusAlignmentEffect(EffectImmunity(IMMUNITY_TYPE_MIND_SPELLS), ALIGNMENT_ALL, ALIGNMENT_EVIL));
    location l = GetLocation(oMe);
    object o = GetFirstObjectInShape(SHAPE_SPHERE, 9.1, l);
    while (GetIsObjectValid(o))
    {
        if (!GetIsDead(o) && (o == oMe || GetIsFriend(o, oMe)))
        {
            effect e = GetFirstEffect(o);
            while (GetIsEffectValid(e))
            {
                if (GetEffectTag(e) == "ZH_G11_FORTIFY") RemoveEffect(o, e);
                e = GetNextEffect(o);
            }
            ApplyEffectToObject(DURATION_TYPE_TEMPORARY, TagEffect(SupernaturalEffect(eAll), "ZH_G11_FORTIFY"), o, 7.0);
        }
        o = GetNextObjectInShape(SHAPE_SPHERE, 9.1, l);
    }
}
