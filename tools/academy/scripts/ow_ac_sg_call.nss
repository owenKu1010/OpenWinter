#include "ow_ac_new_inc"
// The desk's singer TG_Y_SINGER (placed in ac_sys): made a bard of level 3 with the dawncaller's Inspire Courage
// (fork_song row 13: feat 29181, Perform 10, song level 1) and taken on as a henchman, so the player is its ally and
// hears the song.
void main()
{
    object oPC = GetPCSpeaker();
    object o = AcSinger();
    if (!GetIsObjectValid(o)) { SetCustomToken(9102, "-9"); AcSay("no singer"); return; }
    if (GetLevelByClass(CLASS_TYPE_BARD, o) < 3)
    {
        AcClassAt(o, 0, CLASS_TYPE_BARD, 3);
        AcAddFeat(o, 29181);
        AcSkillAtLeast(o, SKILL_PERFORM, 10);
    }
    if (GetMaster(o) != oPC) AddHenchman(oPC, o);
    // The song reaches 30 feet: the singer steps up beside the player first.
    if (GetDistanceBetween(o, oPC) > 3.0)
    {
        AssignCommand(o, ClearAllActions());
        AssignCommand(o, JumpToLocation(Location(GetArea(oPC), GetPosition(oPC) + AngleToVector(GetFacing(oPC) + 90.0) * 2.0, GetFacing(oPC))));
    }
    int r = OW_StartSong(o, 13);
    SetCustomToken(9102, IntToString(r));
    AcSay("singer sings " + IntToString(r));
}
