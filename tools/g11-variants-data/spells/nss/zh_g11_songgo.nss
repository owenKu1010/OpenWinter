// Starts a G11 variant song (fork_song by Label). The engine spends the bardic music use and the standard action.
#include "ow_inc"
void main()
{
    object oMe = OBJECT_SELF;
    string sFeat = GetSubString(Get2DAString("spells", "Label", GetSpellId()), 7, 10);
    string sSong = sFeat == "29098" ? "zh_g11_awe" : sFeat == "29118" ? "zh_g11_spbreak" : sFeat == "29035" ? "zh_g11_mimic" : "zh_g11_fortify";
    if (OW_SongBegin(oMe, sSong) != 1) SendMessageToPC(oMe, "现在唱不了（次数、表演级数、沉默或已经在唱）。");
}
