#include "ow_ac_lg_inc"
void main() { AcSkillAtLeast(GetPCSpeaker(), 11, 10); AcLog("legend perform " + IntToString(GetSkillRank(11, GetPCSpeaker(), TRUE))); }
