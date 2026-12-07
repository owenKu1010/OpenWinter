// Spellbreak Song (Su) (Complete Mage, bard 1): while sung, up to 3 rounds, enemies within 30 ft have a 20% chance to fail
// spells with a verbal component (OW_SPELL_FAIL_VERBAL). Renewed each round; it ends a round after the song stops reaching them.
#include "ow_inc"

void ZhEnd(int nSerial)
{
    if (GetLocalInt(OBJECT_SELF, "ZH_G11_SBREAK_SERIAL") == nSerial) DeleteLocalInt(OBJECT_SELF, "OW_SPELL_FAIL_VERBAL");
}

void main()
{
    object oMe = OBJECT_SELF;
    int nEvent = GetLocalInt(oMe, "OW_SONG_EVENT");
    if (nEvent != 1 && nEvent != 2) return;
    location l = GetLocation(oMe);
    object o = GetFirstObjectInShape(SHAPE_SPHERE, 9.1, l);
    while (GetIsObjectValid(o))
    {
        if (o != oMe && !GetIsDead(o) && GetIsEnemy(o, oMe) && OW_SongHears(oMe, o, GetLocalInt(oMe, "OW_SONG_ROW")))
        {
            int nSerial = GetLocalInt(o, "ZH_G11_SBREAK_SERIAL") + 1;
            SetLocalInt(o, "ZH_G11_SBREAK_SERIAL", nSerial);
            SetLocalInt(o, "OW_SPELL_FAIL_VERBAL", 20);
            AssignCommand(o, DelayCommand(6.5, ZhEnd(nSerial)));
        }
        o = GetNextObjectInShape(SHAPE_SPHERE, 9.1, l);
    }
}
