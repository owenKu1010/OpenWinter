// ow_inc: OpenWinter's own script functions (see docs/FORK_API.md).
//
// On an engine without a function (the original game, an older OpenWinter) the call returns the "old engine" value
// given below and nothing else happens. An older OpenWinter writes one line about it to its log.

// Answers of functions that say yes or no.
const int OW_OLD_ENGINE = 0;    // the engine doesn't have the function
const int OW_YES = 1;
const int OW_NO = 2;

// The level of OpenWinter's script interface; 0 on an engine without it.
int OW_ApiLevel();

// Whether the engine has a function: "HearsVoice" (one of OpenWinter's own) or "NWNX_Creature.SetBaseAC".
// OW_YES, OW_NO, or OW_OLD_ENGINE (can't tell: an engine from before this function).
int OW_Supports(string sFunction);

// TRUE when the module variable OW_RULES_CLASSIC asks for the original game's rules, FALSE for the tabletop rules.
// Only reads the variable: on the original game it says nothing about the engine.
int OW_IsClassic();

// A number about a creature, or nDefault when the engine can't say (an old engine, or a name it doesn't know).
// The names are in docs/FORK_API.md: "BaseWill", "Darkvision" (feet, -1 = any distance), "FlyHeight" ...
int OW_CreatureInfo(object oCreature, string sName, int nDefault = 0);

// Whether a rule is on (1) or off (0), or nDefault when the engine can't say: "Classic", "TurnActions", "PowerAttack" ...
int OW_Rule(string sName, int nDefault = 0);

// Whether oListener hears oSource's voice: OW_YES, OW_NO or OW_OLD_ENGINE.
int OW_HearsVoice(object oListener, object oSource);

// Flies oCreature to lTarget (same area) in an arc. Returns the flight time in seconds; 0.0 when refused or on an old
// engine: move the creature yourself then.
float OW_JumpArc(object oCreature, location lTarget);

int OW_ApiLevel()
{
    NWNXCall("NWNX_OpenWinter", "ApiLevel");
    return NWNXPopInt();
}

int OW_Supports(string sFunction)
{
    NWNXPushString(sFunction);
    NWNXCall("NWNX_OpenWinter", "Supports");
    return NWNXPopInt();
}

int OW_IsClassic()
{
    return GetLocalInt(GetModule(), "OW_RULES_CLASSIC") != 0;
}

int OW_CreatureInfo(object oCreature, string sName, int nDefault = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sName);
    NWNXCall("NWNX_OpenWinter", "CreatureInfo");
    int nStatus = NWNXPopInt();
    int nValue = NWNXPopInt();
    return nStatus == OW_YES ? nValue : nDefault;
}

int OW_Rule(string sName, int nDefault = 0)
{
    NWNXPushString(sName);
    NWNXCall("NWNX_OpenWinter", "Rule");
    int nStatus = NWNXPopInt();
    int nValue = NWNXPopInt();
    return nStatus == OW_YES ? nValue : nDefault;
}

int OW_HearsVoice(object oListener, object oSource)
{
    NWNXPushObject(oSource);
    NWNXPushObject(oListener);
    NWNXCall("NWNX_OpenWinter", "HearsVoice");
    return NWNXPopInt();
}

float OW_JumpArc(object oCreature, location lTarget)
{
    NWNXPushLocation(lTarget);
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "JumpArc");
    return NWNXPopFloat();
}
