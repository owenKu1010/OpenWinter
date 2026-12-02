// The rules board: tells the player which rules this game uses (the texts are the board's own string variables).
#include "ow_inc"

void main()
{
    object oPC = GetLastUsedBy();
    int bClassic = OW_Rule("Classic", OW_IsClassic());
    SetCustomToken(9010, GetLocalString(OBJECT_SELF, bClassic ? "CLASSIC" : "PNP"));
    SetCustomToken(9011, GetLocalString(OBJECT_SELF, "HOW"));
    WriteTimestampedLogEntry("VISUAL|note|rules|" + (bClassic ? "classic" : "pnp"));
    AssignCommand(OBJECT_SELF, ActionStartConversation(oPC, "ow_ac_rules", TRUE, FALSE));
}
