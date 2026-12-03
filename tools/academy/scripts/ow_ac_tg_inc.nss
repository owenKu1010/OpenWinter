// Targets: each TG_x has a waypoint SP_x it comes back to and a blueprint ac_x.
void AcTargetMake(object oSpot)
{
    string sName = GetSubString(GetTag(oSpot), 3, 20);
    CreateObject(OBJECT_TYPE_CREATURE, "ac_" + GetStringLowerCase(sName), GetLocation(oSpot), FALSE, "TG_" + sName);
}

void AcTargetBack(object oSpot)
{
    string sTag = "TG_" + GetSubString(GetTag(oSpot), 3, 20);
    int n = 0;
    object o = GetObjectByTag(sTag, n);
    while (GetIsObjectValid(o))
    {
        AssignCommand(o, SetIsDestroyable(TRUE, FALSE, FALSE));
        DestroyObject(o);
        o = GetObjectByTag(sTag, ++n);
    }
    AssignCommand(GetModule(), DelayCommand(0.5, AcTargetMake(oSpot)));
}

// Every target of the area as it was.
void AcTargetsBack(object oArea)
{
    object o = GetFirstObjectInArea(oArea);
    while (GetIsObjectValid(o))
    {
        if (GetObjectType(o) == OBJECT_TYPE_WAYPOINT && GetStringLeft(GetTag(o), 3) == "SP_") AcTargetBack(o);
        o = GetNextObjectInArea(oArea);
    }
}

void AcFoesGone(object oArea)
{
    object o = GetFirstObjectInArea(oArea);
    while (GetIsObjectValid(o))
    {
        if (GetObjectType(o) == OBJECT_TYPE_CREATURE && GetStringLeft(GetTag(o), 3) == "FO_")
        {
            AssignCommand(o, SetIsDestroyable(TRUE, FALSE, FALSE));
            DestroyObject(o);
        }
        o = GetNextObjectInArea(oArea);
    }
}

// A foe at its waypoint, after the player.
void AcFoe(string sName, string sAt)
{
    object oPC = GetPCSpeaker();
    object oFoe = CreateObject(OBJECT_TYPE_CREATURE, "ac_" + GetStringLowerCase(sName), GetLocation(GetWaypointByTag(sAt)), FALSE, "FO_" + sName);
    WriteTimestampedLogEntry("VISUAL|note|academy|foe " + sName + (GetIsObjectValid(oFoe) ? "" : " missing"));
    AssignCommand(oFoe, ActionAttack(oPC));
}
