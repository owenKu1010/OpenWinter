// Helpers for the academy's conversation scripts. The player is GetPCSpeaker().
void AcSay(string sText)
{
    SendMessageToPC(GetPCSpeaker(), sText);
    WriteTimestampedLogEntry("VISUAL|note|academy|" + sText);
}

// Raises the experience to nXP at least; never lowers it.
void AcXP(int nXP)
{
    object oPC = GetPCSpeaker();
    if (GetXP(oPC) < nXP) SetXP(oPC, nXP);
    AcSay("XP " + IntToString(GetXP(oPC)));
}

void AcGold(int nGold)
{
    GiveGoldToCreature(GetPCSpeaker(), nGold);
    AcSay("gold " + IntToString(GetGold(GetPCSpeaker())));
}

void AcGive(string sResRef, int nCount = 1)
{
    object oItem = CreateItemOnObject(sResRef, GetPCSpeaker(), nCount);
    if (!GetIsObjectValid(oItem)) AcSay("no such item " + sResRef);
}

// Heals fully and ends the effects that are not permanent.
void AcHeal()
{
    object oPC = GetPCSpeaker();
    ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectHeal(GetMaxHitPoints(oPC)), oPC);
}

void AcClear()
{
    object oPC = GetPCSpeaker();
    effect e = GetFirstEffect(oPC);
    while (GetIsEffectValid(e))
    {
        if (GetEffectDurationType(e) != DURATION_TYPE_PERMANENT) RemoveEffect(oPC, e);
        e = GetNextEffect(oPC);
    }
}

void AcJump(string sTag)
{
    object oTo = GetWaypointByTag(sTag);
    if (GetIsObjectValid(oTo)) AssignCommand(GetPCSpeaker(), JumpToObject(oTo));
}

// The base ability score the trainer is asked to change: chosen first, then moved step by step.
void AcAbilityShow()
{
    object oPC = GetPCSpeaker();
    SetCustomToken(9012, IntToString(GetAbilityScore(oPC, GetLocalInt(oPC, "AC_ABILITY"), TRUE)));
}

void AcAbility(int nAbility)
{
    SetLocalInt(GetPCSpeaker(), "AC_ABILITY", nAbility);
    AcAbilityShow();
}

void AcAbilityBy(int nBy)
{
    object oPC = GetPCSpeaker();
    int nAbility = GetLocalInt(oPC, "AC_ABILITY");
    NWNXPushInt(nBy);
    NWNXPushInt(nAbility);
    NWNXPushObject(oPC);
    NWNXCall("NWNX_Creature", "ModifyRawAbilityScore");
    AcAbilityShow();
    AcSay("ability " + IntToString(nAbility) + " " + IntToString(GetAbilityScore(oPC, nAbility, TRUE)));
}
