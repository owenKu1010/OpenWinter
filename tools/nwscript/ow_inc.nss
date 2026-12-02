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

// --- Planes (ApiLevel 6) ---
const int OW_PLANE_PRECISE = 1;         // arrive at the entry exactly (no scatter)
const int OW_PLANE_WITH_PLAYERS = 2;    // the other players near the leader go too
const int OW_PLANE_IGNORE_ANCHOR = 4;   // a dimensional anchor doesn't hold

// The plane oArea (or the area of anything in one) lies on: "material" when it says nothing. An old engine reads the
// area's OW_PLANE itself.
string OW_AreaPlane(object oArea);

// A trait of the plane oAreaOrCreature is on, or nDefault where the engine can't say (the numbers are the plane
// system's, docs/FORK_API.md).
int OW_PlaneTrait(object oAreaOrCreature, int nTrait, int nDefault = 0);
int OW_PlaneTraitOf(string sPlane, int nTrait, int nDefault = 0);

// The plane a creature is native to ("material" unless told otherwise), and telling it. OW_YES, OW_NO, OW_OLD_ENGINE.
string OW_HomePlane(object oCreature);
int OW_MakeHomePlane(object oCreature, string sPlane);

// Whether oCreature is away from its home plane: OW_YES, OW_NO or OW_OLD_ENGINE.
int OW_IsExtraplanar(object oCreature);

// What OW_Age tells.
const int OW_AGE_YEARS = 0;
const int OW_AGE_CATEGORY = 1;      // 0 adult or younger, 1 middle age, 2 old, 3 venerable; -1 age has no effect here
const int OW_AGE_PHYSICAL = 2;      // categories of physical penalties applied
const int OW_AGE_MENTAL = 3;        // categories of mental bonuses applied
const int OW_AGE_AGELESS = 4;       // the OW_AGELESS_* bits it has
const int OW_AGE_EXPIRED = 5;       // 1 when it has reached the end of its years
// What a creature is spared (OW_SetAgeless).
const int OW_AGELESS_NO_PENALTIES = 1;  // no further physical penalties (those it has stay; the bonuses still come)
const int OW_AGELESS_NO_DEATH = 2;      // doesn't die of old age
const int OW_AGELESS_NO_MAGIC = 4;      // magical ageing does nothing
// What the module's OW_AGE_SCRIPT finds in OW_AGE_EVENT on the creature it runs on (with OW_AGE_FROM and OW_AGE_TO).
const int OW_AGE_EVENT_CATEGORY = 1;
const int OW_AGE_EVENT_DIED = 2;

// Something about oCreature's age (OW_AGE_*), or nDefault where the engine can't say.
int OW_Age(object oCreature, int nWhat = OW_AGE_YEARS, int nDefault = 0);

// Makes oCreature nYears older (younger with a negative number), crossing the age categories as the rules say.
// bMagical: ageing by magic, which a creature spared it refuses. OW_YES done, OW_NO refused, -1 the years changed and
// nothing follows from them (no age rules here), -2 not a creature, OW_OLD_ENGINE.
int OW_AgeBy(object oCreature, int nYears, int bMagical = FALSE);

// Says what oCreature is spared (OW_AGELESS_* bits; 0 nothing) and how many times as long its age categories take
// (1.0 as its race's; 0.0 leaves that as it is). For class features like Timeless Body. OW_YES, OW_NO, OW_OLD_ENGINE.
int OW_SetAgeless(object oCreature, int nBits, float fFactor = 0.0);

// Orders (a class's brotherhood, an organisation): makes oCreature a member of sOrder ("" takes it out) with a
// standing (a class level). NPCs can carry the same as variables: string OW_ORDER, int OW_ORDER_RANK.
int OW_SetOrder(object oCreature, string sOrder, int nRank);

// Whether oMember owes oAsker aid: OW_YES when both are of the same order, oMember's standing is the lower, it is an
// NPC, alive and no enemy. 2 not of the order (or classic rules), 3 not lower, 4 enemies, -1 not creatures.
int OW_OrderOwes(object oAsker, object oMember);

// The nNth (from 0, nearest first) creature in oAsker's area that owes it aid; OBJECT_INVALID past the end.
object OW_OrderMember(object oAsker, int nNth = 0);

// Asks oMember for aid of nKind (your own number): the module's OW_ORDER_AID_SCRIPT runs on oMember, which carries
// object OW_ORDER_ASKER and int OW_ORDER_AID; the script gives the aid, or refuses by setting int OW_ORDER_ANSWER = 2
// on itself. OW_YES granted, 2-4 as OW_OrderOwes, 5 refused, 6 the module has no such script, -1 not creatures.
int OW_OrderAsk(object oAsker, object oMember, int nKind = 0);

// Tabletop rules: puts the player character oPC under oLord's will (MM Enslave, dominate person): its player still
// sees but cannot order it, and it keeps by oLord and attacks oLord's enemies. sTag: the tag of an effect already on
// oPC that it hangs on (dispelled, removed or run out, it ends); "" lasts until OW_Dominate(oPC, OBJECT_INVALID).
// It also ends when oLord dies. EffectDominated on a player character does the same by itself for as long as it lasts.
// OW_YES done, 2 classic rules, 3 not a player character (use EffectDominated), 4 oLord is oPC, dead or gone,
// 5 it was not dominated (when ending), -1 not a creature. Old engine: OW_OLD_ENGINE (0).
int OW_Dominate(object oPC, object oLord, string sTag = "");

// The lord of a dominated player character, or OBJECT_INVALID.
object OW_GetDominatedBy(object oPC);

// Tabletop rules: oPossessor's soul takes oHost's body (magic jar, a ghost's malevolence; not domination). nDC above 0:
// oHost rolls a Will save first (against nSpell when 0 or more; plus OW_POSSESSION_SAVE and fork_class_magic rows of
// Kind POSSESSION), and a save keeps oPossessor out of it for nBarHours more hours. A player's possessor drives the
// host as a familiar (her body lies still); a player character host fights for oPossessor as a dominated one; another
// host goes over to oPossessor's faction. bLeaves: a creature possessor's body leaves the scene and comes back beside
// the host at the end. sTag: an effect already on oHost it hangs on; "" lasts until OW_Unpossess. It ends when either
// dies or is gone. OW_YES done, 2 classic rules, 3 not a pair that can be, 4 barred, 5 resisted, 6 immune,
// -1 not creatures, OW_OLD_ENGINE.
int OW_Possess(object oPossessor, object oHost, int nDC = 0, int nSpell = -1, string sTag = "", int bLeaves = TRUE, int nBarHours = 0);

// Ends the possession oCreature is in, host or possessor (an exorcism), and keeps that possessor out of that host for
// nBarHours hours. OW_YES ended, OW_NO it was in none, -1 not a creature, OW_OLD_ENGINE.
int OW_Unpossess(object oCreature, int nBarHours = 0);

// Who possesses oCreature, or OBJECT_INVALID.
object OW_GetPossessor(object oCreature);

// Whom oCreature possesses, or OBJECT_INVALID.
object OW_GetPossessed(object oCreature);

// oHost can't be possessed by oPossessor (OBJECT_INVALID: by anyone) for nHours hours of the calendar; 0 lifts it.
// OW_YES, -1 not a creature, OW_OLD_ENGINE.
int OW_SetPossessionBar(object oHost, object oPossessor, int nHours);

// A passage through walls and closed doors (passwall, phase door): walkable ground from lFrom along its facing, fDepth
// metres deep, fWidth wide, for fSeconds (0.0 until OW_PassageClose). oOnly: the one creature who may use it (more with
// OW_PassageAllow); OBJECT_INVALID: everyone. One closed to others is there only while one who may use it is within
// 2 m of it. Whoever is inside when it closes comes out at the nearer end. A save keeps it. Its number (above 0);
// 0 bad sizes or OW_OLD_ENGINE; -1 lFrom not in an area.
int OW_Passage(location lFrom, float fDepth, float fWidth = 1.5, float fSeconds = 0.0, object oOnly = OBJECT_INVALID);

// Lets oCreature use passage nPassage too. OW_YES, OW_NO no such passage, -1 not a creature, OW_OLD_ENGINE.
int OW_PassageAllow(int nPassage, object oCreature);

// Closes passage nPassage. OW_YES, OW_NO no such passage, OW_OLD_ENGINE.
int OW_PassageClose(int nPassage);

// The passage lAt is in, or 0.
int OW_PassageAt(location lAt);

// Find the path: where oCreature should make for next on its way to lTarget (lTarget itself in its area, else the
// door or trigger leading there through the fewest areas); an invalid location when no way leads there.
location OW_PathNext(object oCreature, location lTarget);

// How many doors or triggers lie between oCreature and lTarget, -1 no way.
int OW_PathTransitions(object oCreature, location lTarget);

// The facing (degrees) oCreature should walk now towards lTarget (the first bend of its path), -1.0 no way.
float OW_PathDirection(object oCreature, location lTarget);

// The nNth (0 nearest) armed trap on oCreature's stretch towards lTarget: trap triggers its path crosses, trapped
// doors and placeables beside it. Found or not. OBJECT_INVALID when no more.
object OW_PathTrap(object oCreature, location lTarget, int nNth = 0);

// Fatigue by the tabletop rules, in place of PRC's EffectFatigue / EffectExhausted. nLevel: 0 cures what a rest would,
// 1 tires oCreature (fatigued, or exhausted when it is fatigued already), 2 exhausts it. Returns the level it is at
// afterwards (0-2); -1 under classic rules (nothing was done: apply the PRC effect instead), -2 not a creature,
// -3 it doesn't tire (undead, construct) or is dead. Old engine: OW_OLD_ENGINE (0), so test OW_ApiLevel() first.
int OW_Fatigue(object oCreature, int nLevel = 1);

// 0 fresh, 1 fatigued, 2 exhausted, whatever it is from (heat, thirst, PRC's effects too); -1 classic rules, -2 not a creature.
int OW_GetFatigue(object oCreature);

// Game hours and whole game days since the campaign began: they go on from one module of the campaign to the next and
// never go back, whatever each module's own calendar says (0 on an old engine too).
int OW_CampaignHours();
int OW_CampaignDays();

// The entries the module has to a plane now (0 on an old engine), and one of them (from 0; OBJECT_INVALID past the end).
int OW_PlaneEntryCount(string sPlane);
object OW_PlaneEntry(string sPlane, int nIndex);

// Takes oLeader and its party to sPlane, at oEntry or (OBJECT_INVALID) the plane's own entry; the plane's area is
// created when the module has none. OW_YES gone, -1 no such plane, -2 blocked, -3 unwilling, -4 bad argument,
// OW_OLD_ENGINE.
int OW_PlaneTravel(object oLeader, string sPlane, object oEntry = OBJECT_INVALID, int nFlags = 0, float fRadius = 9.0);

// The "where to" list of oCreature for a destination panel: how many lines, and line nIndex (from 0). OW_PlaneDestination
// returns the plane ("" past the end or on an old engine); the entry and the name to show are then in
// OW_PlaneDestinationEntry() and OW_PlaneDestinationName(). Hand the choice to OW_PlaneTravel.
int OW_PlaneDestinationCount(object oCreature);
string OW_PlaneDestination(object oCreature, int nIndex);
object OW_PlaneDestinationEntry();
string OW_PlaneDestinationName();

// A new empty area of sTileset, nWidth by nHeight tiles (1-64), painted from terrain: no .are of the module is needed.
// sTerrain is a list of commands separated by ';', run in order over the set's default terrain:
//   fill=T   rect=x0,y0,x1,y1,T   circle=cx,cy,r,T   at=x,y,T
// Coordinates are tile corners (x east 0..nWidth, y north 0..nHeight). T is a terrain name of the tileset, or one of
// ground, hill, water, rock, sand, snow (the nearest the set has); "+n" after it raises it n steps ("ground+1").
// The engine picks tiles that join. OBJECT_INVALID when it cannot be made or on an old engine.
object OW_TerrainArea(string sTileset, int nWidth, int nHeight, string sTerrain = "", string sTag = "", string sName = "");

// Paints over the terrain oArea shows now (the commands of OW_TerrainArea), picks its tiles again and rebuilds its
// walkmesh. OW_YES done, OW_NO not an area, -1 unknown tileset, -2 unreadable commands, -3 the set has no tiles for it,
// OW_OLD_ENGINE.
int OW_PaintTerrain(object oArea, string sTerrain);

// A round edge to where oArea can be walked: nothing stands or moves further than fRadius metres from vCentre (its z
// does not count). fRadius of 0 or less removes it. Saved with the area (float locals OW_BOUNDS_X, _Y, _R).
// OW_YES, OW_NO not an area, OW_OLD_ENGINE.
int OW_SetAreaBounds(object oArea, vector vCentre, float fRadius);

// Lays down a patch of ground in oArea that counts like a trigger with OW_DIFFICULT: nLevel 1 difficult (half speed),
// 2 very difficult (a quarter), -1 a path through difficult land. Round: within fRadius metres of vCentre. Returns the
// patch's number (to take it away with), 0 nothing laid or OW_OLD_ENGINE, -1 not an area. Saved with the area.
// Tabletop rules only; fliers, burrowers and swimmers are not hampered. It does not change the ground's height.
int OW_GroundPatch(object oArea, vector vCentre, float fRadius, int nLevel = 1);

// The same for a rectangle between two corners (their z does not count).
int OW_GroundPatchRect(object oArea, vector vCorner1, vector vCorner2, int nLevel = 1);

// Takes away the patch with this number, or with 0 all of oArea's. Returns how many went, -1 not an area.
int OW_GroundPatchRemove(object oArea, int nPatch = 0);

// The kind of land where oObject is: "Forest", "Marsh", "Hills", "Mountain", "Desert", "Frozen", "Plains", "Beach",
// "Rock", "Underground", "Aquatic", "City", or "" for none and under classic rules. An area answers for itself.
string OW_GetTerrain(object oObject);

// The same at a place in oArea (vPosition's z does not count).
string OW_GetTerrainAt(object oArea, vector vPosition);

// How far over the floor oArea's ceiling is, in metres (OW_CEILING_M, fork_ceiling.2da, else 3).
float OW_GetCeilingHeight(object oArea);

// Runs oCreature's fork_passive.2da rows again within a second (reason 9). OW_YES, or OW_NO not a creature.
int OW_PassiveAgain(object oCreature);

// Puts oPC's cursor in targeting mode; the pick (or the cancel) runs sScript on oPC, not the module's OnPlayerTarget.
// In sScript read GetTargetingModeSelectedObject / GetTargetingModeSelectedPosition (an invalid object: cancelled)
// and OW_GetPickFacing. nAppearance is a placeables.2da row for the client to preview (-1 none); a pick farther than
// fRange metres from oPC counts as a cancel (0: anywhere). OW_YES, or OW_NO not a player's creature or no script.
int OW_PickLocation(object oPC, string sScript, int nAppearance = -1, float fRange = 0.0);

// The facing of the last pick in degrees: what the client sent, else the picker's own.
float OW_GetPickFacing();

// Whether a placeable blocks the way (request 190). FALSE takes its footprint out of the area's walkmesh at once and
// keeps it out (local int OW_NO_WALKMESH on the placeable, saved with it): a preview copy nobody should bump into.
// TRUE puts it back. OW_YES, or OW_NO when it is not a placeable (or on an older engine).
int OW_PlaceableBlocks(object oPlaceable, int bBlocks);

// What oCreature adds to a check of nAbility (ABILITY_*) besides the ability's modifier: what OW_Grant gave to
// "Check:Str" ... "Check:Cha" and "Check:All", and the shaken penalty. bRolled TRUE when the script throws the die
// now: a bonus kept for one roll (OW_CHECK_ONCE, Devil's Favor) is added and spent. 0 on the old engine.
int OW_AbilityCheckBonus(object oCreature, int nAbility, int bRolled = FALSE);

// Tells oCreature's player a line about their own character in the status strip, until OW_StatusClear or for fSeconds
// (0: until cleared). sId names the row (the same id replaces it); sIcon is an icon code ("" for text only);
// nSeverity 0 normal, 1 warning, 2 danger; sDetail is the lines the pointer shows, joined with "|". Texts are English
// keys the client translates. Not saved: say it again after a load. OW_YES, OW_NO not a creature, OW_OLD_ENGINE.
int OW_StatusSet(object oCreature, string sId, string sIcon, int nSeverity, string sTitle, string sValue = "", string sDetail = "", float fSeconds = 0.0);

// Takes back a row told with OW_StatusSet; sId "" takes back all of them.
int OW_StatusClear(object oCreature, string sId = "");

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

string OW_AreaPlane(object oArea)
{
    NWNXPushObject(oArea);
    NWNXCall("NWNX_OpenWinter", "AreaPlane");
    string sPlane = NWNXPopString();
    if (sPlane != "") return sPlane;
    if (GetObjectType(oArea) != 0) oArea = GetArea(oArea);
    sPlane = GetLocalString(oArea, "OW_PLANE");
    return sPlane == "" ? "material" : sPlane;
}

int OW_PlaneTrait(object oAreaOrCreature, int nTrait, int nDefault = 0)
{
    NWNXPushObject(oAreaOrCreature);
    NWNXPushInt(nTrait);
    NWNXCall("NWNX_OpenWinter", "PlaneTrait");
    int nStatus = NWNXPopInt();
    int nValue = NWNXPopInt();
    return nStatus == OW_YES ? nValue : nDefault;
}

int OW_PlaneTraitOf(string sPlane, int nTrait, int nDefault = 0)
{
    NWNXPushString(sPlane);
    NWNXPushInt(nTrait);
    NWNXCall("NWNX_OpenWinter", "PlaneTraitOf");
    int nStatus = NWNXPopInt();
    int nValue = NWNXPopInt();
    return nStatus == OW_YES ? nValue : nDefault;
}

string OW_HomePlane(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "HomePlane");
    string sPlane = NWNXPopString();
    return sPlane == "" ? "material" : sPlane;
}

int OW_MakeHomePlane(object oCreature, string sPlane)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sPlane);
    NWNXCall("NWNX_OpenWinter", "MakeHomePlane");
    return NWNXPopInt();
}

int OW_IsExtraplanar(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "IsExtraplanar");
    return NWNXPopInt();
}

int OW_Age(object oCreature, int nWhat = OW_AGE_YEARS, int nDefault = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nWhat);
    NWNXCall("NWNX_OpenWinter", "Age");
    int nStatus = NWNXPopInt();
    int nValue = NWNXPopInt();
    return nStatus == OW_YES ? nValue : nDefault;
}

int OW_AgeBy(object oCreature, int nYears, int bMagical = FALSE)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nYears);
    NWNXPushInt(bMagical);
    NWNXCall("NWNX_OpenWinter", "AgeBy");
    return NWNXPopInt();
}

int OW_SetAgeless(object oCreature, int nBits, float fFactor = 0.0)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nBits);
    NWNXPushFloat(fFactor);
    NWNXCall("NWNX_OpenWinter", "MakeAgeless");
    return NWNXPopInt();
}

int OW_CampaignHours()
{
    NWNXCall("NWNX_OpenWinter", "CampaignHours");
    return NWNXPopInt();
}

int OW_SetOrder(object oCreature, string sOrder, int nRank)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sOrder);
    NWNXPushInt(nRank);
    NWNXCall("NWNX_OpenWinter", "JoinOrder");
    return NWNXPopInt();
}

int OW_OrderOwes(object oAsker, object oMember)
{
    NWNXPushObject(oAsker);
    NWNXPushObject(oMember);
    NWNXCall("NWNX_OpenWinter", "OrderOwes");
    return NWNXPopInt();
}

object OW_OrderMember(object oAsker, int nNth = 0)
{
    NWNXPushObject(oAsker);
    NWNXPushInt(nNth);
    NWNXCall("NWNX_OpenWinter", "OrderMember");
    return NWNXPopObject();
}

int OW_OrderAsk(object oAsker, object oMember, int nKind = 0)
{
    NWNXPushObject(oAsker);
    NWNXPushObject(oMember);
    NWNXPushInt(nKind);
    NWNXCall("NWNX_OpenWinter", "OrderAsk");
    return NWNXPopInt();
}

int OW_Dominate(object oPC, object oLord, string sTag = "")
{
    NWNXPushObject(oPC);
    NWNXPushObject(oLord);
    NWNXPushString(sTag);
    NWNXCall("NWNX_OpenWinter", "Dominate");
    return NWNXPopInt();
}

object OW_GetDominatedBy(object oPC)
{
    NWNXPushObject(oPC);
    NWNXCall("NWNX_OpenWinter", "DominatedBy");
    return NWNXPopObject();
}

int OW_Possess(object oPossessor, object oHost, int nDC = 0, int nSpell = -1, string sTag = "", int bLeaves = TRUE, int nBarHours = 0)
{
    NWNXPushObject(oPossessor);
    NWNXPushObject(oHost);
    NWNXPushInt(nDC);
    NWNXPushInt(nSpell);
    NWNXPushString(sTag);
    NWNXPushInt(bLeaves);
    NWNXPushInt(nBarHours);
    NWNXCall("NWNX_OpenWinter", "Possess");
    return NWNXPopInt();
}

int OW_Unpossess(object oCreature, int nBarHours = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nBarHours);
    NWNXCall("NWNX_OpenWinter", "Unpossess");
    return NWNXPopInt();
}

object OW_GetPossessor(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "PossessedBy");
    return NWNXPopObject();
}

object OW_GetPossessed(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "Possessing");
    return NWNXPopObject();
}

int OW_SetPossessionBar(object oHost, object oPossessor, int nHours)
{
    NWNXPushObject(oHost);
    NWNXPushObject(oPossessor);
    NWNXPushInt(nHours);
    NWNXCall("NWNX_OpenWinter", "PossessionBar");
    return NWNXPopInt();
}

int OW_Passage(location lFrom, float fDepth, float fWidth = 1.5, float fSeconds = 0.0, object oOnly = OBJECT_INVALID)
{
    NWNXPushLocation(lFrom);
    NWNXPushFloat(fDepth);
    NWNXPushFloat(fWidth);
    NWNXPushFloat(fSeconds);
    NWNXPushObject(oOnly);
    NWNXCall("NWNX_OpenWinter", "Passage");
    return NWNXPopInt();
}

int OW_PassageAllow(int nPassage, object oCreature)
{
    NWNXPushInt(nPassage);
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "PassageAllow");
    return NWNXPopInt();
}

int OW_PassageClose(int nPassage)
{
    NWNXPushInt(nPassage);
    NWNXCall("NWNX_OpenWinter", "PassageClose");
    return NWNXPopInt();
}

int OW_PassageAt(location lAt)
{
    NWNXPushLocation(lAt);
    NWNXCall("NWNX_OpenWinter", "PassageAt");
    return NWNXPopInt();
}

location OW_PathNext(object oCreature, location lTarget)
{
    NWNXPushObject(oCreature);
    NWNXPushLocation(lTarget);
    NWNXCall("NWNX_OpenWinter", "PathNext");
    return NWNXPopLocation();
}

int OW_PathTransitions(object oCreature, location lTarget)
{
    NWNXPushObject(oCreature);
    NWNXPushLocation(lTarget);
    NWNXCall("NWNX_OpenWinter", "PathTransitions");
    return NWNXPopInt();
}

float OW_PathDirection(object oCreature, location lTarget)
{
    NWNXPushObject(oCreature);
    NWNXPushLocation(lTarget);
    NWNXCall("NWNX_OpenWinter", "PathDirection");
    return NWNXPopFloat();
}

object OW_PathTrap(object oCreature, location lTarget, int nNth = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushLocation(lTarget);
    NWNXPushInt(nNth);
    NWNXCall("NWNX_OpenWinter", "PathTrap");
    return NWNXPopObject();
}

int OW_Fatigue(object oCreature, int nLevel = 1)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nLevel);
    NWNXCall("NWNX_OpenWinter", "Fatigue");
    return NWNXPopInt();
}

int OW_GetFatigue(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "FatigueLevel");
    return NWNXPopInt();
}

int OW_CampaignDays()
{
    return OW_CampaignHours() / 24;
}

int OW_PlaneEntryCount(string sPlane)
{
    NWNXPushString(sPlane);
    NWNXCall("NWNX_OpenWinter", "PlaneEntryCount");
    int nStatus = NWNXPopInt();
    int nValue = NWNXPopInt();
    return nStatus == OW_YES ? nValue : 0;
}

object OW_PlaneEntry(string sPlane, int nIndex)
{
    NWNXPushString(sPlane);
    NWNXPushInt(nIndex);
    NWNXCall("NWNX_OpenWinter", "PlaneEntry");
    return NWNXPopObject();
}

int OW_PlaneTravel(object oLeader, string sPlane, object oEntry = OBJECT_INVALID, int nFlags = 0, float fRadius = 9.0)
{
    NWNXPushObject(oLeader);
    NWNXPushString(sPlane);
    NWNXPushObject(oEntry);
    NWNXPushInt(nFlags);
    NWNXPushFloat(fRadius);
    NWNXCall("NWNX_OpenWinter", "PlaneTravel");
    return NWNXPopInt();
}

int OW_PlaneDestinationCount(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "PlaneDestinationCount");
    int nStatus = NWNXPopInt();
    int nValue = NWNXPopInt();
    return nStatus == OW_YES ? nValue : 0;
}

string OW_PlaneDestination(object oCreature, int nIndex)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nIndex);
    NWNXCall("NWNX_OpenWinter", "PlaneDestination");
    int nStatus = NWNXPopInt();
    string sPlane = NWNXPopString();
    object oEntry = NWNXPopObject();
    string sName = NWNXPopString();
    SetLocalObject(GetModule(), "OW_PLANE_PICK_ENTRY", nStatus == OW_YES ? oEntry : OBJECT_INVALID);
    SetLocalString(GetModule(), "OW_PLANE_PICK_NAME", nStatus == OW_YES ? sName : "");
    return nStatus == OW_YES ? sPlane : "";
}

object OW_PlaneDestinationEntry() { return GetLocalObject(GetModule(), "OW_PLANE_PICK_ENTRY"); }
string OW_PlaneDestinationName() { return GetLocalString(GetModule(), "OW_PLANE_PICK_NAME"); }

object OW_TerrainArea(string sTileset, int nWidth, int nHeight, string sTerrain = "", string sTag = "", string sName = "")
{
    NWNXPushString(sTileset);
    NWNXPushInt(nWidth);
    NWNXPushInt(nHeight);
    NWNXPushString(sTerrain);
    NWNXPushString(sTag);
    NWNXPushString(sName);
    NWNXCall("NWNX_OpenWinter", "TerrainArea");
    return NWNXPopObject();
}

int OW_PaintTerrain(object oArea, string sTerrain)
{
    NWNXPushObject(oArea);
    NWNXPushString(sTerrain);
    NWNXCall("NWNX_OpenWinter", "PaintTerrain");
    return NWNXPopInt();
}

int OW_SetAreaBounds(object oArea, vector vCentre, float fRadius)
{
    NWNXPushObject(oArea);
    NWNXPushFloat(vCentre.x);
    NWNXPushFloat(vCentre.y);
    NWNXPushFloat(fRadius);
    NWNXCall("NWNX_OpenWinter", "AreaBounds");
    return NWNXPopInt();
}

int OW_GroundPatch(object oArea, vector vCentre, float fRadius, int nLevel = 1)
{
    NWNXPushObject(oArea);
    NWNXPushInt(0);
    NWNXPushFloat(vCentre.x);
    NWNXPushFloat(vCentre.y);
    NWNXPushFloat(fRadius);
    NWNXPushFloat(0.0);
    NWNXPushInt(nLevel);
    NWNXCall("NWNX_OpenWinter", "GroundPatch");
    return NWNXPopInt();
}

int OW_GroundPatchRect(object oArea, vector vCorner1, vector vCorner2, int nLevel = 1)
{
    NWNXPushObject(oArea);
    NWNXPushInt(1);
    NWNXPushFloat(vCorner1.x);
    NWNXPushFloat(vCorner1.y);
    NWNXPushFloat(vCorner2.x);
    NWNXPushFloat(vCorner2.y);
    NWNXPushInt(nLevel);
    NWNXCall("NWNX_OpenWinter", "GroundPatch");
    return NWNXPopInt();
}

int OW_GroundPatchRemove(object oArea, int nPatch = 0)
{
    NWNXPushObject(oArea);
    NWNXPushInt(nPatch);
    NWNXCall("NWNX_OpenWinter", "GroundPatchRemove");
    return NWNXPopInt();
}

string OW_GetTerrain(object oObject)
{
    NWNXPushObject(oObject);
    NWNXCall("NWNX_OpenWinter", "TerrainOf");
    return NWNXPopString();
}

string OW_GetTerrainAt(object oArea, vector vPosition)
{
    NWNXPushObject(oArea);
    NWNXPushFloat(vPosition.x);
    NWNXPushFloat(vPosition.y);
    NWNXCall("NWNX_OpenWinter", "TerrainAt");
    return NWNXPopString();
}

float OW_GetCeilingHeight(object oArea)
{
    NWNXPushObject(oArea);
    NWNXCall("NWNX_OpenWinter", "CeilingHeight");
    return NWNXPopFloat();
}

int OW_PickLocation(object oPC, string sScript, int nAppearance = -1, float fRange = 0.0)
{
    NWNXPushObject(oPC);
    NWNXPushString(sScript);
    NWNXPushInt(nAppearance);
    NWNXPushFloat(fRange);
    NWNXCall("NWNX_OpenWinter", "PickLocation");
    return NWNXPopInt();
}

int OW_PlaceableBlocks(object oPlaceable, int bBlocks)
{
    NWNXPushObject(oPlaceable);
    NWNXPushInt(bBlocks);
    NWNXCall("NWNX_OpenWinter", "PlaceableBlocks");
    return NWNXPopInt();
}

float OW_GetPickFacing()
{
    NWNXCall("NWNX_OpenWinter", "PickFacing");
    return NWNXPopFloat();
}

int OW_AbilityCheckBonus(object oCreature, int nAbility, int bRolled = FALSE)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nAbility);
    NWNXPushInt(bRolled);
    NWNXCall("NWNX_OpenWinter", "AbilityCheckBonus");
    return NWNXPopInt();
}

int OW_PassiveAgain(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "PassiveAgain");
    return NWNXPopInt();
}

int OW_StatusSet(object oCreature, string sId, string sIcon, int nSeverity, string sTitle, string sValue = "", string sDetail = "", float fSeconds = 0.0)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sId);
    NWNXPushString(sIcon);
    NWNXPushInt(nSeverity);
    NWNXPushString(sTitle);
    NWNXPushString(sValue);
    NWNXPushString(sDetail);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "StatusSet");
    return NWNXPopInt();
}

int OW_StatusClear(object oCreature, string sId = "")
{
    NWNXPushObject(oCreature);
    NWNXPushString(sId);
    NWNXCall("NWNX_OpenWinter", "StatusClear");
    return NWNXPopInt();
}
