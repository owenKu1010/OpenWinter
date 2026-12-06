// M2 (12-06): helpers for the new-system desks (homes, the curio bazaar, songs, incarnum, more planes).
#include "ow_inc"
#include "ow_ac_inc"

// The game's own NWNX_Creature calls (arguments pushed last first).
void AcAddFeat(object o, int nFeat)
{
    NWNXPushInt(nFeat);
    NWNXPushObject(o);
    NWNXCall("NWNX_Creature", "AddFeat");
}
void AcSkillAtLeast(object o, int nSkill, int nRank)
{
    if (GetSkillRank(nSkill, o, TRUE) >= nRank) return;
    NWNXPushInt(nRank);
    NWNXPushInt(nSkill);
    NWNXPushObject(o);
    NWNXCall("NWNX_Creature", "SetSkillRank");
}
void AcClassAt(object o, int nPosition, int nClass, int nLevel)
{
    NWNXPushInt(TRUE);
    NWNXPushInt(nClass);
    NWNXPushInt(nPosition);
    NWNXPushObject(o);
    NWNXCall("NWNX_Creature", "SetClassByPosition");
    NWNXPushInt(nLevel);
    NWNXPushInt(nPosition);
    NWNXPushObject(o);
    NWNXCall("NWNX_Creature", "SetLevelByPosition");
}

void AcLog(string sText) { WriteTimestampedLogEntry("VISUAL|note|academy|" + sText); }

// A way back from a plane the module did not build: once oPC has left sFrom, a portal home is set beside it there
// (the planes' own areas have no door to the academy). Its name and description are the local strings BACK_NAME
// and BACK_DESC of the object that sets it (a desk, a door): scripts are ASCII only. Tries again for a few seconds while the trip is under way.
void AcBackGate(object oPC, object oFrom, string sName, string sDesc, int nTries = 6)
{
    object oArea = GetArea(oPC);
    if (!GetIsObjectValid(oPC)) return;
    if (oArea == oFrom || !GetIsObjectValid(oArea))
    {
        if (nTries > 0) DelayCommand(1.0, AcBackGate(oPC, oFrom, sName, sDesc, nTries - 1));
        return;
    }
    object o = GetFirstObjectInArea(oArea);
    while (GetIsObjectValid(o))
    {
        if (GetTag(o) == "AC_BACK") return;
        o = GetNextObjectInArea(oArea);
    }
    vector v = GetPosition(oPC);
    float f = GetFacing(oPC);
    location l = Location(oArea, v + AngleToVector(f) * 2.0, f + 180.0);
    object oGate = CreateObject(OBJECT_TYPE_PLACEABLE, "plc_magicwhite", l, FALSE, "AC_BACK");
    SetName(oGate, sName);
    SetDescription(oGate, sDesc);
    SetLocalString(oGate, "OW_PLANE_PORTAL", "material");
    SetLocalString(oGate, "OW_PLANE_PORTAL_TO", "WP_H_START");
    SetUseableFlag(oGate, TRUE);
    AcLog("back gate " + GetResRef(oArea));
}

// Takes the speaker to sPlane by plane travel and leaves a portal home there.
void AcPlaneVisit(string sPlane)
{
    object oPC = GetPCSpeaker();
    object oFrom = GetArea(oPC);
    int r = OW_PlaneTravel(oPC, sPlane);
    SetCustomToken(9110, IntToString(r));
    AcSay("plane visit " + sPlane + " " + IntToString(r));
    if (r == OW_YES) DelayCommand(1.0, AcBackGate(oPC, oFrom, GetLocalString(OBJECT_SELF, "BACK_NAME"), GetLocalString(OBJECT_SELF, "BACK_DESC")));
}

// The desk's helper who sings (tag TG_Y_SINGER), or OBJECT_INVALID.
object AcSinger() { return GetObjectByTag("TG_Y_SINGER"); }
