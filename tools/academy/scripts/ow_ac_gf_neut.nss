#include "ow_ac_new_inc"
// The graft desk: back to true neutral (50/50); the word goes to token 9122.
void main()
{
    object oPC = GetPCSpeaker();
    int nGood = GetGoodEvilValue(oPC);
    if (nGood > 50) AdjustAlignment(oPC, ALIGNMENT_EVIL, nGood - 50, FALSE);
    if (nGood < 50) AdjustAlignment(oPC, ALIGNMENT_GOOD, 50 - nGood, FALSE);
    SetCustomToken(9122, GetLocalString(OBJECT_SELF, GetAlignmentGoodEvil(oPC) == ALIGNMENT_GOOD ? "WORD_GOOD" : "WORD_NEUTRAL"));
    AcLog("graft align " + IntToString(GetGoodEvilValue(oPC)));
}
