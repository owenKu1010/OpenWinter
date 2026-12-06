// A desk or helper that is a person: its conversation event opens the dialog named in DIALOG, as ow_ac_talk does for
// a placeable; a tutor (AC_TUTOR) as ow_ac_t_talk does. Whatever its look, it speaks only Common to the player under
// the tabletop languages (OW_LANGS: the fork_language row labelled Common, else 18, as the engine finds it).
#include "ow_inc"
#include "ow_ac_t_inc"
void main()
{
    if (GetListenPatternNumber() != -1) return;
    object oPC = GetLastSpeaker();
    if (!GetIsObjectValid(oPC)) return;
    if (GetLocalString(OBJECT_SELF, "OW_LANGS") == "")
    {
        int nCommon = 18, i;
        for (i = 0; i < 31; i++)
            if (Get2DAString("fork_language", "Label", i) == "Common") { nCommon = i; break; }
        SetLocalString(OBJECT_SELF, "OW_LANGS", IntToString(nCommon));
    }
    if (GetLocalInt(OBJECT_SELF, "AC_TUTOR")) { AcTutorOpen(OBJECT_SELF, oPC); return; }
    string sDialog = GetLocalString(OBJECT_SELF, "DIALOG");
    if (sDialog != "") BeginConversation(sDialog, oPC);
}
