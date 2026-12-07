// Inspire Awe (DrM, bard variant): enemies within 30 ft (8th: 60 ft) who hear are shaken while they hear and 1 round after (14th:
// 5 rounds); Will DC = the Perform check; one try per creature a day; 20th: a failed save also frightens for a round.
#include "ow_inc"
void main()
{
    object oMe = OBJECT_SELF;
    int nEvent = GetLocalInt(oMe, "OW_SONG_EVENT");
    if (nEvent != 1 && nEvent != 2) return;
    if (nEvent == 1) SetLocalInt(oMe, "ZH_G11_AWE_DC", d20() + GetSkillRank(SKILL_PERFORM, oMe));
    int nDC = GetLocalInt(oMe, "ZH_G11_AWE_DC");
    int nBard = GetLevelByClass(CLASS_TYPE_BARD, oMe);
    float fRange = nBard >= 8 ? 18.3 : 9.1;
    int nStay = nBard >= 14 ? 5 : 1;
    int nDay = GetCalendarYear() * 400 + GetCalendarMonth() * 31 + GetCalendarDay();
    string sKey = "ZH_G11_AWE_" + ObjectToString(oMe);
    location l = GetLocation(oMe);
    object o = GetFirstObjectInShape(SHAPE_SPHERE, fRange, l);
    while (GetIsObjectValid(o))
    {
        if (o != oMe && !GetIsDead(o) && GetIsEnemy(o, oMe) && OW_SongHears(oMe, o, GetLocalInt(oMe, "OW_SONG_ROW")))
        {
            // +day: shaken; -day: saved. One try a day.
            int nState = GetLocalInt(o, sKey);
            if (nState != nDay && nState != -nDay)
            {
                if (WillSave(o, nDC, SAVING_THROW_TYPE_FEAR, oMe) == 0)
                {
                    nState = nDay;
                    if (nBard >= 20) ApplyEffectToObject(DURATION_TYPE_TEMPORARY, SupernaturalEffect(EffectFrightened()), o, 6.0);
                }
                else nState = -nDay;
                SetLocalInt(o, sKey, nState);
            }
            if (nState == nDay)
            {
                effect e = GetFirstEffect(o);
                while (GetIsEffectValid(e))
                {
                    if (GetEffectTag(e) == sKey) RemoveEffect(o, e);
                    e = GetNextEffect(o);
                }
                ApplyEffectToObject(DURATION_TYPE_TEMPORARY, TagEffect(SupernaturalEffect(OW_EffectShaken()), sKey), o, RoundsToSeconds(nStay + 1));
            }
        }
        o = GetNextObjectInShape(SHAPE_SPHERE, fRange, l);
    }
}
