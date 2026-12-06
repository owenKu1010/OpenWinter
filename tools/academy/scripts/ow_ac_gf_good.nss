#include "ow_ac_new_inc"
// The graft desk: makes the player good, to meet the evil grafters' refusal; the word goes to token 9122.
void main()
{
    object oPC = GetPCSpeaker();
    AdjustAlignment(oPC, ALIGNMENT_GOOD, 100, FALSE);
    SetCustomToken(9122, GetLocalString(OBJECT_SELF, GetAlignmentGoodEvil(oPC) == ALIGNMENT_GOOD ? "WORD_GOOD" : "WORD_NEUTRAL"));
    AcLog("graft align " + IntToString(GetGoodEvilValue(oPC)));
}
