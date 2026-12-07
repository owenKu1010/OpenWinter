// 12-07 legendary location demos. The result page is token 9130, its words are the desk's local strings (scripts are ASCII only).
#include "ow_ac_new_inc"

void AcLegendSay(string sKey) { SetCustomToken(9130, GetLocalString(OBJECT_SELF, sKey)); }

// A module-script location is done: ask the engine for its reward.
void AcLegendDone(string sId)
{
    int r = OW_LegendLocComplete(GetPCSpeaker(), sId);
    AcLog("legend " + sId + " " + IntToString(r));
    AcLegendSay(r == 1 ? "R_OK" : r == -5 ? "R_CLASSIC" : "R_NO");
}

// d20 + the skill (by its skills.2da label; the ability modifier if the table has none) against nDC.
int AcLegendCheck(string sLabel, int nAbility, int nDC)
{
    object oPC = GetPCSpeaker();
    int i, nBonus = GetAbilityModifier(nAbility, oPC);
    for (i = 0; i < 80; i++)
        if (Get2DAString("skills", "Label", i) == sLabel)
        {
            int nSkill = GetSkillRank(i, oPC);
            if (nSkill > nBonus) nBonus = nSkill;
            break;
        }
    int nRoll = d20();
    AcLog("legend check " + sLabel + " " + IntToString(nRoll) + "+" + IntToString(nBonus) + " dc " + IntToString(nDC));
    return nRoll + nBonus >= nDC;
}
