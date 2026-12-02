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

// How long a bonus lasts (OW_Grant).
const string OW_LASTS_SESSION = "Session";  // until the character leaves; a saved game keeps it. Give it again on entering
const string OW_LASTS_REST = "Rest";        // until it rests, too
const string OW_LASTS_KEEP = "Keep";        // stored with the character

// Gives oCreature a standing bonus (a penalty when negative). The same source giving to the same thing again replaces
// what it gave, so a script may run any number of times; 0 takes it back. Stacks as in D&D 3.5 by type.
//   sTo:   "Str" ... "Cha", "Fortitude", "Reflex", "Will", "AllSaves", "Skill:<skills.2da row>", "AllSkills"
//   sLasts: one of the above, and conditions: OW_LASTS_SESSION + ";Feat:3235;Class:87:5" counts only while the creature
//          has the feat and 5 levels of the class (";Class:87": any), whether or not a script takes the bonus back
//   sType: "enhancement", "competence", "luck", "dodge", "untyped" ... (docs/FORK_API.md)
// OW_YES, OW_NO (classic rules, or not a creature), OW_OLD_ENGINE, or below 0 for a bad argument. On anything but
// OW_YES the creature has no such bonus: give it the old way, and take the old way's away on OW_YES.
int OW_Grant(object oCreature, string sSource, string sTo, string sType, int nValue, string sLasts = OW_LASTS_SESSION);

// Takes back everything a source gave, or with "name/" every source that begins so. OW_YES, OW_NO (nothing there).
int OW_Revoke(object oCreature, string sSource);

// What the granted bonuses to one thing come to, or nDefault when the engine can't say.
int OW_Granted(object oCreature, string sTo, int nDefault = 0);

// A combat maneuver by the 3.5 rules, at once: sAction "trip", "disarm", "bullrush", "overrun", "grapple", "sunder",
// "sundershield"; nBonus is added to the maneuver's check. sOptions, separated by semicolons:
//   "no-aoo" draws no attack of opportunity; "no-touch" (or "hit") needs no touch attack; "no-counter" nothing is tried
//   in return when it fails; "follow" a bull rusher goes along (and so may push farther than 5 feet);
//   "not-grappled" a grapple held with one limb: -20 on its checks, and the holder isn't grappled itself
// OW_OLD_ENGINE (0): do it the old way (classic rules, or the module keeps PRC's maneuvers). OW_YES done, OW_NO failed,
// below 0 it couldn't be tried: -1 no such action, -2 not creatures, -3 not possible now, -4 no such option.
int OW_CombatManeuver(string sAction, object oAttacker, object oTarget, int nBonus = 0, string sOptions = "");

// Every enemy threatening oTarget takes its attack of opportunity at it (tabletop rules: Otto's irresistible dance...).
// Returns how many do; 0 none (or the old engine), -1 classic rules (nothing happens), -2 not a creature.
int OW_ProvokeAoO(object oTarget);

// The levels that count for nFeat (fork_featlevel.2da rows with Level 1: those classes' levels added up), for a smite's
// damage and the like. 0 when none is listed, or the old engine.
int OW_FeatLevel(object oCreature, int nFeat);

// 0 the old engine's grapple is in use (ask it), 1 in no grapple, 2 grappling, 3 holding someone pinned, 4 pinned.
const int OW_GRAPPLE_NONE = 1;
const int OW_GRAPPLE_GRAPPLING = 2;
const int OW_GRAPPLE_PINNING = 3;
const int OW_GRAPPLE_PINNED = 4;
int OW_GrappleState(object oCreature);

// Whom oCreature grapples with, from nNth 0 (the one that pins it, or that it pins, first); OBJECT_INVALID past the last.
object OW_GrapplePartner(object oCreature, int nNth = 0);

// The number of the spell that is taking effect, to ask about with OW_CastInfo and OW_CastDC, later too: in a delayed
// command GetCasterLevel and GetSpellSaveDC may answer for another spell cast since. Take it at the start of the impact
// script into a variable and pass that on: DelayCommand works its arguments out when the delay is over, and in a delayed
// command the answer is -1. In the scripts of an area of effect it is the spell that made it, at any time.
//   int nCast = OW_CurrentCast();  DelayCommand(6.0, Burn(oTarget, nCast));    // not Burn(oTarget, OW_CurrentCast())
// -1 no spell, OW_OLD_ENGINE (0).
int OW_CurrentCast();

// A number about a cast, or nDefault when the engine can't say (old engine, no such cast or too long ago, unknown name):
// "CasterLevel", "SpellLevel", "Class", "MetaMagic", "BaseDC", "FromItem" ... (docs/FORK_API.md).
//   int nLevel = OW_CastInfo(nCast, "CasterLevel", GetCasterLevel(OBJECT_SELF));
int OW_CastInfo(int nCast, string sName, int nDefault = 0);

// The save DC of a cast for oTarget, or nDefault when the engine can't say: OW_CastDC(nCast, oTarget, GetSpellSaveDC()).
int OW_CastDC(int nCast, object oTarget, int nDefault = 0);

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

int OW_Grant(object oCreature, string sSource, string sTo, string sType, int nValue, string sLasts = OW_LASTS_SESSION)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sSource);
    NWNXPushString(sTo);
    NWNXPushString(sType);
    NWNXPushInt(nValue);
    NWNXPushString(sLasts);
    NWNXCall("NWNX_OpenWinter", "Grant");
    return NWNXPopInt();
}

int OW_Revoke(object oCreature, string sSource)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sSource);
    NWNXCall("NWNX_OpenWinter", "Revoke");
    return NWNXPopInt();
}

int OW_Granted(object oCreature, string sTo, int nDefault = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sTo);
    NWNXCall("NWNX_OpenWinter", "Granted");
    int nStatus = NWNXPopInt();
    int nValue = NWNXPopInt();
    return nStatus == OW_YES ? nValue : nDefault;
}

int OW_CurrentCast()
{
    NWNXCall("NWNX_OpenWinter", "CurrentCast");
    return NWNXPopInt();
}

int OW_CastInfo(int nCast, string sName, int nDefault = 0)
{
    NWNXPushInt(nCast);
    NWNXPushString(sName);
    NWNXCall("NWNX_OpenWinter", "CastInfo");
    int nStatus = NWNXPopInt();
    int nValue = NWNXPopInt();
    return nStatus == OW_YES ? nValue : nDefault;
}

int OW_CastDC(int nCast, object oTarget, int nDefault = 0)
{
    NWNXPushInt(nCast);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "CastDC");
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


int OW_CombatManeuver(string sAction, object oAttacker, object oTarget, int nBonus = 0, string sOptions = "")
{
    NWNXPushString(sAction);
    NWNXPushObject(oAttacker);
    NWNXPushObject(oTarget);
    NWNXPushInt(nBonus);
    NWNXPushString(sOptions);
    NWNXCall("NWNX_OpenWinter", "CombatManeuver");
    return NWNXPopInt();
}

int OW_ProvokeAoO(object oTarget)
{
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "ProvokeAoO");
    return NWNXPopInt();
}

int OW_FeatLevel(object oCreature, int nFeat)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nFeat);
    NWNXCall("NWNX_OpenWinter", "FeatLevel");
    return NWNXPopInt();
}

int OW_GrappleState(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "GrappleState");
    return NWNXPopInt();
}

object OW_GrapplePartner(object oCreature, int nNth = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nNth);
    NWNXCall("NWNX_OpenWinter", "GrapplePartner");
    return NWNXPopObject();
}
