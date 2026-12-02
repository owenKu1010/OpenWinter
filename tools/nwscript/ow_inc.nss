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

// ---- Spells lying on an item (ApiLevel 8) ----
// A property a spell's script adds to an item remembers the spell, its caster level and who cast it.

// A number about the nSpell-th spell on oItem (from 0), or nDefault when the engine can't say: "Spell", "CasterLevel",
// "Remaining" (seconds, -1 permanent), "Properties". "Count" (how many spells) and "ItemCasterLevel" (the item's own)
// ignore nSpell.
int OW_ItemSpellInfo(object oItem, int nSpell, string sName, int nDefault = 0)
{
    NWNXPushObject(oItem);
    NWNXPushInt(nSpell);
    NWNXPushString(sName);
    NWNXCall("NWNX_OpenWinter", "ItemSpellInfo");
    int nStatus = NWNXPopInt();
    int nValue = NWNXPopInt();
    return nStatus == OW_YES ? nValue : nDefault;
}

// Who cast the nSpell-th spell on oItem: the name as it was then ("" when unknown or on an old engine).
string OW_ItemSpellCasterName(object oItem, int nSpell)
{
    NWNXPushObject(oItem);
    NWNXPushInt(nSpell);
    NWNXCall("NWNX_OpenWinter", "ItemSpellCaster");
    int nStatus = NWNXPopInt();
    if (nStatus != OW_YES) return "";
    string sName = NWNXPopString();
    NWNXPopObject();
    return sName;
}

// The caster of the nSpell-th spell on oItem, OBJECT_INVALID when gone, unknown or on an old engine.
object OW_ItemSpellCaster(object oItem, int nSpell)
{
    NWNXPushObject(oItem);
    NWNXPushInt(nSpell);
    NWNXCall("NWNX_OpenWinter", "ItemSpellCaster");
    int nStatus = NWNXPopInt();
    if (nStatus != OW_YES) return OBJECT_INVALID;
    NWNXPopString();
    return NWNXPopObject();
}

// Ends the nSpell-th spell on oItem, as dispelling it does: OW_YES, OW_NO (no such spell) or OW_OLD_ENGINE.
int OW_ItemSpellRemove(object oItem, int nSpell)
{
    NWNXPushObject(oItem);
    NWNXPushInt(nSpell);
    NWNXCall("NWNX_OpenWinter", "ItemSpellRemove");
    return NWNXPopInt();
}

// Whether a detection spell (detect magic, detect evil, detect undead...) cast by oCaster is stopped before it
// reaches oTarget: thick walls, doors and placeables marked OW_DETECT_BLOCK. Under the classic rules, plain line of
// sight. TRUE when stopped; on the old engine, the answer of LineOfSightObject. ApiLevel 8.
int OW_DetectBlocked(object oCaster, object oTarget)
{
    NWNXPushObject(oCaster);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "DetectBlocked");
    int nAnswer = NWNXPopInt();
    if (nAnswer == OW_OLD_ENGINE) return !LineOfSightObject(oCaster, oTarget);
    return nAnswer == OW_YES;
}

// The same between two points of oArea.
int OW_DetectBlockedAt(object oArea, vector vFrom, vector vTo)
{
    NWNXPushObject(oArea);
    NWNXPushVector(vFrom);
    NWNXPushVector(vTo);
    NWNXCall("NWNX_OpenWinter", "DetectBlockedAt");
    return NWNXPopInt() == OW_YES;
}

// The levels of nPrestigeClass that raised oCreature's nCasterClass by the player's choice (classes.2da
// ForkCastAdvance, tabletop rules); 0 when none or on the old engine. ApiLevel 8.
int OW_CastAdvance(object oCreature, int nPrestigeClass, int nCasterClass)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nPrestigeClass);
    NWNXPushInt(nCasterClass);
    NWNXCall("NWNX_OpenWinter", "CastAdvance");
    if (NWNXPopInt() != OW_YES) return 0;
    return NWNXPopInt();
}

// Spell turning (PHB 3.5): oCreature turns back nLevels spell levels of spells aimed at it alone (not touch spells,
// not areas), in place of any turning it had. sTag names the source; bOneSpell ends it with the first spell it takes;
// fSeconds 0.0 lasts until used up. 0 levels ends it. FALSE on the old engine. ApiLevel 8.
int OW_SpellTurning(object oCreature, int nLevels, int nCasterLevel, string sTag = "", int bOneSpell = FALSE, float fSeconds = 0.0)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nLevels);
    NWNXPushInt(nCasterLevel);
    NWNXPushString(sTag);
    NWNXPushInt(bOneSpell);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "SpellTurning");
    return NWNXPopInt() == OW_YES;
}

// The spell levels oCreature's spell turning still takes; 0 with none or on the old engine.
int OW_SpellTurningLeft(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "SpellTurningLeft");
    if (NWNXPopInt() != OW_YES) return 0;
    return NWNXPopInt();
}

// Ends oCreature's spell turning (only the one tagged sTag when given). TRUE when one ended.
int OW_SpellTurningEnd(object oCreature, string sTag = "")
{
    NWNXPushObject(oCreature);
    NWNXPushString(sTag);
    NWNXCall("NWNX_OpenWinter", "SpellTurningEnd");
    return NWNXPopInt() == OW_YES;
}

// A spell from elsewhere (Races of the Wild p.109 conduits, a familiar's touch spells): the next nUses spells oCaster
// casts come out of oEmitter (a creature or a placeable) instead: range, the line to the target, the projectile and
// cones and lines are the emitter's, and a touch spell is held by it until it hits (a creature) or is touched (an
// object). bEmitterSenses: the emitter must see the target, else the caster must. fSeconds 0.0: no time limit.
// Replaces any emitter oCaster had. Not saved. FALSE on the old engine. ApiLevel 8.
int OW_SpellEmitter(object oCaster, object oEmitter, int nUses = 1, float fSeconds = 0.0, int bEmitterSenses = TRUE, string sTag = "")
{
    NWNXPushObject(oCaster);
    NWNXPushObject(oEmitter);
    NWNXPushInt(nUses);
    NWNXPushFloat(fSeconds);
    NWNXPushInt(bEmitterSenses);
    NWNXPushString(sTag);
    NWNXCall("NWNX_OpenWinter", "SpellEmitter");
    return NWNXPopInt() == OW_YES;
}

// The object oCaster's spells come out of; OBJECT_INVALID with none or on the old engine.
object OW_SpellEmitterOf(object oCaster)
{
    NWNXPushObject(oCaster);
    NWNXCall("NWNX_OpenWinter", "SpellEmitterOf");
    if (NWNXPopInt() != OW_YES) return OBJECT_INVALID;
    NWNXPopInt();
    NWNXPopString();
    return NWNXPopObject();
}

// How many more spells oCaster's emitter carries; 0 with none.
int OW_SpellEmitterUses(object oCaster)
{
    NWNXPushObject(oCaster);
    NWNXCall("NWNX_OpenWinter", "SpellEmitterOf");
    if (NWNXPopInt() != OW_YES) return 0;
    int nUses = NWNXPopInt();
    NWNXPopString();
    NWNXPopObject();
    return nUses;
}

// Ends oCaster's emitter (only the one tagged sTag when given). TRUE when one ended.
int OW_SpellEmitterEnd(object oCaster, string sTag = "")
{
    NWNXPushObject(oCaster);
    NWNXPushString(sTag);
    NWNXCall("NWNX_OpenWinter", "SpellEmitterEnd");
    return NWNXPopInt() == OW_YES;
}

// The touch spell oHolder holds the charge of; -1 with none or on the old engine.
int OW_HeldCharge(object oHolder)
{
    NWNXPushObject(oHolder);
    NWNXCall("NWNX_OpenWinter", "HeldCharge");
    if (NWNXPopInt() != OW_YES) return -1;
    int nSpell = NWNXPopInt();
    NWNXPopString();
    NWNXPopObject();
    return nSpell;
}

// oHolder's held touch spell takes effect on oTarget; with OBJECT_INVALID the charge is lost. TRUE when done.
int OW_HeldChargeEnd(object oHolder, object oTarget = OBJECT_INVALID)
{
    NWNXPushObject(oHolder);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "HeldChargeEnd");
    return NWNXPopInt() == OW_YES;
}

// Seconds oCaster's long casting (fork_casttime.2da) still takes; 0 with none or on the old engine. ApiLevel 8.
int OW_LongCastLeft(object oCaster)
{
    NWNXPushObject(oCaster);
    NWNXCall("NWNX_OpenWinter", "LongCastLeft");
    if (NWNXPopInt() != OW_YES) return 0;
    return NWNXPopInt();
}

// Passes the rest of oCaster's long casting at once (the module's clock moves on). Only for a row with Skip, out of
// combat and with one player in the game, unless bForce. TRUE when the time was passed.
int OW_LongCastSkip(object oCaster, int bForce = FALSE)
{
    NWNXPushObject(oCaster);
    NWNXPushInt(bForce);
    NWNXCall("NWNX_OpenWinter", "LongCastSkip");
    return NWNXPopInt() == OW_YES;
}

// Stored spells (PHB 3.5 Contingency, the conjurer's contingent conjuration): what sets one off.
const int OW_CONTINGENCY_HP_BELOW = 1;       // hit points at or below nValue percent
const int OW_CONTINGENCY_MELEE_ATTACKED = 2;
const int OW_CONTINGENCY_SPELL_AIMED = 3;    // another's spell aimed at the creature
const int OW_CONTINGENCY_IN_COMBAT = 4;
const int OW_CONTINGENCY_DOWN = 5;           // knocked down, asleep or dying
const int OW_CONTINGENCY_GRAPPLED = 6;
const int OW_CONTINGENCY_CONTROLLED = 7;     // charmed, confused, frightened, dominated, paralysed, dazed, stunned
const int OW_CONTINGENCY_MANUAL = 8;         // only by OW_ContingencyFire

// Stores nSpell on oCreature under sTag (one per tag: the new one replaces the old): the engine lets it off at once,
// as oCreature's own, when nCondition comes true: no action, no slot. Call it once the spell has been paid for.
// fSeconds 0.0 keeps it until used. nCasterLevel and nDC 0: worked out as for a script cast. lTarget: where it goes;
// an invalid location is the creature itself. Saved with the creature. FALSE on the old engine. ApiLevel 8.
int OW_ContingencyStore(object oCreature, string sTag, int nSpell, int nCondition, int nValue = 0, float fSeconds = 0.0,
    int nCasterLevel = 0, int nDC = 0, int nMetaMagic = 0, int nClass = -1, int nSpellLevel = -1, object oArea = OBJECT_INVALID, vector vPoint = [0.0, 0.0, 0.0])
{
    NWNXPushObject(oCreature);
    NWNXPushString(sTag);
    NWNXPushInt(nSpell);
    NWNXPushInt(nCondition);
    NWNXPushInt(nValue);
    NWNXPushFloat(fSeconds);
    NWNXPushInt(nCasterLevel);
    NWNXPushInt(nDC);
    NWNXPushInt(nMetaMagic);
    NWNXPushInt(nClass);
    NWNXPushInt(nSpellLevel);
    NWNXPushObject(oArea);
    NWNXPushVector(vPoint);
    NWNXCall("NWNX_OpenWinter", "ContingencyStore");
    return NWNXPopInt() == OW_YES;
}

// About the spell stored on oCreature under sTag. sWhat: "Spell", "CasterLevel", "SaveDC", "MetaMagic", "Class",
// "SpellLevel", "Condition", "Value", "Left" (seconds; 0 no limit). -1 with none or on the old engine.
int OW_ContingencyInfo(object oCreature, string sTag, string sWhat = "Spell")
{
    NWNXPushObject(oCreature);
    NWNXPushString(sTag);
    NWNXPushString(sWhat);
    NWNXCall("NWNX_OpenWinter", "ContingencyInfo");
    if (NWNXPopInt() != OW_YES) return -1;
    return NWNXPopInt();
}

// Loses the spell stored on oCreature under sTag ("" every one). TRUE when one was lost.
int OW_ContingencyEnd(object oCreature, string sTag = "")
{
    NWNXPushObject(oCreature);
    NWNXPushString(sTag);
    NWNXCall("NWNX_OpenWinter", "ContingencyEnd");
    return NWNXPopInt() == OW_YES;
}

// Lets the spell stored on oCreature under sTag off now. TRUE when it went off.
int OW_ContingencyFire(object oCreature, string sTag)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sTag);
    NWNXCall("NWNX_OpenWinter", "ContingencyFire");
    return NWNXPopInt() == OW_YES;
}

// The fork's psionics (tabletop rules). nWhat: 0 power points left, 1 the most the creature can have, 2 those that
// need no manifesting class (race, feats, the OW_PSI_BONUS local). -1 for no creature.
int OW_PowerPointsOf(object oCreature, int nWhat = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nWhat);
    NWNXCall("NWNX_OpenWinter", "PowerPointsOf");
    if (NWNXPopInt() != OW_YES) return -1;
    return NWNXPopInt();
}

// Takes nPoints power points from oCreature. FALSE when it has too few: none are taken. A negative number gives
// spent points back.
int OW_PowerPointsSpend(object oCreature, int nPoints)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nPoints);
    NWNXCall("NWNX_OpenWinter", "PowerPointsSpend");
    return NWNXPopInt() == OW_YES;
}

const int OW_PSIONIC_FOCUS_ASK = 0;
const int OW_PSIONIC_FOCUS_EXPEND = 1;
const int OW_PSIONIC_FOCUS_GAIN = 2;       // no check
const int OW_PSIONIC_FOCUS_MEDITATE = 3;   // Concentration DC 20; the script takes the full-round action
const int OW_PSIONIC_FOCUS_LOSE = 4;

// Psionic focus (XPH p.37), the same under both rule sets. TRUE: focused / expended / gained / lost.
int OW_PsionicFocus(object oCreature, int nWhat = OW_PSIONIC_FOCUS_ASK)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nWhat);
    NWNXCall("NWNX_OpenWinter", "PsionicFocus");
    return NWNXPopInt() == OW_YES;
}

// A psionic creature: its race (racialtypes.2da ForkPsionic), the OW_PSIONIC local, a manifesting class or power points.
int OW_IsPsionic(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "IsPsionic");
    return NWNXPopInt() == OW_YES;
}

// What oCreature manifests the power nSpell with from now on (a Value of the table fork_powers.2da Choices names).
int OW_PowerChoose(object oCreature, int nSpell, int nValue)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nSpell);
    NWNXPushInt(nValue);
    NWNXCall("NWNX_OpenWinter", "PowerChoose");
    return NWNXPopInt() == OW_YES;
}

// Fields where magic or psionics fail (tabletop rules; under the classic rules nothing is inside one).
const int OW_NULLFIELD_NONE = 0;
const int OW_NULLFIELD_MAGIC = 1;      // Antimagic Field
const int OW_NULLFIELD_PSIONIC = 2;    // Null Psionics Field
const int OW_NULLFIELD_BOTH = 3;

// Makes oSource (a creature, placeable, area of effect, waypoint) the centre of a field of fFeet radius that moves
// with it; OW_NULLFIELD_NONE ends it. By default either kind stops both magic and psionics (XPH p.55).
void OW_NullField(object oSource, int nKind, float fFeet = 10.0)
{
    NWNXPushObject(oSource);
    NWNXPushInt(nKind);
    NWNXPushFloat(fFeet);
    NWNXCall("NWNX_OpenWinter", "NullField");
}

// TRUE when that kind (OW_NULLFIELD_MAGIC or OW_NULLFIELD_PSIONIC) fails where oCreature stands.
// The range in metres oCreature casts nSpell at, by caster level nCasterLevel (-1: its highest): a fork_spellrange
// row or, under the tabletop rules, close 25 ft + 5 per two levels, medium 100 + 10 per level, long 400 + 40 per level.
float OW_SpellRange(object oCreature, int nSpell, int nCasterLevel = -1)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nSpell);
    NWNXPushInt(nCasterLevel);
    NWNXCall("NWNX_OpenWinter", "SpellRange");
    return NWNXPopFloat();
}

int OW_InNullField(object oCreature, int nKind = OW_NULLFIELD_MAGIC)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nKind);
    NWNXCall("NWNX_OpenWinter", "InNullField");
    return NWNXPopInt() == OW_YES;
}

// Places a creature knows well enough to teleport to (kept on the creature, saved with it).
// nWhat: 0 count, 1 add, 2 remove, 3 pick, 4 the picked one. nPart: 0 the number, 1 the name, 2 the location.
void OW_Place_(object oCreature, int nWhat, int nIndex, string sName, location lAt)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nWhat);
    NWNXPushInt(nIndex);
    NWNXPushString(sName);
    NWNXPushLocation(lAt);
    NWNXCall("NWNX_OpenWinter", "Place");
}

int OW_PlaceNumber_(object oCreature, int nWhat, int nIndex, string sName, location lAt)
{
    OW_Place_(oCreature, nWhat, nIndex, sName, lAt);
    if (NWNXPopInt() != OW_YES) return -1;
    return NWNXPopInt();
}

// How many places oCreature knows.
int OW_PlaceCount(object oCreature) { return OW_PlaceNumber_(oCreature, 0, -1, "", GetLocation(oCreature)); }
// Notes lAt under sName ("": the area's name; a place of that name is replaced). Its index, or -1.
int OW_PlaceAdd(object oCreature, location lAt, string sName = "") { return OW_PlaceNumber_(oCreature, 1, -1, sName, lAt); }
// Forgets a place. TRUE when there was one.
int OW_PlaceRemove(object oCreature, int nIndex) { return OW_PlaceNumber_(oCreature, 2, nIndex, "", GetLocation(oCreature)) == 1; }
// Chooses the place a teleport goes to (what the place-pick request does for a player). TRUE when there is one.
int OW_PlacePick(object oCreature, int nIndex) { return OW_PlaceNumber_(oCreature, 3, nIndex, "", GetLocation(oCreature)) == 1; }
// The chosen place's index; -1 for none.
int OW_PlacePicked(object oCreature) { return OW_PlaceNumber_(oCreature, 4, -1, "", GetLocation(oCreature)); }

// A place's name ("" for none). nIndex -1: the chosen one.
string OW_PlaceName(object oCreature, int nIndex = -1)
{
    OW_Place_(oCreature, nIndex < 0 ? 4 : 0, nIndex, "", GetLocation(oCreature));
    if (NWNXPopInt() != OW_YES) return "";
    NWNXPopInt();
    return NWNXPopString();
}

// Where a place is; invalid for none or when its area isn't in this module. nIndex -1: the chosen one.
location OW_PlaceLocation(object oCreature, int nIndex = -1)
{
    OW_Place_(oCreature, nIndex < 0 ? 4 : 0, nIndex, "", GetLocation(oCreature));
    if (NWNXPopInt() != OW_YES) return GetLocation(OBJECT_INVALID);
    NWNXPopInt();
    NWNXPopString();
    return NWNXPopLocation();
}

// Keep a spell up by concentration (PnP rules only; returns FALSE under the classic rules, so the spell keeps its
// own duration there). The spell's effects and areas of effect carry sTag; sScript runs on oCreature each round
// (OW_CONC_ROUND = the round); the spell lingers nLinger rounds after concentration ends.
int OW_Concentrate(object oCreature, string sTag, int nSpell, int nSpellLevel = -1, string sScript = "", int nLinger = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sTag);
    NWNXPushInt(nSpell);
    NWNXPushInt(nSpellLevel);
    NWNXPushString(sScript);
    NWNXPushInt(nLinger);
    NWNXCall("NWNX_OpenWinter", "Concentrate");
    return NWNXPopInt();
}

// The tag of the spell oCreature keeps up by concentration, "" for none.
string OW_ConcentrationTag(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ConcentrationTag");
    return NWNXPopString();
}

// The spell oCreature keeps up by concentration, -1 for none.
int OW_ConcentrationSpell(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ConcentrationSpell");
    return NWNXPopInt();
}

// Stop keeping the spell up (its effects go after its lingering rounds).
int OW_EndConcentration(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "EndConcentration");
    return NWNXPopInt();
}

// oTaker keeps up what oFrom kept up (Take Over Concentration).
int OW_TakeOverConcentration(object oTaker, object oFrom)
{
    NWNXPushObject(oTaker);
    NWNXPushObject(oFrom);
    NWNXCall("NWNX_OpenWinter", "TakeOverConcentration");
    return NWNXPopInt();
}

// Effect tag: a healing spell (Cure_*, Heal, Mass_Heal, fork_healspells) landing on the object removes the effect.
const string OW_HEALABLE = "OW_HEALABLE";

// Remove the effects tagged sTag from oTarget (with their links); oCreator OBJECT_INVALID: whoever made them.
// Returns how many effects went.
int OW_RemoveTaggedEffects(object oTarget, string sTag, object oCreator = OBJECT_INVALID)
{
    NWNXPushObject(oTarget);
    NWNXPushString(sTag);
    NWNXPushObject(oCreator);
    NWNXCall("NWNX_OpenWinter", "RemoveTaggedEffects");
    return NWNXPopInt();
}

const int OW_SPELLCOMP_GOLD = 1;  // gold value of the costly material component
const int OW_SPELLCOMP_XP = 2;    // XP component

// A spell's costly material component (gold) or XP component, from fork_spellcomp; 0 for none.
int OW_SpellComponent(int nSpell, int nWhat = OW_SPELLCOMP_GOLD)
{
    NWNXPushInt(nSpell);
    NWNXPushInt(nWhat);
    NWNXCall("NWNX_OpenWinter", "SpellComponent");
    return NWNXPopInt();
}

const int OW_INTERFERE_SPELL = 1;       // spells and spell-like abilities (the engine checks these itself)
const int OW_INTERFERE_PERFORM = 2;     // performances (their scripts call OW_InterferenceCheck)
const int OW_INTERFERE_ALL = 0;         // every other creature
const int OW_INTERFERE_ENEMIES = 1;     // the owner's enemies
const int OW_INTERFERE_EVIL = 2;        // evil creatures

// Give oOwner an aura (PnP rules only) that makes others within fFeet pass a check to cast or perform: they roll
// nSkill against nDC (+ the spell level with bAddLevel; + oOwner's roll of nOpposedSkill unless it is -1). With bHearing
// only creatures that can hear are disturbed. Same tag replaces; fFeet 0 removes it ("" tag: all of them).
int OW_Interfere(object oOwner, string sTag, float fFeet, int nKinds = OW_INTERFERE_SPELL, int nWho = OW_INTERFERE_ALL,
    int nSkill = SKILL_CONCENTRATION, int nDC = 15, int bAddLevel = FALSE, int nOpposedSkill = -1, int bHearing = FALSE)
{
    NWNXPushObject(oOwner);
    NWNXPushString(sTag);
    NWNXPushFloat(fFeet);
    NWNXPushInt(nKinds);
    NWNXPushInt(nWho);
    NWNXPushInt(nSkill);
    NWNXPushInt(nDC);
    NWNXPushInt(bAddLevel);
    NWNXPushInt(nOpposedSkill);
    NWNXPushInt(bHearing);
    NWNXCall("NWNX_OpenWinter", "Interfere");
    return NWNXPopInt();
}

// TRUE when an aura near oCreature disrupts what it is doing (a performance script calls this with OW_INTERFERE_PERFORM).
int OW_InterferenceCheck(object oCreature, int nKind = OW_INTERFERE_PERFORM, int nSpell = -1, int nSpellLevel = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nKind);
    NWNXPushInt(nSpell);
    NWNXPushInt(nSpellLevel);
    NWNXCall("NWNX_OpenWinter", "InterferenceCheck");
    return NWNXPopInt();
}

// Targets the caster picks beyond the first (PnP rules only): scorching ray's rays, split ray, chain spell.
// A script names them before ordering the cast; OBJECT_INVALID clears what it named.
void OW_QueueCastTarget(object oCaster, object oTarget)
{
    NWNXPushObject(oCaster);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "QueueCastTarget");
}

// How many targets the cast's caster picked beyond the first; -1 when it named none (pick as before).
int OW_CastTargetCount(int nCast)
{
    NWNXPushInt(nCast);
    NWNXCall("NWNX_OpenWinter", "CastTargetCount");
    return NWNXPopInt();
}

// The target of the cast's n-th extra ray or secondary target (from 0): the picked one, else the first target when
// the list ran out, it is gone or dead, or it lies more than fFeet from the first target (0.0: no limit).
// OBJECT_INVALID when the caster named no list.
object OW_CastTarget(int nCast, int nIndex, float fFeet = 0.0)
{
    NWNXPushInt(nCast);
    NWNXPushInt(nIndex);
    NWNXPushFloat(fFeet);
    NWNXCall("NWNX_OpenWinter", "CastTarget");
    return NWNXPopObject();
}

// TRUE while the impact script runs of a spell that already passed the engine's own pre-cast checks (grappling,
// costly components, OW_ON_PRECAST; PnP rules only). PRC's X2PreSpellCastCode can skip those it would ask again.
// The module int OW_PRECAST_OFF = 1 turns the engine's checks off.
int OW_PreCastDone()
{
    int nSpell = GetLocalInt(OBJECT_SELF, "OW_PRECAST_DONE");
    return nSpell != 0 && nSpell == GetSpellId();
}

// Smiting Spell and the like: the creature's next spell that deals damage deals nAmount more to each target it hits
// (once per target, same damage type). Gone after nRounds (0: until used); nAmount 0 clears it.
void OW_NextSpellDamage(object oCreature, int nAmount, int nRounds = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nAmount);
    NWNXPushInt(nRounds);
    NWNXCall("NWNX_OpenWinter", "NextSpellDamage");
}

// The alignment that alignment detection sees on oTarget (masks, undetectable alignment; tabletop rules only).
// nAxis 0: ALIGNMENT_LAWFUL / _NEUTRAL / _CHAOTIC; 1: ALIGNMENT_GOOD / _NEUTRAL / _EVIL. -1: not a creature.
// Smite and the like keep using the true alignment. Ask OW_CanDivine first.
int OW_DetectAlignment(object oViewer, object oTarget, int nAxis)
{
    NWNXPushObject(oViewer);
    NWNXPushObject(oTarget);
    NWNXPushInt(nAxis);
    NWNXCall("NWNX_OpenWinter", "DetectAlignment");
    return NWNXPopInt();
}

// Whether a divination by oDiviner (caster level nCasterLevel, 0: its current spell's) works on oTarget: an area of
// effect (its creator's subtle magic), the spells oSpellCaster put on oTarget (e.g. GetEffectCreator), or with no
// oSpellCaster the creature itself (nondetection). Rolled once for each cast, target and spell caster.
int OW_CanDivine(object oDiviner, object oTarget, int nCasterLevel = 0, object oSpellCaster = OBJECT_INVALID)
{
    NWNXPushObject(oDiviner);
    NWNXPushObject(oTarget);
    NWNXPushInt(nCasterLevel);
    NWNXPushObject(oSpellCaster);
    NWNXCall("NWNX_OpenWinter", "CanDivine");
    return NWNXPopInt();
}

// Wild empathy (tabletop rules): d20 + druid/ranger/fork_wildempathy levels + Charisma on the attitude table, for an
// animal (a beast or magical beast of Intelligence 1-2 at -4). bRushed: a full-round action at -10 instead of a minute.
// Returns the new attitude (1 hostile, 2 unfriendly, 3 indifferent, 4 friendly, 5 helpful; also kept in the target's
// OW_ATTITUDE), 0 not possible, -1 already tried today.
int OW_WildEmpathy(object oUser, object oTarget, int bRushed = FALSE)
{
    NWNXPushObject(oUser);
    NWNXPushObject(oTarget);
    NWNXPushInt(bRushed);
    NWNXCall("NWNX_OpenWinter", "WildEmpathy");
    return NWNXPopInt();
}

// What an animal or plant tells oSpeaker (speak with animals / plants: OW_TALK_ANIMALS, OW_TALK_PLANTS or
// fork_naturetalk). nTopic 1 creatures nearby, 2 danger, 3 water, 4 traps. "" when oSpeaker can't talk with it.
string OW_NatureTalk(object oSpeaker, object oTarget, int nTopic)
{
    NWNXPushObject(oSpeaker);
    NWNXPushObject(oTarget);
    NWNXPushInt(nTopic);
    NWNXCall("NWNX_OpenWinter", "NatureTalk");
    return NWNXPopString();
}

// Songs (fork_song rows). Starts oSinger's song: 1 started, 0 no such song, -1 no uses left, -2 can't sing it
// (feat, song level, Perform ranks), -3 silenced, -4 deaf and failed (the use is spent), -5 already playing.
int OW_StartSong(object oSinger, int nSong)
{
    NWNXPushObject(oSinger);
    NWNXPushInt(nSong);
    NWNXCall("NWNX_OpenWinter", "StartSong");
    return NWNXPopInt();
}

// Stops oSinger's song (nSong -1: all). TRUE when one stopped.
int OW_StopSong(object oSinger, int nSong = -1)
{
    NWNXPushObject(oSinger);
    NWNXPushInt(nSong);
    NWNXCall("NWNX_OpenWinter", "StopSong");
    return NWNXPopInt();
}

// The refrain of a song oSinger plays (a swift action and one more use; the script runs with OW_SONG_EVENT 4).
// Same results as OW_StartSong.
int OW_SongRefrain(object oSinger, int nSong)
{
    NWNXPushObject(oSinger);
    NWNXPushInt(nSong);
    NWNXCall("NWNX_OpenWinter", "SongRefrain");
    return NWNXPopInt();
}

// The songs oSinger plays now, oldest first, as "row,row" ("" none).
string OW_SongList(object oSinger)
{
    NWNXPushObject(oSinger);
    NWNXCall("NWNX_OpenWinter", "SongList");
    return NWNXPopString();
}

// TRUE when oListener hears oSinger's song nSong (in range, the same area, neither silenced, not deaf).
int OW_SongHears(object oSinger, object oListener, int nSong)
{
    NWNXPushObject(oSinger);
    NWNXPushObject(oListener);
    NWNXPushInt(nSong);
    NWNXCall("NWNX_OpenWinter", "SongHears");
    return NWNXPopInt();
}

// The uses of sPool ("" = BARDIC) oSinger has left today.
int OW_SongUses(object oSinger, string sPool = "")
{
    NWNXPushObject(oSinger);
    NWNXPushString(sPool);
    NWNXCall("NWNX_OpenWinter", "SongUses");
    return NWNXPopInt();
}

// oSinger's song level in sPool ("" = BARDIC): the levels of its classes added up.
int OW_SongLevel(object oSinger, string sPool = "")
{
    NWNXPushObject(oSinger);
    NWNXPushString(sPool);
    NWNXCall("NWNX_OpenWinter", "SongLevel");
    return NWNXPopInt();
}

// The Book of Exalted Deeds' components of nSpell for oCaster (fork_component, PnP): 0 it may cast it,
// 1 it isn't the celestial the spell needs, 2 it breaks the spell's abstinence.
int OW_SpellRite(object oCaster, int nSpell)
{
    NWNXPushObject(oCaster);
    NWNXPushInt(nSpell);
    NWNXCall("NWNX_OpenWinter", "SpellRite");
    return NWNXPopInt();
}

// Whether oCreature counts as sKind ("ARCHON", "CELESTIAL", "ELADRIN", "GUARDINAL") for a spell's component.
int OW_CountsAsCelestial(object oCreature, string sKind)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sKind);
    NWNXCall("NWNX_OpenWinter", "CountsAsCelestial");
    return NWNXPopInt();
}

const int OW_WARD_ANY = 0;              // any alignment
const int OW_WARD_EVIL = 1;             // evil creatures
const int OW_WARD_NOT_GOOD = 2;         // creatures that aren't good
const int OW_WARD_GOOD = 3;             // good creatures
const int OW_WARD_NOT_EVIL = 4;         // creatures that aren't evil

// Give oOwner a circle of fFeet that some creatures can't enter of their own will: of nRace (-1 any), with fewer than
// nMaxHD hit dice (0 any), of nAlign, only summoned ones with bSummoned. Under PnP rules their steps into it don't happen;
// under both, one found newly inside (oOwner walked onto it, it was summoned there) fires OW_ON_WARD_INSIDE and runs
// sScript on it (GetLocalString OW_WARD_TAG, GetLocalObject OW_WARD_OWNER). Same tag replaces; fFeet 0 removes it.
int OW_Ward(object oOwner, string sTag, float fFeet, int nRace = -1, int nMaxHD = 0, int nAlign = OW_WARD_ANY,
    int bSummoned = FALSE, string sScript = "")
{
    NWNXPushObject(oOwner);
    NWNXPushString(sTag);
    NWNXPushFloat(fFeet);
    NWNXPushInt(nRace);
    NWNXPushInt(nMaxHD);
    NWNXPushInt(nAlign);
    NWNXPushInt(bSummoned);
    NWNXPushString(sScript);
    NWNXCall("NWNX_OpenWinter", "Ward");
    return NWNXPopInt();
}

// TRUE when oOwner's ward sTag keeps oCreature out.
int OW_WardBars(object oOwner, string sTag, object oCreature)
{
    NWNXPushObject(oOwner);
    NWNXPushString(sTag);
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "WardBars");
    return NWNXPopInt();
}

// Where the last spell or jump oCreature felt (OW_SENSE_SPELLS) was, as a compass word ("东", "西北" ...; "这" on top).
// Its OnUserDefined script (event OW_SENSE_EVENT, default 7310) reads GetLocalObject OW_SENSED_BY and
// GetLocalInt OW_SENSED_SPELL (-1 a jump).
string OW_SensedDirection(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "SensedDirection");
    return NWNXPopString();
}

// 3.5 conditions (PHB glossary). On an old engine these are the game's own effects without the engine's extras.
const string OW_CONDITION_FASCINATED = "FASCINATED";
const string OW_CONDITION_SICKENED = "SICKENED";

// Marks every effect of eEffect as the condition sKind (nDC, nSave: a fascination's new save against a potential
// threat; 0 none). On an old engine eEffect comes back as it was.
effect OW_MarkCondition(effect eEffect, string sKind, int nDC = 0, int nSave = SAVING_THROW_WILL)
{
    NWNXPushEffect(eEffect);
    NWNXPushString(sKind);
    NWNXPushInt(nDC);
    NWNXPushInt(nSave);
    NWNXCall("NWNX_OpenWinter", "MarkCondition");
    if (NWNXPopInt() != OW_YES) return eEffect;
    return NWNXPopEffect();
}

// Sickened: -2 on attack rolls, weapon damage, saving throws, skill checks and (PnP rules) ability checks.
effect OW_EffectSickened()
{
    effect e = EffectLinkEffects(EffectAttackDecrease(2), EffectDamageDecrease(2, DAMAGE_TYPE_BASE_WEAPON));
    e = EffectLinkEffects(e, EffectSavingThrowDecrease(SAVING_THROW_ALL, 2));
    e = EffectLinkEffects(e, EffectSkillDecrease(SKILL_ALL_SKILLS, 2));
    return OW_MarkCondition(e, OW_CONDITION_SICKENED);
}

// Fascinated: no actions (dazed), -4 Listen and Spot. PnP rules: being attacked, damaged, or the target of another
// hostile spell ends it; a hostile creature newly within 30 ft. gives a new nSave against nDC (0: none). The engine
// fires OW_ON_FASCINATION_END (REASON, BY) when it ends.
effect OW_EffectFascinated(int nDC = 0, int nSave = SAVING_THROW_WILL)
{
    effect e = EffectLinkEffects(EffectDazed(), EffectSkillDecrease(SKILL_LISTEN, 4));
    e = EffectLinkEffects(e, EffectSkillDecrease(SKILL_SPOT, 4));
    return OW_MarkCondition(e, OW_CONDITION_FASCINATED, nDC, nSave);
}

// Whether oCreature has the condition sKind: OW_YES, OW_NO, OW_OLD_ENGINE.
int OW_HasCondition(object oCreature, string sKind)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sKind);
    NWNXCall("NWNX_OpenWinter", "HasCondition");
    return NWNXPopInt();
}

// Ends the condition sKind on oCreature (an ally shaking a fascinated one free: oBy); OW_YES when it had one.
int OW_EndCondition(object oCreature, string sKind, object oBy = OBJECT_INVALID)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sKind);
    NWNXPushObject(oBy);
    NWNXCall("NWNX_OpenWinter", "EndCondition");
    return NWNXPopInt();
}

// ---- The eye tyrant's eyes (docs/FORK_API.md: Eye rays, spell stalks and the central eye) ----

const int OW_EYE_DONE = 1;          // the ray's spell took effect; the central eye is as asked
const int OW_EYE_MISSED = 2;        // the ray's ranged touch attack missed (the eye is used for the round)
const int OW_EYE_NONE = 0;          // no such ray, target or eye
const int OW_EYE_IS_STALK = -1;     // the eye was given up (a spell stalk; the central eye of a beholder mage)
const int OW_EYE_USED = -2;         // already used this round
const int OW_EYE_ARC_FULL = -3;     // three eyes already bear in that direction this round
const int OW_EYE_SUPPRESSED = -4;   // magic does not work at the creature or at the target
const int OW_EYE_RANGE = -5;        // the target is too far
const int OW_EYE_CANNOT = -6;       // the creature can't act now
const int OW_EYE_OWED = -7;         // it must give up eyes for its spell levels first (OW_GetStalksOwed)
const int OW_EYE_SKIPPED = -8;      // a script skipped OW_ON_EYE_RAY

// Fires eye nRay (0-9, fork_eyeray.2da) of oCreature at oTarget: a free action, each eye once a round, three eyes to
// a quarter. Returns OW_EYE_*.
int OW_EyeRay(object oCreature, int nRay, object oTarget)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nRay);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "EyeRay");
    return NWNXPopInt();
}

// OW_EYE_DONE when eye nRay can fire this round, else OW_EYE_NONE, OW_EYE_IS_STALK, OW_EYE_USED or OW_EYE_OWED.
int OW_GetEyeRayState(object oCreature, int nRay)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nRay);
    NWNXCall("NWNX_OpenWinter", "EyeRayState");
    return NWNXPopInt();
}

// How many eyes (rays and spell stalks) of oCreature bore on a quarter this round: 0 front, 1 left, 2 back, 3 right.
int OW_GetEyeArcUsed(object oCreature, int nArc)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nArc);
    NWNXCall("NWNX_OpenWinter", "EyeArcUsed");
    return NWNXPopInt();
}

// Makes eye nRay of oCreature a spell stalk (its ray is lost), or gives the ray back. Saved with the creature.
int OW_SetStalk(object oCreature, int nRay, int bStalk = TRUE)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nRay);
    NWNXPushInt(bStalk);
    NWNXCall("NWNX_OpenWinter", "Stalk");
    return NWNXPopInt() == 1;
}

// TRUE when eye nRay of oCreature is a spell stalk.
int OW_GetIsStalk(object oCreature, int nRay)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nRay);
    NWNXCall("NWNX_OpenWinter", "IsStalk");
    return NWNXPopInt() == 1;
}

// How many of oCreature's eyes are spell stalks.
int OW_GetStalkCount(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "StalkCount");
    return NWNXPopInt();
}

// How many eyes oCreature has yet to give up: one for each spell level its stalk-casting classes cast.
int OW_GetStalksOwed(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "StalksOwed");
    return NWNXPopInt();
}

// TRUE when oCreature sang a spell through a stalk this round: it can't bite or speak in it.
int OW_GetStalkSang(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "StalkSang");
    return NWNXPopInt() == 1;
}

// Opens (TRUE) or shuts (FALSE) oCreature's central eye, or changes it (-1): its antimagic cone, once a round as a
// free action. Returns OW_EYE_DONE, OW_EYE_NONE, OW_EYE_IS_STALK, OW_EYE_USED or OW_EYE_CANNOT.
int OW_CentralEye(object oCreature, int bOpen = -1)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(bOpen);
    NWNXCall("NWNX_OpenWinter", "CentralEye");
    return NWNXPopInt();
}

// TRUE when oCreature's antimagic cone is on.
int OW_GetCentralEyeOpen(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "EyeOpen");
    return NWNXPopInt() == 1;
}

// Makes oSource throw a cone of nKind (OW_NULLFIELD_*) before it, fFeet long, turning as it turns;
// OW_NULLFIELD_NONE ends it. Works under both rule sets.
void OW_NullCone(object oSource, int nKind, float fFeet = 150.0)
{
    NWNXPushObject(oSource);
    NWNXPushInt(nKind);
    NWNXPushFloat(fFeet);
    NWNXCall("NWNX_OpenWinter", "NullCone");
}

// The Strength of oCreature's arcane hands (its levels in classes with classes.2da ForkArcaneHands), 0 without them.
int OW_GetHandStrength(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "HandStrength");
    return NWNXPopInt();
}

// TRUE when oCreature's arcane hands can hold and use oItem (fork_handitem.2da: wands, staffs, rods and such).
int OW_GetHandsMayUse(object oCreature, object oItem)
{
    NWNXPushObject(oCreature);
    NWNXPushObject(oItem);
    NWNXCall("NWNX_OpenWinter", "HandsMayUse");
    return NWNXPopInt() == 1;
}

// oCreature drinks the spell its spell resistance stopped (fork_absorb_sr.2da): a full-round action. Returns the hit
// points healed, -1 when it isn't glowing, -2 when it has no full-round action left.
int OW_AbsorbSpell(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "AbsorbSpell");
    return NWNXPopInt();
}

// What nSpell's costly components cost a caster of nClass: the XP (bXP TRUE) or the gold. A class with classes.2da
// ForkCompToXP pays no gold and more XP.
int OW_GetComponentCost(int nSpell, int nClass = -1, int bXP = FALSE)
{
    NWNXPushInt(nSpell);
    NWNXPushInt(nClass);
    NWNXPushInt(bXP);
    NWNXCall("NWNX_OpenWinter", "ComponentCost");
    return NWNXPopInt();
}

// ---- Grafts (fork_graft.2da, fork_grafttype.2da, fork_graftpool.2da) ---------------------------------------------
const int OW_GRAFT_OK = 1;
const int OW_GRAFT_NONE = 0;            // no such graft or creature
const int OW_GRAFT_UNKNOWN_KIND = -1;   // the maker doesn't know that kind of graft
const int OW_GRAFT_MAKER_RACE = -2;     // the kind is for makers of another race
const int OW_GRAFT_BEARER_RACE = -3;    // the graft is for bodies of another race
const int OW_GRAFT_SLOT_TAKEN = -4;     // that place of the body has a graft already
const int OW_GRAFT_LIMIT = -5;          // the body carries all the grafts of that kind it can
const int OW_GRAFT_OTHER_KIND = -6;     // the body carries a kind that suffers no other
const int OW_GRAFT_NO_GOLD = -7;
const int OW_GRAFT_NO_XP = -8;
const int OW_GRAFT_BUSY = -9;           // the maker has work under way
const int OW_GRAFT_TOO_FAR = -10;
const int OW_GRAFT_HAS_IT = -11;
const int OW_GRAFT_NOT_WORN = -12;
const int OW_GRAFT_NO_SPELL = -13;      // a spell the making asks is not ready (OW_GetGraftMissingSpell)
const int OW_GRAFT_TOO_SOON = -14;      // today's sitting is done: the next one a day after it started
const int OW_GRAFT_FIGHTING = -15;
const int OW_GRAFT_NO_PLACE = -16;      // the kind asks a fitted place: an area with the int local OW_GRAFT_LAB
const int OW_GRAFT_EVENT_IN = 1;        // OW_ON_GRAFT's EVENT
const int OW_GRAFT_EVENT_OUT = 2;
const int OW_GRAFT_EVENT_BROKEN = 3;    // on the maker: the sitting was broken, its hours are lost
const int OW_GRAFT_EVENT_DIED = 4;      // on the maker: the unfinished graft died, the work is lost

// The fork_graft.2da row with that Label, -1 for none.
int OW_GraftByLabel(string sLabel)
{
    NWNXPushString(sLabel);
    NWNXCall("NWNX_OpenWinter", "GraftByLabel");
    return NWNXPopInt();
}

// TRUE when oCreature carries the graft.
int OW_GetHasGraft(object oCreature, int nGraft)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nGraft);
    NWNXCall("NWNX_OpenWinter", "HasGraft");
    return NWNXPopInt() == 1;
}

// How many grafts oCreature carries; OW_GetGraftAt gives each row (from 0), -1 past the end.
int OW_GetGraftCount(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "GraftCount");
    return NWNXPopInt();
}

int OW_GetGraftAt(object oCreature, int nIndex)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nIndex);
    NWNXCall("NWNX_OpenWinter", "GraftAt");
    return NWNXPopInt();
}

// The graft in that place of oCreature's body (the Slot column's word), -1 for none.
int OW_GetGraftInSlot(object oCreature, string sSlot)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sSlot);
    NWNXCall("NWNX_OpenWinter", "GraftInSlot");
    return NWNXPopInt();
}

// OW_GRAFT_OK when oCreature's body can take the graft, else why not (an OW_GRAFT_* code).
int OW_GetGraftFits(object oCreature, int nGraft)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nGraft);
    NWNXCall("NWNX_OpenWinter", "GraftFits");
    return NWNXPopInt();
}

// Sets the graft into oCreature at once, nothing paid. bForce: whatever the place, the limit and the race say.
int OW_GraftInstall(object oCreature, int nGraft, int bForce = FALSE)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nGraft);
    NWNXPushInt(bForce);
    NWNXCall("NWNX_OpenWinter", "GraftInstall");
    return NWNXPopInt();
}

// Takes the graft out of oCreature at once: its feats and the hit points it cost come back.
int OW_GraftRemove(object oCreature, int nGraft)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nGraft);
    NWNXCall("NWNX_OpenWinter", "GraftRemove");
    return NWNXPopInt();
}

// What making the graft costs oMaker: nWhat 0 the gold, 1 the XP in all, 2 the part of it the graft pool pays,
// 3 the game hours of work.
int OW_GetGraftCost(object oMaker, object oBearer, int nGraft, int nWhat = 0)
{
    NWNXPushObject(oMaker);
    NWNXPushObject(oBearer);
    NWNXPushInt(nGraft);
    NWNXPushInt(nWhat);
    NWNXCall("NWNX_OpenWinter", "GraftCost");
    return NWNXPopInt();
}

// oMaker starts the graft on oBearer (itself or one within 3 m): half the price in gold and the XP are paid now, and
// the graft goes in when the time has passed. bAskOnly: only says whether it could. OW_GRAFT_OK or the reason.
int OW_GraftBegin(object oMaker, object oBearer, int nGraft, int bAskOnly = FALSE)
{
    NWNXPushObject(oMaker);
    NWNXPushObject(oBearer);
    NWNXPushInt(nGraft);
    NWNXPushInt(bAskOnly);
    NWNXCall("NWNX_OpenWinter", "GraftBegin");
    return NWNXPopInt();
}

// oSurgeon, who knows the graft's kind, starts taking it out of oBearer: eight hours.
int OW_GraftBeginRemoval(object oSurgeon, object oBearer, int nGraft)
{
    NWNXPushObject(oSurgeon);
    NWNXPushObject(oBearer);
    NWNXPushInt(nGraft);
    NWNXCall("NWNX_OpenWinter", "GraftBeginRemoval");
    return NWNXPopInt();
}

// oMaker's graft work: the game hours left, 0 for none or just finished, -1 when the time is up but the body isn't
// at hand. Ask it after a load: the work is saved, its timer is not.
int OW_GraftWork(object oMaker)
{
    NWNXPushObject(oMaker);
    NWNXCall("NWNX_OpenWinter", "GraftWork");
    return NWNXPopInt();
}

// The graft oMaker is at work on, -1 when idle.
int OW_GetGraftJob(object oMaker)
{
    NWNXPushObject(oMaker);
    NWNXCall("NWNX_OpenWinter", "GraftJob");
    return NWNXPopInt();
}

// Passes the rest of oMaker's graft work at once (the module's clock moves on). Out of combat and alone in the game,
// unless bForce. TRUE when the work ended.
int OW_GraftSkip(object oMaker, int bForce = FALSE)
{
    NWNXPushObject(oMaker);
    NWNXPushInt(bForce);
    NWNXCall("NWNX_OpenWinter", "GraftSkip");
    return NWNXPopInt() == 1;
}

// Drops oMaker's graft work; what was paid is lost. TRUE when there was some.
int OW_GraftCancel(object oMaker)
{
    NWNXPushObject(oMaker);
    NWNXCall("NWNX_OpenWinter", "GraftCancel");
    return NWNXPopInt() == 1;
}

// The XP left in oMaker's graft pool (fork_graftpool.2da); it fills again whenever the levels that give it change.
int OW_GetGraftPool(object oMaker)
{
    NWNXPushObject(oMaker);
    NWNXCall("NWNX_OpenWinter", "GraftPool");
    return NWNXPopInt();
}

// Sits oMaker down to the work it has under way (OW_GraftBegin starts the first sitting itself): eight game hours
// (one for a fast maker) as an action in its queue; another order, a fight or the body walking off breaks it and
// the hours are lost. OW_GRAFT_OK or the reason.
int OW_GraftResume(object oMaker)
{
    NWNXPushObject(oMaker);
    NWNXCall("NWNX_OpenWinter", "GraftResume");
    return NWNXPopInt();
}

// TRUE while oMaker is in a sitting.
int OW_GetGraftWorking(object oMaker)
{
    NWNXPushObject(oMaker);
    NWNXCall("NWNX_OpenWinter", "GraftWorking");
    return NWNXPopInt() == 1;
}

// TRUE when oCreature's body is one the graft is meant for (else, with a kind that has WitherDays, it goes in and drops off).
int OW_GetGraftSuits(object oCreature, int nGraft)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nGraft);
    NWNXCall("NWNX_OpenWinter", "GraftSuits");
    return NWNXPopInt() == 1;
}

// The worn graft drops off after nHours game hours (0: it stays after all). TRUE when it is worn.
int OW_GraftWither(object oCreature, int nGraft, int nHours)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nGraft);
    NWNXPushInt(nHours);
    NWNXCall("NWNX_OpenWinter", "GraftWither");
    return NWNXPopInt() == 1;
}

// Game hours before the worn graft drops off; 0: it isn't withering.
int OW_GetGraftWitherLeft(object oCreature, int nGraft)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nGraft);
    NWNXCall("NWNX_OpenWinter", "GraftWitherLeft");
    return NWNXPopInt();
}

// Game hours oSurgeon's spare of the graft (one it took out safely) is still good; 0: none.
int OW_GetGraftSpare(object oSurgeon, int nGraft)
{
    NWNXPushObject(oSurgeon);
    NWNXPushInt(nGraft);
    NWNXCall("NWNX_OpenWinter", "GraftSpare");
    return NWNXPopInt();
}

// Gives oCreature a spare of the graft good for nHours game hours (0: takes it away).
void OW_GraftGiveSpare(object oCreature, int nGraft, int nHours)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nGraft);
    NWNXPushInt(nHours);
    NWNXCall("NWNX_OpenWinter", "GraftGiveSpare");
}

// The first spell the graft's making asks that oMaker has not ready; -1: all are.
int OW_GetGraftMissingSpell(object oMaker, int nGraft)
{
    NWNXPushObject(oMaker);
    NWNXPushInt(nGraft);
    NWNXCall("NWNX_OpenWinter", "GraftMissingSpell");
    return NWNXPopInt();
}
