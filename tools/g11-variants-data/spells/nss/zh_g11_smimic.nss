// Mimicry Song (DS, bard variant): allies within 30 ft gain Move Silently +2, +2 more every 5 bard levels (+10 at 20th), while sung.
#include "ow_inc"
void main()
{
    object oMe = OBJECT_SELF;
    int nEvent = GetLocalInt(oMe, "OW_SONG_EVENT");
    if (nEvent != 1 && nEvent != 2) return;
    int nBonus = 2 + 2 * (GetLevelByClass(CLASS_TYPE_BARD, oMe) / 5);
    if (nBonus > 10) nBonus = 10;
    location l = GetLocation(oMe);
    object o = GetFirstObjectInShape(SHAPE_SPHERE, 9.1, l);
    while (GetIsObjectValid(o))
    {
        if (!GetIsDead(o) && (o == oMe || GetIsFriend(o, oMe)) && (o == oMe || OW_SongHears(oMe, o, GetLocalInt(oMe, "OW_SONG_ROW"))))
        {
            effect e = GetFirstEffect(o);
            while (GetIsEffectValid(e))
            {
                if (GetEffectTag(e) == "ZH_G11_MIMIC") RemoveEffect(o, e);
                e = GetNextEffect(o);
            }
            ApplyEffectToObject(DURATION_TYPE_TEMPORARY, TagEffect(SupernaturalEffect(EffectSkillIncrease(SKILL_MOVE_SILENTLY, nBonus)), "ZH_G11_MIMIC"), o, 7.0);
        }
        o = GetNextObjectInShape(SHAPE_SPHERE, 9.1, l);
    }
}
