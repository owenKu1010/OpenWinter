// The tutorial. A station is a helper NPC_T_<n> with the integer STATION and the conversation DIALOG; its texts are its own
// string variables. What a player has done is on the player (AC_T_*); that the tutorial is over is in the campaign database,
// so the same character starts in the hall the next time.
const string AC_T_BASE = "OW_ACADEMY";

object AcTutorNpc(int nStation) { return GetObjectByTag("NPC_T_" + IntToString(nStation)); }

int AcTutorOver(object oPC) { return GetCampaignInt(AC_T_BASE, "TUTOR_OVER", oPC); }

void AcTutorLog(object oPC, string sWhat) { WriteTimestampedLogEntry("VISUAL|note|academy|tutor " + sWhat); }

void AcTutorJournal(object oPC, int nState) { AddJournalQuestEntry("ow_tutor", nState, oPC, FALSE); }

void AcTutorBegin(string sDialog, object oPC) { BeginConversation(sDialog, oPC); }

// Opens a station's conversation: the rules in use first, the other ones after them.
void AcTutorOpen(object oNpc, object oPC)
{
    int nToken = GetLocalInt(oNpc, "TOKEN");
    if (nToken)
    {
        int bClassic = OW_Rule("Classic", OW_IsClassic());
        SetCustomToken(nToken, GetLocalString(oNpc, bClassic ? "CLASSIC" : "PNP"));
        SetCustomToken(nToken + 1, GetLocalString(oNpc, bClassic ? "PNP" : "CLASSIC"));
    }
    AssignCommand(oNpc, AcTutorBegin(GetLocalString(oNpc, "DIALOG"), oPC));
}

// Opens it by itself, once for each player; not in the middle of something.
void AcTutorMeet(int nStation, object oPC)
{
    string sSeen = "AC_T_SEEN_" + IntToString(nStation);
    if (GetLocalInt(oPC, sSeen) || GetIsInCombat(oPC) || IsInConversation(oPC)) return;
    if (GetTag(GetArea(oPC)) != "ac_tutor") return;
    SetLocalInt(oPC, sSeen, TRUE);
    AcTutorOpen(AcTutorNpc(nStation), oPC);
}

// Arriving by a jump does not enter the trigger it ends in, so the station's helper is told of it here.
void AcTutorGo(object oPC, int nStation)
{
    object oThere = GetWaypointByTag("WP_T_" + IntToString(nStation));
    AssignCommand(oPC, JumpToObject(oThere));
    DelayCommand(3.0, AcTutorMeet(nStation, oPC));
}

void AcTutorPass(object oPC, int nStation)
{
    string sPass = "AC_T_PASS_" + IntToString(nStation);
    if (GetLocalInt(oPC, sPass)) return;
    SetLocalInt(oPC, sPass, TRUE);
    AcTutorJournal(oPC, nStation * 10);
    FloatingTextStringOnCreature(GetLocalString(AcTutorNpc(nStation), "PASSED"), oPC, FALSE);
    AcTutorLog(oPC, "pass " + IntToString(nStation));
}

void AcTutorEnd(object oPC)
{
    SetCampaignInt(AC_T_BASE, "TUTOR_OVER", TRUE, oPC);
    AcTutorJournal(oPC, 90);
    AcTutorLog(oPC, "over");
    AssignCommand(oPC, JumpToObject(GetWaypointByTag("WP_H_START")));
}

// From the hall, to see a station again: as if for the first time.
void AcTutorAgain(object oPC, int nFrom)
{
    int n;
    for (n = nFrom; n <= 8; n++)
    {
        DeleteLocalInt(oPC, "AC_T_SEEN_" + IntToString(n));
        DeleteLocalInt(oPC, "AC_T_PASS_" + IntToString(n));
    }
    DeleteLocalInt(oPC, "AC_T_NEW");
    SetLocalInt(oPC, "AC_T_HERE", TRUE);
    if (nFrom) AcTutorGo(oPC, nFrom);
    else AssignCommand(oPC, JumpToObject(GetWaypointByTag("WP_T_START")));
}
