// The arena: the strength is a rung of the ladder on the desk (R<n>: blueprint, T<n>: name), the number is how many come
// at once. Both are on the player; nothing is set means the third rung and one foe.
#include "ow_ac_inc"
#include "ow_ac_tg_inc"

object AcArenaDesk() { return GetObjectByTag("NPC_A_DESK"); }

int AcArenaTier(object oPC)
{
    int n = GetLocalInt(oPC, "AC_A_TIER");
    return n < 1 ? 3 : n;
}

int AcArenaCount(object oPC)
{
    int n = GetLocalInt(oPC, "AC_A_COUNT");
    return n < 1 ? 1 : n;
}

void AcArenaShow()
{
    object oPC = GetPCSpeaker();
    SetCustomToken(9030, GetLocalString(AcArenaDesk(), "T" + IntToString(AcArenaTier(oPC))));
    SetCustomToken(9031, IntToString(AcArenaCount(oPC)));
}

void AcArenaTierBy(int nBy)
{
    object oPC = GetPCSpeaker();
    int n = AcArenaTier(oPC) + nBy;
    SetLocalInt(oPC, "AC_A_TIER", n < 1 ? 1 : (n > 10 ? 10 : n));
    AcArenaShow();
}

void AcArenaCountBy(int nBy)
{
    object oPC = GetPCSpeaker();
    int n = AcArenaCount(oPC) + nBy;
    SetLocalInt(oPC, "AC_A_COUNT", n < 1 ? 1 : (n > 10 ? 10 : n));
    AcArenaShow();
}

int AcArenaAlive(object oArea)
{
    int nAlive = 0;
    object o = GetFirstObjectInArea(oArea);
    while (GetIsObjectValid(o))
    {
        if (GetObjectType(o) == OBJECT_TYPE_CREATURE && GetTag(o) == "FO_A" && !GetIsDead(o)) nAlive++;
        o = GetNextObjectInArea(oArea);
    }
    return nAlive;
}

void AcArenaSpawn()
{
    object oPC = GetPCSpeaker();
    string sRes = GetLocalString(AcArenaDesk(), "R" + IntToString(AcArenaTier(oPC)));
    int nCount = AcArenaCount(oPC);
    int i;
    for (i = 0; i < nCount; i++)
    {
        object oFoe = CreateObject(OBJECT_TYPE_CREATURE, sRes, GetLocation(GetWaypointByTag("WP_A_S" + IntToString(1 + i % 5))), FALSE, "FO_A");
        if (!GetIsObjectValid(oFoe)) { AcSay("no such foe " + sRes); return; }
        AssignCommand(oFoe, ActionAttack(oPC));
    }
    AcSay("foes " + IntToString(nCount) + " " + sRes);
}
