#include "ow_ac_new_inc"
// The player sings Inspire Courage itself: the feat and Perform 10 are given; the song level comes from bard levels
// (or another class of the BARDIC pool), which only levelling up gives.
void main()
{
    object oPC = GetPCSpeaker();
    AcAddFeat(oPC, 29181);
    AcSkillAtLeast(oPC, SKILL_PERFORM, 10);
    int r = OW_StartSong(oPC, 13);
    SetCustomToken(9102, IntToString(r));
    AcSay("I sing " + IntToString(r));
}
