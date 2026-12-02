// The study: a group of one kind comes at the player. R1: blueprint, N1: how many, then R2/N2 (nothing: no second kind).
#include "ow_ac_inc"
#include "ow_ac_tg_inc"
void AcStudy(string sFirst, int nFirst, string sSecond = "", int nSecond = 0)
{
    object oPC = GetPCSpeaker();
    AcFoesGone(GetArea(oPC));
    int i;
    int nAll = nFirst + nSecond;
    for (i = 0; i < nAll; i++)
    {
        string sRes = i < nFirst ? sFirst : sSecond;
        object oFoe = CreateObject(OBJECT_TYPE_CREATURE, sRes, GetLocation(GetWaypointByTag("WP_R_S" + IntToString(1 + i % 3))), FALSE, "FO_R");
        if (!GetIsObjectValid(oFoe)) { AcSay("no such foe " + sRes); return; }
        AssignCommand(oFoe, ActionAttack(oPC));
    }
    AcSay("study " + IntToString(nAll) + " " + sFirst);
}
