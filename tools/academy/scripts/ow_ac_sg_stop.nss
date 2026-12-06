#include "ow_ac_new_inc"
void main()
{
    object oPC = GetPCSpeaker();
    object o = AcSinger();
    int r = OW_StopSong(oPC);
    if (GetIsObjectValid(o))
    {
        if (OW_StopSong(o)) r = TRUE;
        if (GetMaster(o) == oPC) RemoveHenchman(oPC, o);
        AssignCommand(o, ClearAllActions());
        AssignCommand(o, ActionJumpToObject(GetWaypointByTag("WP_Y_SINGER")));
    }
    SetCustomToken(9102, IntToString(r));
    AcSay("songs stopped " + IntToString(r));
}
