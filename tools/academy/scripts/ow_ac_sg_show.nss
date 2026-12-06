#include "ow_ac_new_inc"
void main()
{
    object oPC = GetPCSpeaker();
    object o = AcSinger();
    string s = OW_SongList(oPC);
    SetCustomToken(9103, s == "" ? "-" : s);
    SetCustomToken(9104, IntToString(OW_SongLevel(oPC)));
    SetCustomToken(9105, IntToString(OW_SongUses(oPC)));
    int bHears = GetIsObjectValid(o) && OW_SongHears(o, oPC, 13);
    SetCustomToken(9106, IntToString(bHears));
    AcSay("song show level " + IntToString(OW_SongLevel(oPC)) + " uses " + IntToString(OW_SongUses(oPC)) + " hears " + IntToString(bHears) + " list " + s);
}
