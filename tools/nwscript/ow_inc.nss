// ow_inc: OpenWinter's own script functions (see docs/FORK_API.md).
//
// On an engine without a function (the original game, an older OpenWinter) the call returns the "old engine" value
// given below and nothing else happens. An older OpenWinter writes one line about it to its log.

// Answers of functions that say yes or no.
const int OW_SCALE_X = 11;      // SetObjectVisualTransform channels: scale along one axis (default 1, times the uniform scale 10)
const int OW_SCALE_Y = 12;
const int OW_SCALE_Z = 13;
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

// 1 when the new version of a replaced system ("PSIONICS", "INCARNUM", or a code of fork_system.2da) is played,
// 0 when PRC8's is (always under the classic rules).
int OW_SystemOn(string sCode);

// How many times oCreature took nFeat: 0 without it (or on an older engine), more than 1 only for a GAINMULTIPLE feat.
int OW_FeatCount(object oCreature, int nFeat);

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
//   "not-grappled" a grapple held with one limb: -20 on its checks, and the holder isn't grappled itself;
//   "drop" a disarmed weapon falls to the ground even when the disarmer is bare-handed; "force" (disarm only) a
//   disarm by telekinesis and the like: d20 + nBonus is the whole check, from any area, under either rules, nothing
//   provoked or tried in return, and the weapon falls to the ground; "seize" is "force" and the weapon goes into the
//   caller's own pack instead (telekinetic hand; request 564-8)
// OW_OLD_ENGINE (0): do it the old way (classic rules, or the module keeps PRC's maneuvers). OW_YES done, OW_NO failed,
// below 0 it couldn't be tried: -1 no such action, -2 not creatures, -3 not possible now, -4 no such option.
int OW_CombatManeuver(string sAction, object oAttacker, object oTarget, int nBonus = 0, string sOptions = "");

// Every enemy threatening oTarget takes its attack of opportunity at it (tabletop rules: Otto's irresistible dance...).
// Returns how many do; 0 none (or the old engine), -1 classic rules (nothing happens), -2 not a creature.
int OW_ProvokeAoO(object oTarget);

// oCreature's rank in nSkill for a check made for sPurpose: skill effects tagged "OW_VS:<purpose>" count only in such
// checks (Conceal Thoughts' +10 Bluff against "sense_motive"). -1 it can't use the skill; 0 on the old engine (use GetSkillRank).
int OW_SkillRankFor(object oCreature, int nSkill, string sPurpose);

// The ranger's favoured enemy bonus oCreature has against oTarget (weapon damage; by the 3.5 book each enemy has its
// own, and Bluff, Listen, Sense Motive, Spot and Survival get it too; classic rules: 1 + ranger level / 5). 0 when
// oTarget is no favoured enemy, and on the old engine.
int OW_FavoredEnemyBonus(object oCreature, object oTarget);
// Request 378: feet the creature's feats (fork_feat_speed.2da) add to a movement action of sKind ("Withdraw", "Run" ...); 0 under classic rules.
int OW_FeatSpeedBonus(object oCreature, string sKind);

// oCreature's rank in nSkill with what counts only against oTarget (favoured enemy, race against race, effects kept to
// one creature), as an opposed check against it should use; nothing one-time is used up. -1 it can't use the skill; 0
// on the old engine (use GetSkillRank).
int OW_SkillRankVersus(object oCreature, int nSkill, object oTarget);

// Buries oCreature under nPounds of snow (nKind 0) or rubble (1): it can't move, takes 1d6 nonlethal damage a minute and,
// once unconscious, makes a DC 15 Constitution check each minute or takes 1d6; awake, it tries a DC 25 Strength check each
// minute to get out. The pounds left are on its local int OW_BURIED_LEFT. Classic rules: knocked down a round, slowed a minute.
// 1 done, 0 it can't be (or the old engine).
int OW_Bury(object oCreature, int nKind, int nPounds);

// oDigger spends a minute digging oBuried out: five times its heavy load cleared, twice with tools (bTools). The pounds
// still over oBuried, 0 it is free, -1 it isn't buried or oDigger can't dig.
int OW_DigOut(object oDigger, object oBuried, int bTools = FALSE);

// oCarrier carries oCarried along (a whirlwind, a vortex) for fSeconds (0 = until let go): oCarried stays beside it,
// can't move on its own and can still be attacked. Each round oCarrier's local string OW_CARRY_SCRIPT runs once for each
// creature it carries (OBJECT_SELF = oCarrier, the carried one on its local object OW_CARRYING); the carried creature's
// local object OW_CARRIER is its carrier. Set down when the carrier dies or changes area, or on a reload. 1 done, 0 it can't.
int OW_Carry(object oCarrier, object oCarried, float fSeconds = 0.0);

// Sets oCarried down where it is (it broke free). 1 done, 0 nobody was carrying it.
int OW_CarryDrop(object oCarried);

// Tabletop rules: oRider gets on oMount, a creature at least a size larger standing next to it (a move action). While it
// rides, oMount stays under it (through area transitions too) and oRider moves at oMount's land speed; oMount keeps its
// own hit points, attacks and turn. Gets off on OW_Dismount or when either dies or is destroyed; kept in a saved game.
// Runs OW_ON_MOUNT_BEFORE/_AFTER (OBJECT_SELF the rider, MOUNT). 1 mounted, 0 classic rules, -1 can't (dead, already
// riding or ridden, other area), -2 oMount isn't larger, -3 too far, -4 the area has local int OW_NO_MOUNTING, -5 skipped.
int OW_Mount(object oRider, object oMount);

// oRider gets off and stands beside its mount. Runs OW_ON_DISMOUNT_BEFORE/_AFTER (MOUNT, REASON 0 script, 1 a death,
// 2 destroyed or gone). 1 done, 0 it wasn't riding.
int OW_Dismount(object oRider);

// The creature oRider rides, or OBJECT_INVALID.
object OW_MountOf(object oRider);

// The creature riding oMount, or OBJECT_INVALID.
object OW_RiderOf(object oMount);

// Gives oTarget nLevels negative levels from oCreator. 24 game hours later it makes a Fortitude save against nFortDc
// for each: they go away either way, and each failure takes a level for good (a character's experience drops to the
// middle of the level below; a monster loses a hit die). Restoration removes them before that. Kept in a saved game.
// How many were given (0 immune or dead).
int OW_NegativeLevel(object oTarget, int nLevels, int nFortDc, object oCreator = OBJECT_SELF);

// Pacified (Serenity): while this effect is on a creature it can't attack or cast hostile spells, powers and abilities,
// but moves and defends as usual; its fear and confusion are held off. Remove it when the creature is harmed.
// (An effect tagged OW_PACIFIED: any effect given that tag with TagEffect does the same.)
effect OW_EffectPacified();

// The milder one: no weapon or natural attacks, no attacks of opportunity and no maneuvers made with the body, but
// hostile spells and powers still work. (An effect tagged OW_NO_PHYSICAL.)
effect OW_EffectNoPhysical();

// Before a script pushes, drags or flings oTarget: 1 it may be moved, 0 it holds its ground. Only a creature with the
// local int OW_ANCHORED not 0 ever holds: oMover's Strength check (plus nBonus; nBonus alone if oMover is no creature)
// against its own (plus its local int OW_ANCHOR_BONUS). bTelekinetic TRUE: telekinesis never moves it.
int OW_MayBeMoved(object oTarget, object oMover = OBJECT_SELF, int bTelekinetic = FALSE, int nBonus = 0);

// Makes oCreature pay an action of this round: OW_ACTION_*. 1 paid, 0 it has none left (its player is told why). A
// standard or full-round action also ends this round's attacks. Always 1 outside combat and in the classic game.
int OW_SpendAction(object oCreature, int nAction);
const int OW_ACTION_STANDARD = 1;
const int OW_ACTION_MOVE = 2;
const int OW_ACTION_SWIFT = 3;
const int OW_ACTION_IMMEDIATE = 4;
const int OW_ACTION_FREE = 5;
const int OW_ACTION_FULL_ROUND = 6;

// oSwallower swallows oVictim whole at once, with no grapple check (Swallow Whole: the creature's local ints OW_SWALLOW,
// OW_SWALLOW_DAMAGE, OW_SWALLOW_DAMAGE2, OW_SWALLOW_TYPE2, OW_SWALLOW_AC, OW_SWALLOW_CUT, OW_SWALLOW_HOLD say how).
// The victim's local object OW_SWALLOWED_BY is its swallower while inside. 1 swallowed, 0 it can't.
int OW_Swallow(object oSwallower, object oVictim);

// Lets oVictim out of whoever swallowed it. 1 done, 0 it wasn't inside anyone.
int OW_SwallowExpel(object oVictim);

// Extract (a mind flayer's tentacles, MM p.187): one attempt of oHolder on oHeld, the creature it holds in the tabletop
// grapple. The creature int OW_EXTRACT = n (4) is the number of tentacles that must be on the head; the first goes on
// when it grabs, one more with each grapple check won (+2 for every one already on), and with all n on, a win draws out
// the brain and oHeld dies (not constructs, elementals, oozes, plants, undead, creatures with no head or two or more:
// the target's int OW_HEADS 0 or 2+). It does this by itself on its first choice of each round (Auto). Players call
// this from a menu. 0 not possible, 1 a tentacle more, 2 the check lost, 3 brain drawn, 4 won with no effect, 5 stopped
// by an OW_ON_GRAPPLE_ACTION subscriber (ACTION "extract").
int OW_Extract(object oHolder, object oHeld);

// How many tentacles oHolder has on what it holds (0 when none).
int OW_ExtractCount(object oHolder);

// A hidden blade (boot, elbow, knee, sleeve, instrument blade, bow blade, hand crossbow blade, crossbow bayonet): gets the blade
// of the gear called sLabel (a fork_gear Label whose row has Blade) out, a move action. It then counts as a weapon of the row's
// Blade base item at -2 to hit (BladePenalty); see fork_gear Over and Carried. The carrying item's xGear field must be sLabel
// and worn (or carried for a row with Carried 1). 1 done, 0 not in use (classic rules), -1 no such blade, -2 not carried,
// -3 a blade is out already.
int OW_BladeOut(object oCreature, string sLabel);

// Puts away the blade it has out, a move action. 1 done, -4 none was out. The one out is the creature's string OW_BLADE.
int OW_BladeAway(object oCreature);

// Oak Body and the like: 1 when oCreature's body is made of one of sMaterials (split by ';', "Wood" is any wood), by its string
// OW_BODY_MATERIAL (such as "Wood"; ';' for several). A spell script that works only on one material (warp wood, wood shape,
// repel wood) asks this to take the creature as a target. Both rule sets. 0 when it names none.
int OW_BodyMadeOf(object oCreature, string sMaterials);

// Sets oCreature's main weapon against a charge (PHB p.113, p.116 spear and longspear), a standard action: for a round, until it moves
// more than a step or attacks, the first enemy charging at it that comes within its weapon's reach is struck at once, double damage
// on a hit. The weapon's base item must have SetAgainstCharge 1 in fork_weaponuse. The engine sets none by itself. 1 set, 0 classic
// rules, -1 no weapon that can be set, -2 it can't act.
int OW_BraceAgainstCharge(object oCreature);

// Fling (Snatch, MM p.304): oHolder, holding oHeld by a fork_grab row with Snatch (3: three sizes smaller), lets it go with a
// throw 1d6 x 10 feet toward oToward (OBJECT_INVALID: straight away), 1d6 damage for every 10 feet it flew; one in the air
// takes the higher of that and the damage of its fall. A standard action; the same row hurts oHeld by itself each round
// of the hold (columns Snatch, SnatchDice, SnatchType). 1 done, 0 the old grapple is in use, -1 not holding it so, -2 stopped
// by an OW_ON_GRAPPLE_ACTION subscriber (ACTION "fling").
int OW_Fling(object oHolder, object oHeld, object oToward = OBJECT_INVALID);

// oCreature falls fMetres (request 541; tabletop rules; PHB p.303: 1d6 for each 10 feet, at most 20d6, the die gravity's), nSource where the fall came from:
// OW_FALL_CLIMB 1 a lost hold, OW_FALL_FLIGHT 2 a flight that ended, OW_FALL_PUSH 3 a knockback, trap door or ledge, OW_FALL_RELEASED 4 an effect lifted, a mount's throw.
// The fall is eased first (feather fall, Slow Fall, FallReduce, the percent of OW_FALL_REDUCE, the flight systems' catch). The damage it took: 0 none or the classic rules, -1 no creature, -2 a bad source.
int OW_Fall(object oCreature, float fMetres, int nSource);
const int OW_FALL_CLIMB = 1;
const int OW_FALL_FLIGHT = 2;
const int OW_FALL_PUSH = 3;
const int OW_FALL_RELEASED = 4;

// oCreature gets one more 5-foot step as a swift action for the rest of this round, with no attack of opportunity and not counting as the round's move
// (request 563 item 4: Hustle, the psionic haste's extra move). Returns 1, or 0 for no creature. On an old engine it is a no-op.
int OW_GrantSwiftStep(object oCreature);

// oCreature runs away from oFrom for fSeconds whatever its player asks (the action queue is cleared every second and filled with the run; request 564 item 1:
// Catatonia, fear that makes a player flinch). Ends early if it dies or leaves the area. Its local int OW_RETREAT_UNTIL says until when (world seconds). 1 done, 0 it can't be.
int OW_ForceRetreat(object oCreature, object oFrom, float fSeconds);
object OW_FindHazard(object oCreature, float fMetres);
int OW_DriveIntoHazard(object oCreature, object oHazard, float fSeconds);
// Request 586: the Search DC to find a blade hidden in what oCreature wears, 0 for none.
int OW_HiddenBladeDC(object oCreature);
// Request 653: aboleth glyphs. The plain one holds a spell; the master one is a row of fork_abolethglyph.
object OW_AbolethGlyphCreate(object oMaker, location lAt, int nSpell, int nCasterLevel);
object OW_AbolethGlyphMaster(object oMaker, location lAt, string sLabel);
// Request 676: a psionic seal on a door or chest. 1 placed, 0 it cannot be.
int OW_PsiSealPlace(object oMaker, object oTarget, int nSpell, int nManifesterLevel);
// Request 689: the d20 rolls of the last 12 seconds, newest first (index 0). Fields of OW_RollInt: "kind" (1 attack,
// 2 critical confirmation, 3 save), "roll", "bonus", "dc", "success", "spell", "save", "age". OW_RollObject: 0 who
// rolled, 1 whom against. OW_RollAgain: 0 no such roll, 1 same result, 2 changed and applied, 3 changed, not applied.
int OW_RollCount();
int OW_RollId(int nIndex);
int OW_RollInt(int nId, string sField);
object OW_RollObject(int nId, int nWhich);
int OW_RollAgain(int nId);
// Request 695: speak in the voice of one heard (OBJECT_INVALID: its own again). The creature needs OW_VOICE_MIMICRY > 0.
int OW_MimicVoice(object oCreature, object oTarget);
// Request 702: Quick Recovery. 0 not stunned or dazed, 1 recovered, 2 failed, 3 the move action is spent.
int OW_QuickRecovery(object oCreature);
// Request 740-6: full-round action, one melee attack on each of two creatures. 1 done, 0 cannot.
int OW_StrikeTwo(object oCreature, object oFirst, object oSecond);
// Request 706: take this round's turn now (1), else first next round (2); turn an area back to before the caster's previous turn.
int OW_ActNow(object oCreature);
int OW_TimeRewindTurn(object oCreature);
// Request 706: a one-time bonus kept for one race (kinds 64 save DC, 128 damage roll).
effect OW_EffectBonusOnceVersus(int nBonus, int nKinds, int nRace);
// Request 702: luck points left; spend on a kind of roll (nSkill for "skill"); roll a kept roll again (-1 no feat for it).
int OW_LuckPoints(object oCreature);
int OW_LuckSpend(object oCreature, string sRoll, int nSkill = -1);
int OW_LuckReroll(object oCreature, int nRollId);

// A creature below its death threshold dies now. Call it after lowering the creature's local int OW_DEATH_LOWER back (request 626 item 4: a soul meld taken away leaves it below
// the threshold it has again). 1 it died, 0 not.
int OW_RecheckDeath(object oCreature);

// Wraps oCreature in a shell (Ectoplasmic Cocoon) of nHardness and nHitPoints for fSeconds (0 = until broken): damage
// meant for it hits the shell (less the hardness) and breaks it at 0; inside it can't move and only uses powers,
// spell-like abilities and spells with no verbal or somatic part. The shell's hit points are on its local int OW_ENCASE_HP.
// 1 done, 0 it can't be.
// nFlags: OW_ENCASE_ETHEREAL (the shell reaches into the Ethereal Plane: no turning ethereal out of it),
// OW_ENCASE_OPAQUE (the creature inside sees nothing outside).
int OW_Encase(object oCreature, int nHardness, int nHitPoints, float fSeconds = 0.0, int nFlags = 0);

const int OW_ENCASE_ETHEREAL = 1;
const int OW_ENCASE_OPAQUE = 2;

// Breaks oCreature's shell open. 1 done, 0 it had none.
int OW_EncaseBreak(object oCreature);

// Special grapple action from fork_grappleaction.2da by label: 1 done, 2 stopped by an event, 0 old grapple, -1 no row, -2 not grappling, -3 no feat, -4 needs a pin, -5 too few limbs.
int OW_GrappleAction(object oHolder, string sAction);

// Area special attack of fork_specialatk.2da by label (a dragon's Crush, Tail Sweep; request 403, PnP). The user needs the row's race or feat and size. oToward = where a semicircle opens (OBJECT_INVALID: behind the user). Returns how many creatures it affected (0 or more), or -1 no such label, -2 not for this creature, -3 too small, -4 classic rules, -5 can't act. A feat in the table runs it by itself when used.
int OW_SpecialAttack(object oUser, string sLabel, object oToward = OBJECT_INVALID);

// Breath of fork_breath.2da by label (a feat's breath that grows with Hit Dice: the dragonborn's Dragon Aspect "heart"; request 426, PnP). oToward = where it goes (OBJECT_INVALID: the way the user faces); nDamageType = a DAMAGE_TYPE_* bit from the row's DamageTypes (0: the creature's local int OW_BREATH_TYPE, else the first). A feat in the table fires it by itself when used. Returns how many creatures were in it (0 or more), or -1 no such label, -2 not for this creature, -3 classic rules, -4 can't act, -5 still cooling down, -6 grappled, -7 that type isn't listed, -8 too few Hit Dice.
int OW_Breath(object oUser, string sLabel, object oToward = OBJECT_INVALID, int nDamageType = 0);

// May oCreature breathe or use a spell-like or supernatural ability while grappling (a dragon bite's grapple, fork_grab KeepBreath / fork_specialatk KeepBreath)? 1 yes (not grappling, or it keeps its breath and passed the Concentration check of DC nDC, 20 when 0), 0 no. The engine rolls the check each call.
int OW_AbsorbBody(object oGolem, object oBody, string sPart, int bTakeNewAbility = 1, string sLose = "");
int OW_GrappleBreath(object oCreature, int nDC = 0);

// Suppresses oItem's properties for fSeconds (Dispel Magic on an item: 1d4 rounds); 0.0 gives them back. 1 done, 0 not an item.
int OW_SuppressItem(object oItem, float fSeconds);
// Quenches only an item's fire (request 748: fire damage, spells with the Fire descriptor) for fSeconds (quench: 1d4 hours; the Will save is
// the script's); 0.0 gives it back. Returns how many of its properties are fire, -1 not an item.
int OW_QuenchItem(object oItem, float fSeconds);

// Manyshot (PHB p.97): oShooter looses nArrows (2-4, capped by base attack) within 30 feet in one standard action.
// bSeparate FALSE: all at oTarget1 on one roll, precision damage and criticals only for the first. TRUE (Greater Manyshot):
// the arrows go round the targets given, each with its own roll. Returns the arrows that hit; 0 classic rules,
// -1 no missile weapon, -2 a target too far, -3 no target.
int OW_Volley(object oShooter, object oTarget1, int nArrows = 2, int bSeparate = FALSE, object oTarget2 = OBJECT_INVALID, object oTarget3 = OBJECT_INVALID, object oTarget4 = OBJECT_INVALID);

// Spring Attack / Shot on the Run (PHB p.100): one full-round action, oAttacker first goes to lBefore, then (melee weapon)
// up to oTarget, makes one attack, then goes to lAfter; no farther than its speed altogether. After a melee attack, moving
// out of oTarget's reach draws no attack of opportunity from it. Pass GetLocation(OBJECT_INVALID) to skip a leg.
// 1 queued, 0 classic rules, -1 no target, -2 can't attack.
int OW_MoveAttack(object oAttacker, object oTarget, location lBefore, location lAfter);
// Flyby Attack (request 427): a flying creature with the feat (or local OW_FLYBY) moves, makes one attack at any point of the move, moves
// on, over its fly speed; the foe keeps its attack of opportunity. 1 queued, 0 classic, -1 no target, -2 can't attack, -3 not flying, -4 no feat.
int OW_FlybyAttack(object oAttacker, object oTarget, location lBefore, location lAfter);

// One free melee attack by oAttacker on oTarget with its main weapon at full bonus: no action, none of the round's attacks of opportunity used, none provoked.
// 1 hit, 0 missed, -1 not made (classic rules, out of reach, dead). A psion's justice answers the module event OW_ON_ALLY_ATTACKED (OBJECT_SELF the ally,
// ATTACKER and VICTIM as event data) with it; the event is raised only for friends within 60 ft who have an AllyAttacked row (event 9 of OW_ReactionCount) in fork_reaction.
int OW_FreeAttack(object oAttacker, object oTarget);
// Asks the player for a line of text (request 462): a window with sPrompt, at most nMaxChars characters. When the player answers, the script sCallback runs with
// OBJECT_SELF the player; OW_GetPromptText gives the line ("" when cancelled), OW_PromptOk 1 for an answer, 0 for a cancel. 1 asked, 0 not (no player). A second ask replaces the first.
int OW_PromptText(object oPlayer, string sPrompt, int nMaxChars, string sCallback);
string OW_GetPromptText(object oPlayer);
// Offers the player a list of creatures to pick from (request 462): the rows of table sTable ("" = fork_pickcreature.2da: Resref, Name, HD, Appearance; fork_plantforms.2da works
// too: Appearance, Name, MaxHD) with at most nMaxHD hit dice (0 = any). Returns how many were offered (-1 could not ask). On the answer sCallback runs with OBJECT_SELF the player;
// OW_GetPicked is the blueprint resref ("" if none or cancelled), OW_GetPickedAppearance the appearance row (-1), OW_PromptOk 1 or 0.
int OW_PickCreature(object oPlayer, int nMaxHD, string sCallback, string sTable = "");
string OW_GetPicked(object oPlayer);
int OW_GetPickedAppearance(object oPlayer);
int OW_PromptOk(object oPlayer);

// Ask a player to pick one of a list the script made up just now (request 578 item 2). sRows: one row a line, each "key|text" (or only "text", then the key is the row number);
// at most 200 rows. Returns how many were offered (-1 could not ask). On the answer sCallback runs with OBJECT_SELF the player; OW_GetPickedKey is the key ("" cancelled),
// OW_GetPickedIndex the row number (-1 cancelled), OW_PromptOk 1 or 0. The text is shown as written, so it is the script's to translate.
int OW_PickFromList(object oPlayer, string sTitle, string sRows, string sCallback);
string OW_GetPickedKey(object oPlayer);
int OW_GetPickedIndex(object oPlayer);

// Use up a prepared spell (request 740): only classes that prepare, never a domain spell. nClass -1 any; nMax -1 up to 9. OW_SpendPrepared takes the lowest one in
// the range and returns its level (-1 none). OW_SpendPreparedAsk lets the player pick and returns how many were offered (-1 could not ask); then sCallback runs with
// OBJECT_SELF the player. Both leave on the creature the local ints OW_SPENT_LEVEL (-1 cancelled), OW_SPENT_SPELL (-1 a bare slot under 5e preparation) and OW_SPENT_CLASS.
int OW_SpendPrepared(object oCreature, int nClass = -1, int nMin = 0, int nMax = -1);
int OW_SpendPreparedAsk(object oPlayer, string sTitle, string sCallback, int nClass = -1, int nMin = 0, int nMax = -1);

// Skill Mastery the player picks (request 605, fork_skillmastery): the server asks by itself; this opens the window again (1 opened) or counts the picks still owed.
int OW_SkillMasteryAsk(object oPlayer);
int OW_SkillMasteryOwed(object oCreature);

// A pool of hit points to heal with each day (request 617, fork_healpool: Mult x (Plus + level) a day, kept like lay on hands). OW_HealPoolLeft: the points left today for the feat's pool (0 none);
// OW_HealPoolHeal: spends up to nPoints on oTarget (a living creature is healed only up to what it is missing; an undead one takes them as positive energy) and returns the points spent.
int OW_HealPoolLeft(object oCreature, int nFeat);
int OW_HealPoolHeal(object oHealer, int nFeat, object oTarget, int nPoints);

// A save bonus only against some kinds of spell or power (request 596 item 2): nSave SAVING_THROW_ALL, FORT, REFLEX or WILL (the SAVING_THROW_* numbers); sKinds the names of fork_spell_effect
// (";" between, such as "MINDREADING"). Counts when the save is rolled against a spell with one of them; no other save gets it. Not psionic only: any spell the table lists.
effect OW_EffectSaveVersus(int nSave, int nBonus, string sKinds);

// The manifester level of a psionic item (its int OW_ITEM_PSIONIC, which the psionic crafting feats set, or a fork_psiitem row); 0 when it is not one. Dispel Psionic's check is DC 11 + this.
int OW_ItemPsionicLevel(object oItem);
// 接口 597（ApiLevel 493）。OW_EffectEnergyDice 的 bWaiting＝TRUE：效果先不生效，等 OW_EnergyDiceArm（即时动作的脚本里叫）才算（能量操控「显现后即时触发」）。
int OW_EnergyDiceArm(object oCreature);
// 喷吐小偷（617）：偷袭龙时牺牲 nDice 个偷袭骰（偶数，至少 2；0＝不用；-1 只问）来推迟它的喷吐半数轮；返回现在设的数。龙的喷吐阻塞时间在龙的浮点变量 OW_BREATH_BLOCKED_UNTIL（游戏时间秒）。只 PnP。
int OW_BreathStealDice(object oCreature, int nDice = -1);
// 用毒的危险（617，DMG 3.5）：nWhen 0＝抹毒（5%）、1＝抹毒武器攻击掷出自然 1（反射 DC 15）；毒到自己（把 nPoison 行的毒加在使用者身上）回 1。生物整数 OW_POISON_USE>0（卓尔用毒训练）或 fork_poison 的 Use=1 行符合则永不中招。只 PnP。
int OW_PoisonMishap(object oUser, int nPoison, int nWhen);
// 狱火灌注（624，狱火术师 2 级）：迅捷动作，下一次用物品施法套上 nKind＝1 强化、2 扩大、3 延长、10＋1～5 能量替换（酸冷电火音）；每天魅力调整值次。成功回 1。
int OW_HellfireInfuse(object oWarlock, int nKind);
// 次元锚（624，PHB）：一个挡住传送、位面旅行与进入以太／影子层的原生效果，照一般效果施加（时长、驱散）。旧引擎回无效果。
effect OW_EffectDimensionalAnchor();
// 1＝这个生物的跨次元移动被挡住（次元锚效果，或 PRC 的两个本地变量）。
int OW_DimensionallyAnchored(object oCreature);
// 神之眷顾（624，魔焰信徒 184）：花一次驱散／喝斥不死、迅捷动作。nGift 1 不洁之焰 2 伤害减免 3 恐惧之视（要 oTarget） 4 炼狱抗力 5 治疗之焰 6 守护灵光 7 意志之力 8 狂野之怒。成功回 1。
int OW_DivineGift(object oDisciple, int nGift, object oTarget = OBJECT_INVALID);
// 法术接魔焰（624）：下一个合适的法术走这条路（整轮动作）。nMode 0 取消 1 魔焰织法（5 级） 2 法术之焰（185 的 3 级） 3 远射之焰（185 的 10 级）。成功回 1。
int OW_EldritchArm(object oCaster, int nMode);
// 豁免来源（防护灵能／防护法术）：OW_EffectSaveVersus 的 sKinds 另认来源名 SRC_POWER（灵能，类灵能也算）、SRC_SPELL（既非灵能也非类法术的法术）、SRC_SPELLLIKE（类法术或类灵能）；超自然另在 fork_spell_effect 给 SRC_SUPERNATURAL。
// 头脑洪峰：把生物标成「只能用复生类法术复活」（nOn 1 标上、0 去掉、-1 只问）；返回现在有没有标。复生类＝表 fork_raiseclass（列 Spell），没有表时 Resurrection／True Resurrection／Miracle／Wish。
// 转生术（PnP/经典都可用）：把角色换成另一个可玩种族行，属性改用给的力敏体调整。1 做好、2 不适用、-1 没有这一行。
int OW_Reincarnate(object oCreature, int nRace, int nStr, int nDex, int nCon);
// 祈愿术／神迹术：变回原种族。1 变回、2 没转生过。
int OW_ReincarnateUndo(object oCreature);
// 1：被死亡效果杀死的（不能转生、复生）。
int OW_DiedOfDeathEffect(object oCreature);
int OW_DeathRaiseOnly(object oCreature, int nOn = -1);
int OW_SpellRaises(int nSpell);
// 生物种类标记（强光爆发）：fork_creaturekind 表或本地变量 OW_KIND_<种类>。SUNLIGHT 怕阳光，UNDEADLIKE 当不死生物看（不死种族本来就算）。nOn 1 加、-1 排除、0 回到表。
int OW_CreatureKind(object oCreature, string sKind);
void OW_CreatureKindSet(object oCreature, string sKind, int nOn);
// 驱散 lAt 周围 fRadius 米内带黑暗描述的法术区域，各做驱散检定（d20＋nLevel 对 11＋对方施法者等级；nLevel 0＝不检定）；返回消掉几个。
int OW_DispelDarkness(location lAt, float fRadius, int nLevel);
// 吸入（闭息术）：fork_spell_effect 的种类 INHALED＝毒气怪物能力、陷阱气体的法术；OW_SpellInhaled 问法术算不算；生物整数 OW_NO_INHALE>0（屏住呼吸）时不受这类法术（豁免前就免疫）。
int OW_SpellInhaled(int nSpell);
// 稳固（沉重大地）：绊摔、冲撞（bOverrun 为 TRUE 时是冲越）抵抗检定可加的加值，来自 fork_stable（多腿、矮人等），飞行为 0。
int OW_Stability(object oCreature, int bOverrun = FALSE);
// 禁类动作（心灵骚乱）：nMask 1 类法术能力、2 类灵能能力、4 要启动的物品（法杖、卷轴、指令激活，药水照喝）、8 带超魔的法术、16 带超能专长的灵能。OW_ForbiddenActions 问现在被禁的位元。
effect OW_EffectForbidActions(int nMask);
int OW_ForbiddenActions(object oCreature);
// 造物（次级／高级／真实造物术、鬼斧神工）：在 oMaker 前方地上做出 sResRef，fDuration 秒后消失；nMaxCuft 立方尺上限、nStuff 材质位元（1 植物 2 矿物 4 贵金属，8／16／32 自定）、oRaw 为他带着的原料物品（用掉一个，可 OBJECT_INVALID）、bMasterwork 加精制品。
// 返回物品；失败回 OBJECT_INVALID；代码用 OW_CreationCode(oMaker) 问（存在 oMaker 的整数 OW_CREATION_CODE）， -1 没这物品、-2 太大、-3 材质不对、-4 原料不对，成功 0。
object OW_CreateCreation(object oMaker, string sResRef, float fDuration, int nMaxCuft, int nStuff, object oRaw = OBJECT_INVALID, int bMasterwork = FALSE);
int OW_CreationCode(object oMaker);
// 超态变化：生物整数 OW_POLY_KEEPS>0 时变形后仍能用自己的法术与灵能。OW_PolymorphKeepsPowers 设（1／0）或问（-1）。
int OW_PolymorphKeepsPowers(object oCreature, int nOn = -1);

// An opposed grapple check for scripts (tabletop rules): oFirst rolls its grapple modifier (base attack, Strength, size, feats, fork_grapplemod rows, OW_GRAPPLE_BONUS) plus nBonus
// against oSecond's, which counts what is set against it. 1 the first wins, 0 the second wins, -1 classic rules or no creature.
int OW_GrappleCheck(object oFirst, object oSecond, int nBonus = 0);

// 1 when oCreature swims or stands in water (a surface the surfacemat table marks IsWater), 0 not, -1 no creature.
int OW_InWater(object oCreature);

// The creature's power resistance (XPH; tabletop rules): its own number, apart from GetSpellResistance, which is spell resistance only. 0 none or the classic rules, -1 no creature.
// Give it with the creature integer OW_POWER_RESISTANCE (or on a worn item), or the fork_powerres.2da rows; Breach Power Resistance wears it down.
int OW_GetPowerResistance(object oCreature);

// A psion's shapechange (tabletop rules): oCreature takes the looks and size of appearance row nAppearance, or of the creature blueprint sResRef when it is not "", and
// keeps its own scores, hit points, gear and powers (it still manifests). nMaxHD: most hit dice of a blueprint (0 = any); fSeconds how long (0 = until OW_ShapechangeEnd or a rest);
// bPlantsOnly: only the forms of fork_plantforms.2da (the smaller plants of animate plants). 0 done, 1 classic rules, 2 no such form, 3 too many hit dice, 4 not a plant form,
// 5 it is in a fork_form form, 6 already in that shape. A fork_form form or a rest ends it too.
int OW_Shapechange(object oCreature, int nAppearance, string sResRef = "", int nMaxHD = 0, float fSeconds = 0.0, int bPlantsOnly = FALSE);
// Gives oCreature its own looks back: 1 it had taken another's, 0 not.
int OW_ShapechangeEnd(object oCreature);
// The smaller plant forms of fork_plantforms.2da: how many, and the nIndex-th (from 0) as "Appearance:MaxHD:Name", "" past the last.
int OW_ShapechangePlants();
string OW_ShapechangePlant(int nIndex);

// The book golem's scrolls (MM3 Grisgol, tabletop rules): oReader reads them: unless it makes a Will save (nDC, 0 = 19) it is cursed with madness: 1 point of Intelligence
// gone at once and 1 more each week, no healing of it, dead at 0. 1 cursed now, 0 the save held / already cursed / classic rules. OW_MadnessCure (a limited wish) lifts it: 1 if it did.
int OW_Madness(object oReader, int nDC = 0, object oSource = OBJECT_INVALID);
int OW_MadnessCure(object oCreature);
// Joins two areas edge to edge (request 167): sides 0 north, 1 east, 2 south, 3 west; a creature walking up to the edge steps out of the other area's
// edge, at x (or y) + fOffset along it. Both ends are saved with the areas. 1 linked, 0 can't, 2 not an area. OW_AreaUnlink takes it away (1 gone, 0 none).
int OW_AreaLink(object oArea, int nSide, object oOther, int nOtherSide, float fOffset = 0.0);
int OW_AreaUnlink(object oArea, int nSide);
// Shield guardian (request 431, PnP): shield other on (nOn 1) or off for the guardian: half of each kind of damage its wearer takes goes to it, while
// both are within 100 feet. 1 done, 0 can't, -1 classic rules.
int OW_GuardianShield(object oGuardian, int nOn = 1);
// Keeps a spell of up to 4th level in the guardian (1 stored, 0 it holds one or too high a level, -1 classic, -2 not a guardian), and lets it go at oTarget (1 cast, 0 none kept).
int OW_GuardianStore(object oGuardian, int nSpell, int nCasterLevel, int nSaveDc);
int OW_GuardianRelease(object oGuardian, object oTarget);
// Contact (request 432, ApiLevel 29): 0 when Protection from Evil (OW_WARD_SUMMONED) or a magic circle / Hallow ward (OW_AddWard, summoned-only)
// keeps oAttacker's natural weapons and hands off oDefender (a summoned or OW_CONJURED creature of the warded alignment); else 1.
int OW_CanTouch(object oAttacker, object oDefender);
// Takes nLevels levels away for good (recorded, OW_RestoreLostLevel gives them back). Returns the levels lost, -1 when a 1st-level creature lost 2 Con instead.
int OW_LoseLevel(object oCreature, int nLevels = 1);
// Request 708 (Simulacrum, PHB p.279): a copy of oOriginal with half its levels at lAt serving oMaster as a henchman.
// OBJECT_INVALID when oOriginal has more than twice nCasterLevel Hit Dice (0: GetCasterLevel(oMaster)).
object OW_CreateSimulacrum(object oOriginal, location lAt, object oMaster, int nCasterLevel = 0);
// The Hit Dice a copy of oOriginal would have: the ruby is 100 gp and the experience 100 for each (at least 1000).
int OW_SimulacrumHD(object oOriginal);
// Whole game days since oCreature died; -1 when alive.
int OW_DeadSince(object oCreature);
// Each prepared spell still ready, and each use left of a spontaneous caster, is lost with nPercent chance (a rest gives them back). Returns how many.
int OW_SpellLoss(object oCreature, int nPercent = 50);
// Raise Dead hit points: sets oCreature's hit points to its Hit Dice (at least 1, at most its maximum) and returns them; 0 dead, -1 classic rules.
int OW_RaisedHitPoints(object oCreature);

// Throws the melee weapon in oThrower's main hand at oTarget (PHB p.113: 10-foot range increment, five of them, -4 unless
// the weapon has the local int OW_THROWING 1). It lands by the target unless it has OW_RETURNING 1. Tabletop rules only.
// 1 hit, 2 missed, 0 classic rules, -1 no melee weapon in hand, -2 too far, -3 no target.
int OW_ThrowMelee(object oThrower, object oTarget);

// Looses a dancing weapon (DMG p.225): oWeapon, in oWielder's hand with the local int OW_DANCING = rounds (4 in the book),
// drops to the wielder's feet and attacks by itself once a round with the wielder's attack bonus at the foe the wielder is
// fighting (within 30 feet), while the wielder acts freely; after the rounds it flies back to the wielder's main hand (or the
// pack when the hand is full). Tabletop rules only. 1 started, 0 classic rules, -1 not a dancing weapon, -2 not in a hand,
// -3 already loose.
int OW_DanceStart(object oWielder, object oWeapon);

// The levels that count for nFeat (fork_featlevel.2da rows with Level 1: those classes' levels added up), for a smite's
// damage and the like. 0 when none is listed, or the old engine.
int OW_FeatLevel(object oCreature, int nFeat);

// Sends a "panel-reply" notify {panel, op:"", data} to a player's client: sJson is JSON text (anything else goes as text).
// A script run for a panel call (the module string OW_PANEL_SCRIPT; the creature's strings OW_PANEL, OW_PANEL_OP,
// OW_PANEL_ARGS, and its answer in OW_PANEL_REPLY) needs no call: setting OW_PANEL_REPLY answers.
void OW_PanelNotify(object oPC, string sPanel, string sJson);

// The moon's phase: 0 new, 1 waxing crescent, 2 first quarter, 3 waxing gibbous, 4 full, 5 waning gibbous, 6 last quarter,
// 7 waning crescent; from the campaign's game days (a cycle is the module int OW_MOON_CYCLE days, default 28).
int OW_MoonPhase();
// TRUE on a full-moon day (three game days by default, the module int OW_MOON_FULL_DAYS).
int OW_IsFullMoon();
// TRUE during a full-moon night: after dusk until dawn of a full-moon day (the night belongs to the day it starts on).
// The module is told when one starts and ends: the module string OW_ON_MOON_NIGHT names a script run then, with the module
// as OBJECT_SELF; the module int OW_MOON_NIGHT is 1 in a full-moon night. PnP only.
int OW_IsFullMoonNight();

// 0 the old engine's grapple is in use (ask it), 1 in no grapple, 2 grappling, 3 holding someone pinned, 4 pinned.
const int OW_GRAPPLE_NONE = 1;
const int OW_GRAPPLE_GRAPPLING = 2;
const int OW_GRAPPLE_PINNING = 3;
const int OW_GRAPPLE_PINNED = 4;
int OW_GrappleState(object oCreature);

// A grapple by a field of force (telekinesis), under either rules: oTarget is grappled and can only struggle free,
// against nBonus (the force's whole grapple modifier); no distance parts them, oHolder isn't in the grapple, and it is
// saved with the game. Opposed checks, no touch, nothing provoked; calling again sets the new modifier. sOptions,
// separated by semicolons: "sure" no check; "pin" pins it for a round (takes hold first if need be); "check" only the
// opposed check against one already held (damage and the like are the script's). OW_YES done, OW_NO the check failed,
// below 0 it couldn't be tried: -2 not creatures, -3 not possible, -4 no such option.
int OW_ForceGrapple(object oHolder, object oTarget, int nBonus, string sOptions = "");

// Lets go of the hold by force on oTarget (only oHolder's, when named). OW_YES released, OW_NO there was none.
int OW_ForceRelease(object oTarget, object oHolder = OBJECT_INVALID);
// The wind where the object stands, in miles an hour (request 766).
int OW_WindAt(object oWhere);
// 接口 598：给持用者手上的圣物武器备毒；回传今天还剩几次，-1 没备成。
int OW_RelicArm(object oCreature);
// 接口 780：对粘住它的武器或肢体做一次力量检定：1 脱开、0 没脱开、-1 没有。
int OW_PullStuck(object oCreature);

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
// Takes up to nPoints power points from oVictim and gives them to oTaker (OBJECT_INVALID: they are only lost): points
// oTaker had spent come back first, the rest are temporary points for fSeconds (0.0: until removed). Returns the points
// taken (0 when oVictim has none, or the old engine). Request 396: for an aura that feeds on others' manifesting; the
// event OW_ON_POWER_MANIFEST (on the manifester: SPELL_ID, POINTS, CLASS, CASTERLEVEL, TARGET) tells the script when.
int OW_PowerPointsDrain(object oVictim, object oTaker, int nPoints, float fSeconds = 60.0)
{
    NWNXPushObject(oVictim);
    NWNXPushObject(oTaker);
    NWNXPushInt(nPoints);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "PowerPointsDrain");
    if (NWNXPopInt() != OW_YES) return 0;
    return NWNXPopInt();
}

int OW_PlaneTraitOf(string sPlane, int nTrait, int nDefault = 0);

// The plane a creature is native to ("material" unless told otherwise), and telling it. OW_YES, OW_NO, OW_OLD_ENGINE.
string OW_HomePlane(object oCreature);
int OW_MakeHomePlane(object oCreature, string sPlane);

// Whether oCreature is away from its home plane: OW_YES, OW_NO or OW_OLD_ENGINE.
int OW_IsExtraplanar(object oCreature);

// e made to count only against creatures away from their home plane (tabletop rules; classic rules: against outsiders,
// as PRC8). It is VersusRacialTypeEffect(e, RACIAL_TYPE_OUTSIDER) tagged "ZH_RACE:Extraplanar", so the tag is taken.
// Works for anything versus a race (saves, attack, damage, AC, skills). On an engine without it: against outsiders.
effect OW_VersusExtraplanarEffect(effect e);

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

// ---- Class features past the class's table (fork_classextend.2da, tabletop rules; ApiLevel 10) ----
const string OW_CLASSEXTEND_BONUS_FEAT = "BONUS_FEAT";
// The number sEffect (a label of fork_classextend.2da: "rage_per_day", "trap_sense") has reached at oCreature's level
// in nClass, or nDefault without a row (classic rules, no table, old engine).
int OW_ClassExtend(object oCreature, int nClass, string sEffect, int nDefault = 0);
// The picks of sEffect oCreature still owes for nClass: bonus feats (OW_CLASSEXTEND_BONUS_FEAT) and rows with Pick 1
// (a new favoured enemy). Ask at login, after a rest and after a level-up, and offer them. 0 when none or old engine.
int OW_ClassExtendOwed(object oCreature, int nClass, string sEffect);
// Takes nFeat as one owed bonus feat of nClass. OW_YES taken, OW_NO not allowed (not a bonus feat of the class,
// already had, prerequisites unmet), -1 nothing owed, -2 not a creature, OW_OLD_ENGINE.
int OW_ClassExtendPick(object oCreature, int nClass, int nFeat);
// Settles one owed pick of sEffect once the script has given it. OW_YES, -1 nothing owed, -2 not a creature, OW_OLD_ENGINE.
int OW_ClassExtendPaid(object oCreature, int nClass, string sEffect);
// The level of nClass to work a save DC out from ("DC 10 + class level + ..."): under the tabletop rules a prestige
// class's levels past 10 count half, rounded down (14 counts 12; CAr epic prestige classes). Base classes and the
// classic rules: GetLevelByClass, as on an old engine. Needs no fork_classextend.2da.
int OW_ClassDCLevel(object oCreature, int nClass);
// The bonus languages oCreature's classes still owe it (fork_classextend BONUS_LANGUAGE rows with Pick 1; request 251).
// 0 none (also under the classic rules and on an engine from before this).
int OW_LanguageOwed(object oCreature);
// The script gave oCreature one of those languages: OW_YES one less is owed, -1 none was owed, OW_OLD_ENGINE.
int OW_LanguagePaid(object oCreature);
// Whether oCreature speaks the fork_language row nLanguage (request 351; any row, also past 30): OW_YES, OW_NO,
// -1 not a creature or no such row, OW_OLD_ENGINE. Always OW_YES under the classic rules.
int OW_LanguageKnown(object oCreature, int nLanguage);
// oCreature learns that row (its ZH_LANG, ZH_LANG1 ... locals): OW_YES learnt, OW_NO had it, -1 not a creature or no
// such row, OW_OLD_ENGINE.
int OW_LanguageLearn(object oCreature, int nLanguage);
// What not sharing a language costs oSpeaker's check of nSkill talking to oListener (request 348: Persuade and Bluff -5,
// Intimidate -2; a feint costs nothing, don't ask for one): 0 or the penalty. GetIsSkillSuccessful and OpenWinter.Bluff
// count it by themselves; this is for scripts that roll their own. 0 on an old engine.
int OW_LanguagePenalty(object oSpeaker, object oListener, int nSkill);
// oSpeaker talks the hostile oTarget down (request 349 X2): Persuade against nDC (0: 25), +2 in the target's own
// language, -10 when it already fights. 1 made (it stops fighting oSpeaker's party), 0 failed, -1 not to be tried
// (the extra language effects are left out, not hostile, mindless, tried before) or an old engine.
int OW_LanguageParley(object oSpeaker, object oTarget, int nDC = 0);
// Whether oCreature may take what oSpeaker says in the language row (request 349 X4): 1 it understands, 2 it guessed
// (DC 20 Intelligence check, rolled once), 0 neither (also on an old engine). For a dialogue condition.
int OW_LanguageGuess(object oCreature, int nLanguage, object oSpeaker = OBJECT_SELF);

// Sends oCreature away for fSeconds (the dislocator's 1-100 miles off), back where it stood when they are up; again
// while away sets the time anew. Players and other creatures alike: nobody sees or perceives it (DMs do), it takes no
// harm and can't act; a player keeps the camera. It is kept in saved games and characters (logged out, the time waits).
// GetArea still answers the area it stands in. OW_YES, OW_NO (dead, a DM, not a creature, no time), OW_OLD_ENGINE.
int OW_SendAway(object oCreature, float fSeconds);
// Brings oCreature back now. OW_YES, OW_NO it wasn't away, OW_OLD_ENGINE.
int OW_ComeBack(object oCreature);
// The seconds oCreature is still away; 0.0 when it isn't (the local float OW_AWAY_LEFT).
float OW_AwayLeft(object oCreature);

// Makes oCreature nYears older (younger with a negative number), crossing the age categories as the rules say.
// bMagical: ageing by magic, which a creature spared it refuses. OW_YES done, OW_NO refused, -1 the years changed and
// nothing follows from them (no age rules here), -2 not a creature, OW_OLD_ENGINE.
int OW_AgeBy(object oCreature, int nYears, int bMagical = FALSE);

// ---- Homes (ApiLevel 11): one home area of its own per character, saved whole ----
// OW_YES oCreature has a home (claimed, or one it can still come back to), OW_NO none, OW_OLD_ENGINE.
int OW_HasHome(object oCreature);
// Gives oCreature a home if it has none: OW_YES it now has one, OW_NO it had one already, OW_OLD_ENGINE.
int OW_ClaimHome(object oCreature);
// Opens oCreature's home, puts back what was saved in it and moves it there; returns the home area, OBJECT_INVALID
// when the module has no area named "ow_home" to copy (OW_HAS_HOME is the way to ask first).
object OW_EnterHome(object oCreature);
// Saves oCreature's home as it stands: OW_YES saved, OW_NO it is not standing in a home of its own, OW_OLD_ENGINE.
// The upkeep pass saves a home by itself when its owner leaves, so a script saves when it changed things after that.
int OW_SaveHome(object oCreature);
// Sends oCreature back to where it came in from: OW_YES it left, OW_NO it was not in its home, OW_OLD_ENGINE.
int OW_LeaveHome(object oCreature);
// Deletes oCreature's saved home, chosen style and first-offer answer (for an admin script clearing out a deleted
// character; nothing calls it by itself). OW_YES done, OW_NO somebody else is in the home, OW_OLD_ENGINE.
int OW_ForgetHome(object oCreature);
// Sets oFurniture down where oCreature stands (an item of its pack) or takes it back into the pack (a placeable);
// OW_YES done, OW_NO not furniture or the module lacks the template it names, OW_OLD_ENGINE.
int OW_GiveFurniture(object oCreature, object oFurniture);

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

// 接口 546 (PHB p.225 find the path, CAd p.43). What the next step of oCreature's way to lTarget takes: OW_PATH_WALK, OW_PATH_OPEN
// (a closed door is next), OW_PATH_UNLOCK (the door is locked), OW_PATH_CLIMB (steep ground a walker can't take lies on the stretch),
// OW_PATH_NO_WAY. OW_PathActionObject is the door it is on, or the trigger the way leads through (OBJECT_INVALID when none).
const int OW_PATH_NO_WAY = -1;
const int OW_PATH_WALK = 0;
const int OW_PATH_OPEN = 1;
const int OW_PATH_UNLOCK = 2;
const int OW_PATH_CLIMB = 3;
int OW_PathAction(object oCreature, location lTarget);
object OW_PathActionObject(object oCreature, location lTarget);

// 546: opens on oPC's client a list of the places the character could set out for: the exits (doors and transitions that lead to
// another area) and the map-noted landmarks of the area it stands in and of the areas it has been in, the nearest exit marked.
// The pick, or the cancel, runs sScript on oPC; there OW_DestinationPicked is the place chosen (a location whose area is
// OBJECT_INVALID when cancelled), to be handed to OW_PathNext and OW_PathAction. OW_YES, or OW_NO not a player's creature or no script.
int OW_DestinationPanel(object oPC, string sScript);
location OW_DestinationPicked();
// The place to stand at to take the nearest door or transition of oCreature's area that leads to another area (invalid when none).
location OW_NearestExit(object oCreature);

// 534 (Craft Rune Circle, Races of Stone p.168): cuts a rune circle at lAt, the circle sLabel of fork_runecircle.2da, nRadiusFeet wide (0: the table's).
// The creatures standing in it (of the races the circle names) get its effect for as long as they stand there; the placeable has hit points and when it
// is destroyed the effect goes. Returns the placeable, OBJECT_INVALID when there is no such circle or place, or oMaker is not of the kind the circle needs.
object OW_RuneCircleCreate(object oMaker, location lAt, string sLabel, int nRadiusFeet = 0);
// The label of the rune circle oCircle is, "" when it is not one that still stands.
string OW_RuneCircleLabel(object oCircle);
// How many rune circles oCreature stands in and gets the effect of.
int OW_RuneCircleCount(object oCreature);
// TRUE when oViewer, in combat focus with Combat Awareness, knows oCreature's exact hit points: adjacent, alive, COMBATFORMS new version.
int OW_CanSeeExactHitPoints(object oViewer, object oCreature);

// The nNth (0 nearest) armed trap on oCreature's stretch towards lTarget: trap triggers its path crosses, trapped
// doors and placeables beside it. Found or not. OBJECT_INVALID when no more.
object OW_PathTrap(object oCreature, location lTarget, int nNth = 0);

// Fatigue by the tabletop rules, in place of PRC's EffectFatigue / EffectExhausted. nLevel: 0 cures what a rest would,
// 1 tires oCreature (fatigued, or exhausted when it is fatigued already), 2 exhausts it. Returns the level it is at
// afterwards (0-2); -1 under classic rules (nothing was done: apply the PRC effect instead), -2 not a creature,
// -3 it doesn't tire (undead, construct) or is dead. Old engine: OW_OLD_ENGINE (0), so test OW_ApiLevel() first.
int OW_Fatigue(object oCreature, int nLevel = 1);

// A fallen class (tabletop rules; Complete Psionic's fallen divine mind). nFall 1 makes nClass (classes.2da row) fallen on
// oCreature: its class abilities, powers and power points stop, it takes no more levels, weapon and armor proficiency feats
// stay; 0 restores it (atonement). Returns 1 done, 2 refused (a fall needs levels in the class), -1 classic rules,
// -2 not a creature. The script decides when a creature falls (changed deity, broken demands).
int OW_Fallen(object oCreature, int nClass, int nFall = 1);

// 1 oCreature's nClass is fallen, 2 not, -1 classic rules, -2 not a creature.
int OW_GetFallen(object oCreature, int nClass);

// 0 fresh, 1 fatigued, 2 exhausted, whatever it is from (heat, thirst, PRC's effects too); -1 classic rules, -2 not a creature.
int OW_GetFatigue(object oCreature);

// Game hours and whole game days since the campaign began: they go on from one module of the campaign to the next and
// never go back, whatever each module's own calendar says (0 on an old engine too).
int OW_CampaignHours();
int OW_CampaignDays();

// The entries the module has to a plane now (0 on an old engine), and one of them (from 0; OBJECT_INVALID past the end).
int OW_PlaneEntryCount(string sPlane);
int OW_ClassPrereqCount(object oCreature, int nClass);
string OW_ClassPrereqField(object oCreature, int nClass, int nIndex, string sField);
object OW_PlaneEntry(string sPlane, int nIndex);

// Takes oLeader and its party to sPlane, at oEntry or (OBJECT_INVALID) the plane's own entry; the plane's area is
// created when the module has none. OW_YES gone, -1 no such plane, -2 blocked, -3 unwilling, -4 bad argument,
// OW_OLD_ENGINE. nFlags: 1 arrive at the entry exactly, 2 take the other players within fRadius, 4 a dimensional anchor
// doesn't hold, 8 only between the Material Plane and an Inner Plane (a gem dragon's planar travel, MM II; else -2).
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
int OW_RaiseGround(object oArea, vector vCentre, float fRadius, float fMetres);
int OW_RaiseGroundRect(object oArea, vector vCorner1, vector vCorner2, float fMetres);
int OW_LevelGround(object oArea, int nChange = 0);

// Raises ground in oArea over the walkmesh by fRise metres (negative digs a trench or pit), round within fRadius of vCentre.
// The walkmesh itself is not changed: sight lines start from raised or lowered eyes, a mound above the line stops it, a pit
// 0.75 m or more deep or a mound that high between two bodies gives cover. The last patch laid wins where they overlap.
// Returns the patch's number, 0 nothing laid or OW_OLD_ENGINE, -1 not an area. Saved with the area. Tabletop rules only.
// Creatures are not lifted by it (the client has to draw the ground). ApiLevel 11.
int OW_HeightPatch(object oArea, vector vCentre, float fRadius, float fRise);

// The same for a rectangle between two corners.
int OW_HeightPatchRect(object oArea, vector vCorner1, vector vCorner2, float fRise);

// Takes away the height patch with this number, or with 0 all of oArea's. Returns how many went, -1 not an area.
int OW_HeightPatchRemove(object oArea, int nPatch = 0);

// Raises (positive fFeet) or lowers (negative) the water in oArea by fFeet feet, round within fRadius metres of vCentre (Control Water).
// The module has no water depth, so it works as: ground the new surface covers more than 4 feet deep becomes deep water (swimmers swim,
// others swim or drown as in tabletop rules); water that is left no more than 4 feet deep becomes ground. How deep an area's water is:
// its float local OW_WATER_DEPTH in feet (10 when not set). Changes add up where they overlap; saved with the area; the clients get
// the notification "water-level" to draw the water plane. Returns the change's number to take it away with, 0 nothing (fFeet 0, radius
// 0 or less, classic rules, OW_OLD_ENGINE), -1 not an area. ApiLevel 16.
int OW_WaterLevel(object oArea, vector vCentre, float fRadius, float fFeet);

// The same for a rectangle between two corners.
int OW_WaterLevelRect(object oArea, vector vCorner1, vector vCorner2, float fFeet);
// Request 706-9 (earthquake over a river or lake): all the water in a circle drains away; a River or Lake there is Marsh.
// Returns the change's number for OW_WaterLevelRevert, 0 for none.
int OW_DrainWater(object oArea, vector vCentre, float fRadius);

// Puts the water back as it was: takes away the change with this number, or with 0 all of oArea's. Returns how many went, -1 not an area.
int OW_WaterLevelRevert(object oArea, int nChange = 0);

// How many feet the water at vAt (x and y) in oArea is raised (negative: lowered), all changes added. 0.0 for none and on the old engine.
float OW_WaterLevelAt(object oArea, vector vAt);

// Makes the ground of oArea look painted as sPainting (the text OW_PaintTerrain takes) to players who have not seen through it, while
// the real ground, the walkmesh and every rule stay as they are (Hallucinatory Terrain, Mirage Arcana). Players in the area are sent the false tiles;
// so is any who arrives later. Returns the illusion's number (positive), 2 not an area, -1 unknown tileset, -2 unreadable painting,
// -3 no tiles for it, -4 classic rules, 0 OW_OLD_ENGINE. Not saved: a reload ends it. ApiLevel 16.
int OW_TerrainIllusion(object oArea, string sPainting);

// oCreature sees through the illusion (its Will save made): its player is sent the real tiles. 1 done, 2 it already did,
// -1 no such illusion, -2 not a creature, 3 not an area.
int OW_TerrainIllusionDisbelieve(object oArea, int nIllusion, object oCreature);

// 1 oCreature sees the false ground, 2 it sees the real ground (it saw through it), -1 no such illusion, -2 not a creature, 3 not an area.
int OW_TerrainIllusionSees(object oArea, int nIllusion, object oCreature);

// Ends the illusion with this number, or with 0 all of oArea's; players who saw it are sent the real tiles. Returns how many ended, -1 not an area.
int OW_TerrainIllusionEnd(object oArea, int nIllusion = 0);

// How far the ground at vAt (x and y) in oArea is raised over the walkmesh, in metres (negative: lowered). 0.0 for none,
// under classic rules, and on the old engine.
float OW_GroundRiseAt(object oArea, vector vAt);

// Remembers oArea's tiles as they are now; returns a mark number (0: not an area, or the old engine).
int OW_TerrainMark(object oArea);

// Puts the tiles back as nMark had them and uses the mark up. 1 done, -1 no such mark, 2 not an area, 0 old engine.
int OW_TerrainRevert(object oArea, int nMark);

// Forgets nMark, leaving the area as it is. 1 done, -1 no such mark, 2 not an area, 0 old engine.
int OW_TerrainForget(object oArea, int nMark);

// oSpeaker says sText (volume TALKVOLUME_*) as if from lAt, a place in its area: heard there, bubble there for a client
// that knows. 1 spoken, 0 empty text or old engine, 2 bad object or place.
int OW_SpeakFrom(object oSpeaker, location lAt, string sText, int nVolume = TALKVOLUME_TALK);

// 417 item 7. A wall (OW_MakeWall) drawn as nothing, still stopping what it stops (wall of force; pair with
// OW_WallBlocks to let sight through): 1 done, 0 not a wall yet, -1 not a placeable or an old engine.
int OW_WallHidden(object oWall, int bHidden = TRUE);

// Spells that take oWall down at once (sSpells "12,34" = spells.2da rows; "" for none). Spell scripts and the engine's
// damage both ask: damage that carries one of these spell ids destroys it. 1 done, 0 not a wall or unreadable, -1 not a placeable.
int OW_WallBreakers(object oWall, string sSpells);

// A spell script's own check: destroys oWall when nSpell is one of its breakers. 1 came down, 0 not one of them, -1 not a wall.
int OW_WallBreakBy(object oWall, int nSpell);

// oWall takes nPercent of the damage of the DAMAGE_TYPE_* bits nTypes (fire on a wall of ice: 200; 100 takes the row away).
// 1 done, 0 not a wall or bad numbers, -1 not a placeable.
int OW_WallWeakness(object oWall, int nTypes, int nPercent);

// 417 item 9. The next attack against the bearer that would hit is a miss instead, once. nKinds: 1 melee, 2 ranged
// weapon, 4 touch, added; 0 = all. Apply it alone (not linked), with or without a duration.
effect OW_EffectMissOnce(int nKinds = 0);

// 417 item 10. Lifts a creature that does not fly itself nFeet feet into the air (0 puts it back: see OW_HoistDrop).
// 1 done, -1 not a living creature, -2 it flies on its own. Holding it still is the spell's own hold effect.
int OW_Hoist(object oCreature, float fFeet);

// Moves a hoisted (or held) creature across its area to lAt, keeping the height. 1 done, -1 not a creature, -2 another
// area, -3 nothing to stand over there.
int OW_HoistMove(object oCreature, location lAt);

// Lets a hoisted creature fall from where it hangs; returns the falling damage it took (0 for none, feather fall
// counts), -1 when it was not hoisted.
int OW_HoistDrop(object oCreature);

// 415 item 6 (Command Plants, second use). Makes a plant act for fSeconds as a creature oMaster commands (a dominated
// associate: follow, attack, guard), and a plant again when the time is up. oPlant is a plant creature or a plant
// placeable (OW_IsPlantObject); a placeable becomes a creature made from sCreature (its blueprint: pick by the plant's
// size) and stands again where that creature is. fLeash: metres a rooted plant may stray from where it stood (0 = free);
// nMaxHD: refuses a creature with more hit dice (0 = no limit). Returns OW_YES (the creature is in oAnimated, which is
// oPlant itself for a creature), 2 not a plant, -1 bad object or master, -3 too many HD, -4 no blueprint, -6 already
// someone's, OW_OLD_ENGINE. A dead plant stays dead.
int OW_AnimatePlant(object oPlant, float fSeconds, object oMaster, string sCreature = "", float fLeash = 0.0, int nMaxHD = 0);
// The creature the last OW_AnimatePlant made or took; OBJECT_INVALID when it failed.
object OW_AnimatedPlant();
// Back to a plant now. OW_YES, OW_NO it was not animated.
int OW_PlantRest(object oAnimated);
// Seconds oAnimated stays animated; 0.0 when it isn't.
float OW_PlantLeft(object oAnimated);
// OW_YES a plant creature, or a placeable shaped like a plant (or marked with the int OW_PLANT); OW_NO not.
int OW_IsPlantObject(object oObject);

// 417 item 11. Makes a door or placeable a secret one behind Search DC nDC: players' clients are not told of it until one
// of them finds it (the trap search), but it stays where it is. nDC 0 makes it plain. 1 done, -1 not a door or placeable.
int OW_SecretMark(object oObject, int nDC);

// oObject is found (a detect spell): everyone sees it from now on. oFinder may be OBJECT_INVALID. 1 newly found, 2 it
// was already, -1 not a secret object.
int OW_SecretFound(object oObject, object oFinder = OBJECT_INVALID);

// OW_YES when oObject is found or is not secret at all, OW_NO when still hidden.
int OW_SecretKnown(object oObject);

// 422. Why players' clients are not told of oObject now, as bits: 1 a script hides it (NWNX_Visibility, set for everyone),
// 2 its appearance is the invisible one, 4 a secret object nobody found yet. 0 = players see it (also for an invalid
// object and on an old engine). Test with &, e.g. (OW_HiddenFromClients(o) & 4) for the secret ones.
int OW_HiddenFromClients(object oObject);

// 417 item 13. An image or sound that is not there, kept by the engine and sent to clients ("illusion" notify).
// sKind "image" (sText names a blueprint or appearance to draw) or "sound" (a sound resource, or what is heard); fRadius
// metres, fSeconds 0.0 = until OW_IllusionEnd. Returns an id (1 up), 0 empty text, -1 bad kind, -2 no such place.
int OW_Illusion(object oCaster, location lAt, string sKind, string sText, float fRadius, float fSeconds = 0.0);

// Ends one early. 1 ended, 0 not going.
int OW_IllusionEnd(int nId);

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

// A check of nAbility (ABILITY_*) the engine throws: d20 + the ability's modifier + OW_AbilityCheckBonus(o, nAbility, TRUE) (shaken
// and sickened penalties, what OW_Grant gave to "Check:", a bonus kept for this roll, spent). The total; compare it to the DC yourself.
// 0 on the old engine, where a script throws its own die.
int OW_AbilityCheckRoll(object oCreature, int nAbility);

// fork_familiar.2da choices for oMaster's familiar (tabletop rules). Picks row nRow, or with bOn FALSE takes the pick
// back; it counts from the next summoning. 1 done, 2 classic rules, 3 not a choice open to it, 4 the group is full,
// -1 not a creature.
int OW_FamiliarPick(object oMaster, int nRow, int bOn = TRUE);

// The row of the nIndex-th (from 0) choice open to oMaster for its familiar, -1 past the last.
int OW_FamiliarOption(object oMaster, int nIndex);

// How many rows of group nGroup oMaster may pick for its familiar; with nGroup 0, the level its familiar is summoned at.
int OW_FamiliarPicks(object oMaster, int nGroup = 0);

// Immediate-action answers (fork_reaction.2da; tabletop rules). nEvent: 0 any, 1 attack declared, 2 attack hit, 3 before damage, 4 before a save,
// 5 provokes an attack of opportunity, 6 a foe moves, 7 hit points fall to 0, 8 a foe casts. How many spells and feats oCreature has that answer it.
int OW_ReactionCount(object oCreature, int nEvent);

// The nIndex-th (from 0) of them as "Kind:Id:Cost:Allowed": Kind Spell (spells.2da row) or Feat (feat.2da row), Cost the action as the turn rules number it
// (4 immediate), Allowed 0 when the turn rules refuse it now (surprise, already used). "" past the last, and on the old engine.
string OW_Reaction(object oCreature, int nEvent, int nIndex);

// The soulborn cleric (fork_inc_act.2da; tabletop rules, incarnum on). nKind 0 channels soul energy for feat nFeat (free action, once a round: essentia for a round),
// 1 raises the soul touch weapon (move action: the weapons count as oCreature's alignment, the essentia put in the receptacle "SOULTOUCH" is damage against the opposed one),
// 2 shares soul energy (standard action: gives up the slot of spell nSpell, that many essentia for oCreature and its friends within 30 ft until its next turn; one with no pool is healed instead).
// Returns "Result:Amount": Result 0 done, 1 not in use, 2 no such feat row, 3 no use left, 4 no action left, 5 neutral (touch), 6 no slot, 7 again this round; Amount the essentia, rounds or slot level.
string OW_Soulborn(object oCreature, int nFeat, int nKind, int nSpell = 0);

// The nIndex-th (from 0) feat oCreature has of the kinds named (fork_featkind.2da Kind; several joined with "|"),
// lowest feat number first, -1 past the last. Feats an OW_FEAT_LOSS effect has taken are left out.
int OW_FeatOfKind(object oCreature, string sKinds, int nIndex);

// The nIndex-th (from 0) power oCreature learnt with its manifesting classes, lowest levels first; -1 past the last.
int OW_PowerKnown(object oCreature, int nIndex);

// The power level at which oCreature learnt nPower; -1 when it didn't.
int OW_PowerLevelOf(object oCreature, int nPower);
// 1 if the creature stands in a rune circle of that fork_runecircle label that works for it.
int OW_InRuneCircle(object oCreature, string sLabel);

// Takes nCount powers oCreature learnt from it FOR GOOD, picked at random among those of power level nLevel (0: any).
// Returns how many it lost.
int OW_PowerForget(object oCreature, int nLevel, int nCount = 1);

// Metaconcert (tabletop rules): oMember pours nPoints power points into oConductor's pool for fSeconds (0: until it
// leaves). oMember may be oConductor. 1 joined, 2 classic rules, 3 not psionic or dead, 4 more than 20 feet apart,
// 5 ten members already, 6 too few points, 7 one of them is in another concert, -1 not a creature.
int OW_MetaconcertJoin(object oConductor, object oMember, int nPoints, float fSeconds);

// oCreature leaves its metaconcert early with pool / members; a conductor ends it (what is left is divided, the
// conductor taking the remainder). TRUE when it was in one.
int OW_MetaconcertLeave(object oCreature);

// Of the metaconcert oCreature is in: nWhat 0 the points in the pool, 1 the members, 2 whether it conducts. 0 for none.
int OW_MetaconcertPool(object oCreature, int nWhat = 0);

// The personality parasite in oCreature (an effect tagged OW_PSI_PARASITE) manifests now; the engine does so once a
// round by itself. Returns the power, -1 for none.
int OW_ParasiteAct(object oCreature);

// The nth member of the metaconcert oCreature is in (0 = its conductor, then the others in the order they joined); OBJECT_INVALID for none (ApiLevel 206).
// For the scripts that hand out what the conductor decides: the ability damage a power costs, shared as it likes.
object OW_MetaconcertMember(object oCreature, int nIndex)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nIndex);
    NWNXCall("NWNX_OpenWinter", "MetaconcertMember");
    return NWNXPopObject();
}

// Splits nXP, the experience cost of the conductor's power, evenly among the members of the metaconcert oCreature is in (the conductor pays the remainder).
// Returns what was spent; -1 when somebody could not pay without losing a level (nothing is spent then); 0 when oCreature is in no concert of two or more. ApiLevel 206.
int OW_MetaconcertSpendXp(object oCreature, int nXP)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nXP);
    NWNXCall("NWNX_OpenWinter", "MetaconcertSpendXp");
    return NWNXPopInt();
}

// Tells oCreature's player a line about their own character in the status strip, until OW_StatusClear or for fSeconds
// (0: until cleared). sId names the row (the same id replaces it); sIcon is an icon code ("" for text only);
// nSeverity 0 normal, 1 warning, 2 danger; sDetail is the lines the pointer shows, joined with "|". Texts are English
// keys the client translates. Not saved: say it again after a load. OW_YES, OW_NO not a creature, OW_OLD_ENGINE.
int OW_StatusSet(object oCreature, string sId, string sIcon, int nSeverity, string sTitle, string sValue = "", string sDetail = "", float fSeconds = 0.0);

// Takes back a row told with OW_StatusSet; sId "" takes back all of them.
int OW_StatusClear(object oCreature, string sId = "");

// Fills {0}, {1}... of the title and the value of a row told with OW_StatusSet, once the client has translated the
// keys: sTitleArgs and sValueArgs are the pieces joined with "|" (numbers and names, never a key). OW_YES, OW_NO not a
// creature or no id, 3 no such row, OW_OLD_ENGINE.
int OW_StatusArgs(object oCreature, string sId, string sTitleArgs, string sValueArgs = "");

// Makes a row told with OW_StatusSet a button that uses nFeat (nSub, and nArg handed to its script as OW_UI_ARG) on
// oTarget without asking the player to pick; OBJECT_INVALID: on nothing. OW_YES, OW_NO not a creature or no id, 3 no
// such row, OW_OLD_ENGINE.
int OW_StatusAim(object oCreature, string sId, int nFeat, int nSub = 0, int nArg = 0, object oTarget = OBJECT_INVALID);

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

int OW_FeatCount(object oCreature, int nFeat)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nFeat);
    NWNXCall("NWNX_OpenWinter", "FeatCount");
    return NWNXPopInt();
}

int OW_SystemOn(string sCode)
{
    NWNXPushString(sCode);
    NWNXCall("NWNX_OpenWinter", "SystemOn");
    return NWNXPopInt();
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
// "Remaining" (seconds, -1 permanent), "Properties", "DispelDC" (what d20 + the dispeller's caster level must reach:
// 11 + caster level + the item's OW_DISPEL_DC; 接口 324). "Count" (how many spells) and "ItemCasterLevel" (the item's
// own) ignore nSpell. The spell the item's OW_DISPEL_LAST names comes last.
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

int OW_ForceGrapple(object oHolder, object oTarget, int nBonus, string sOptions = "")
{
    NWNXPushObject(oHolder);
    NWNXPushObject(oTarget);
    NWNXPushInt(nBonus);
    NWNXPushString(sOptions);
    NWNXCall("NWNX_OpenWinter", "ForceGrapple");
    return NWNXPopInt();
}

int OW_ForceRelease(object oTarget, object oHolder = OBJECT_INVALID)
{
    NWNXPushObject(oHolder);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "ForceRelease");
    return NWNXPopInt();
}

int OW_ProvokeAoO(object oTarget)
{
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "ProvokeAoO");
    return NWNXPopInt();
}

int OW_SkillRankFor(object oCreature, int nSkill, string sPurpose)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nSkill);
    NWNXPushString(sPurpose);
    NWNXCall("NWNX_OpenWinter", "SkillRankFor");
    return NWNXPopInt();
}

int OW_FeatSpeedBonus(object oCreature, string sKind)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sKind);
    NWNXCall("NWNX_OpenWinter", "FeatSpeedBonus");
    return NWNXPopInt();
}

int OW_FavoredEnemyBonus(object oCreature, object oTarget)
{
    NWNXPushObject(oCreature);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "FavoredEnemyBonus");
    return NWNXPopInt();
}

int OW_SkillRankVersus(object oCreature, int nSkill, object oTarget)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nSkill);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "SkillRankVersus");
    return NWNXPopInt();
}

int OW_FeatLevel(object oCreature, int nFeat)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nFeat);
    NWNXCall("NWNX_OpenWinter", "FeatLevel");
    return NWNXPopInt();
}

void OW_PanelNotify(object oPC, string sPanel, string sJson)
{
    NWNXPushObject(oPC);
    NWNXPushString(sPanel);
    NWNXPushString(sJson);
    NWNXCall("NWNX_OpenWinter", "PanelNotify");
}

int OW_MoonPhase()
{
    NWNXCall("NWNX_OpenWinter", "MoonPhase");
    return NWNXPopInt();
}

int OW_IsFullMoon()
{
    NWNXCall("NWNX_OpenWinter", "FullMoon");
    return NWNXPopInt();
}

int OW_IsFullMoonNight()
{
    NWNXCall("NWNX_OpenWinter", "FullMoonNight");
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
// need no manifesting class (race, feats, the OW_PSI_BONUS local), 3 its highest manifester level (0 for none;
// ApiLevel 8), 4 the caster level bonus its OW_CL_BONUS effects give now, 5 the manifester level bonus of its
// OW_PSI_ML_BONUS effects (ApiLevel 54). -1 for no creature.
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

// The percent oCreature's fork_magic DURATION rows add to the duration of nSpell it casts (0: none; 50 = half as long again).
int OW_SpellDurationPercent(object oCreature, int nSpell)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nSpell);
    NWNXCall("NWNX_OpenWinter", "SpellDurationPercent");
    return NWNXPopInt();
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

// ---------------------------------------------------------------- a copy of a spell (接口 259)
// oCaster casts nSpell once at nCasterLevel, at once and for nothing: no slot, no power points, nothing known, no casting
// time. Aimed at oTarget, or at lTarget when oTarget is OBJECT_INVALID. Save DC: 10 + nSpellLevel (-1: the spell's level
// in nClass's list, else innate) + nClass's casting ability (CLASS_TYPE_INVALID: Charisma). nDC above 0 is the save DC instead;
// fSeconds above 0 cuts every timed effect the copy makes (the spell's own) short at that many seconds. 1 cast, 0 not.
int OW_CastAs(object oCaster, int nSpell, object oTarget, location lTarget, int nCasterLevel, int nClass = CLASS_TYPE_INVALID, int nSpellLevel = -1, int nDC = 0, float fSeconds = 0.0)
{
    NWNXPushObject(oCaster);
    NWNXPushInt(nSpell);
    NWNXPushObject(oTarget);
    NWNXPushLocation(lTarget);
    NWNXPushInt(nCasterLevel);
    NWNXPushInt(nClass);
    NWNXPushInt(nSpellLevel);
    NWNXPushInt(nDC);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "CastAs");
    return NWNXPopInt();
}

// ---------------------------------------------------------------- a telepathic link across areas (接口 258)
// For fSeconds, what oA or oB says aloud (talk, whisper) reaches the other's player wherever it is, marked 〔心灵传讯〕,
// as plain words whatever the language. One link a creature: a new one ends the old. fSeconds 0 ends both their links.
// It ends early when either is gone or dead. 1 done, 0 not.
int OW_TelepathyLink(object oA, object oB, float fSeconds)
{
    NWNXPushObject(oA);
    NWNXPushObject(oB);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "TelepathyLink");
    return NWNXPopInt();
}

// Request 421: bOn 1 makes a psionic mind link between oA and oB, 0 breaks it (communion aura). Any number of links a creature,
// no time limit; what a linked creature says aloud reaches all its living partners' players, marked as telepathic. The link is kept in
// the creatures' locals, so call it again as they enter and leave the aura. 1 done, 0 not (same creature or one missing).
int OW_MindLink(object oA, object oB, int bOn)
{
    NWNXPushObject(oA);
    NWNXPushObject(oB);
    NWNXPushInt(bOn);
    NWNXCall("NWNX_OpenWinter", "MindLink");
    return NWNXPopInt();
}

// The creature at the other end of oCreature's telepathic link, or OBJECT_INVALID.
object OW_TelepathyPartner(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "TelepathyPartner");
    return NWNXPopObject();
}

// ---------------------------------------------------------------- psicrystals (接口 257)
// oCrystal becomes oMaster's psicrystal (OBJECT_INVALID: no one's): its master's base attack bonus, the better base saves
// and skill ranks, half its master's hit points, +1 natural armour and Intelligence (from 6) every two manifester levels
// past 2. Making it a follower (AddHenchman etc.) is the script's. A master has one: a new one ends the old's bond. 1 done.
int OW_PsicrystalBond(object oCrystal, object oMaster)
{
    NWNXPushObject(oCrystal);
    NWNXPushObject(oMaster);
    NWNXCall("NWNX_OpenWinter", "PsicrystalBond");
    return NWNXPopInt();
}

// A master's psicrystal, a psicrystal's master, else OBJECT_INVALID.
object OW_PsicrystalOf(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "PsicrystalOf");
    return NWNXPopObject();
}

// oMaster's psicrystal keeps up what oMaster kept up with OW_Concentrate; hits on the psicrystal now break it. 1 taken over.
int OW_PsicrystalConcentrate(object oMaster)
{
    NWNXPushObject(oMaster);
    NWNXCall("NWNX_OpenWinter", "PsicrystalConcentrate");
    return NWNXPopInt();
}

// ---- acting first and turning time back (接口 256)
// oCreature acts first next round: its initiative becomes the highest and stays so (turn-based mode; in real time the
// order only shows). bOn = FALSE takes it back. 1 done.
int OW_ActNext(object oCreature, int bOn = TRUE)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(bOn);
    NWNXCall("NWNX_OpenWinter", "ActNext");
    return NWNXPopInt();
}

// Every creature in oArea (an area, or an object in it) goes back to the start of the previous round: place, hit points,
// effects, the dead alive again. The engine notes areas with a player in them every round; notes aren't saved.
// Returns how many creatures went back (0: no note of the area).
int OW_TimeRewind(object oArea)
{
    NWNXPushObject(oArea);
    NWNXCall("NWNX_OpenWinter", "TimeRewind");
    return NWNXPopInt();
}

// Notes oArea (an area, or an object in it) now, as each round does on its own. 1 done.
int OW_TimeSnapshot(object oArea)
{
    NWNXPushObject(oArea);
    NWNXCall("NWNX_OpenWinter", "TimeSnapshot");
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
// oSpellCaster the creature itself, or an item with OW_NONDETECT on it (接口 309, both rule sets). Rolled once for each cast, target and spell caster.
int OW_CanDivine(object oDiviner, object oTarget, int nCasterLevel = 0, object oSpellCaster = OBJECT_INVALID)
{
    NWNXPushObject(oDiviner);
    NWNXPushObject(oTarget);
    NWNXPushInt(nCasterLevel);
    NWNXPushObject(oSpellCaster);
    NWNXCall("NWNX_OpenWinter", "CanDivine");
    return NWNXPopInt();
}

// 接口 432 item 2: wards oObject (creature, item, door, placeable, or an area: everything standing in it is warded too) against
// divination for nSeconds (below 0: for good, 0: takes the ward off). A Divination spell cast at a warded thing fails outright
// (Mind Blank, Sequester, Private Sanctum), OW_CanDivine says 0, See Invisibility and True Seeing do not show a warded creature.
// Its own divinations still work. Returns 1 done, 0 no such object, -5 classic rules (tabletop rules only).
int OW_SetDivinationWard(object oObject, int nSeconds = -1)
{
    NWNXPushObject(oObject);
    NWNXPushInt(nSeconds);
    NWNXCall("NWNX_OpenWinter", "DivinationWard");
    return NWNXPopInt();
}

// 1 when oObject is warded against divination: its own ward, or that of the area it stands in (tabletop rules only).
int OW_IsDivinationWarded(object oObject)
{
    NWNXPushObject(oObject);
    NWNXCall("NWNX_OpenWinter", "DivinationWarded");
    return NWNXPopInt();
}

// 接口 432 item 3 (Mordenkainen's Disjunction): takes every item property off oItem for good (the temporary ones too); the base item and
// its look stay, so it is a mundane item now. Returns how many were taken off. The spell script rolls the Will save, the artifact exception
// and the Antimagic area itself. Both rule sets.
int OW_StripItemMagic(object oItem)
{
    NWNXPushObject(oItem);
    NWNXCall("NWNX_OpenWinter", "StripItemMagic");
    return NWNXPopInt();
}

// Request 441 (3): 1 when oItem is an artifact (item integer OW_ARTIFACT, or the Artifact column of its baseitems.2da row); Mordenkainen's Disjunction spares it.
int OW_IsArtifact(object oItem)
{
    NWNXPushObject(oItem);
    NWNXCall("NWNX_OpenWinter", "IsArtifact");
    return NWNXPopInt();
}

// Request 441 (3): 1 when oObject stands in a place where magic fails (an Antimagic Field); an item counts where it lies or its carrier stands.
int OW_InAntimagic(object oObject)
{
    NWNXPushObject(oObject);
    NWNXCall("NWNX_OpenWinter", "InAntimagic");
    return NWNXPopInt();
}

// 接口 439 (legendary locations): oCreature has done what the "script" location sId (a row Id of fork_legendloc.2da) asks. The engine checks the
// conditions as for any location, gives the reward, or tells the player to choose a feat (notify legend-loc). Returns 1 done, 0 no creature or not a
// "script" location, -1 the conditions are not met, -5 classic rules. Tabletop rules only.
int OW_LegendLocComplete(object oCreature, string sId)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sId);
    NWNXCall("NWNX_OpenWinter", "LegendLoc");
    return NWNXPopInt();
}

// Whether the creature holds the legendary location's reward now (earned, and not run out). For what the script applies itself: attitudes, leadership and
// the like (the engine gives feats, bonuses, rerolls and takes curses off by itself). 1 holds, 0 not.
int OW_LegendLocHas(object oCreature, string sId)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sId);
    NWNXCall("NWNX_OpenWinter", "LegendLocHas");
    return NWNXPopInt();
}

// Request 455 (3): a line only oTo's player sees (Sending, Mass Sending): no link between the two is opened, nobody else
// hears it, oFrom gets nothing back. For many listeners call it once for each. bAnyDistance FALSE: both must be in the
// same area. Returns 1 delivered, 2 a bad argument, 3 oTo has no player to read it, 4 too far. ApiLevel 67.
int OW_Whisper(object oFrom, object oTo, string sText, int bAnyDistance = FALSE)
{
    NWNXPushObject(oFrom);
    NWNXPushObject(oTo);
    NWNXPushString(sText);
    NWNXPushInt(bAnyDistance);
    NWNXCall("NWNX_OpenWinter", "SendWhisper");
    return NWNXPopInt();
}

// Request 455 (2): pays with the creature's psionic focus (or its psicrystal's). TRUE when it was paid, FALSE when the
// creature has none. Same as OW_PsionicFocus(oCreature, OW_PSIONIC_FOCUS_EXPEND).
int OW_SpendFocus(object oCreature)
{
    return OW_PsionicFocus(oCreature, OW_PSIONIC_FOCUS_EXPEND) != 0;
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
// fork_naturetalk). nTopic 1 creatures nearby, 2 danger, 3 water, 4 traps, 5 who passed through lately. "" when oSpeaker can't talk with it.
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

// Ravenloft powers check (request 407, ApiLevel 206): TRUE when oCreature failed a check at nPercent (a good or neutral Ravenloft cleric fails it at double the chance).
// Counted in OW_POWERS_CHECKS / OW_POWERS_FAILS; always FALSE under classic rules.
int OW_PowersCheck(object oCreature, int nPercent)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nPercent);
    NWNXCall("NWNX_OpenWinter", "PowersCheck");
    return NWNXPopInt();
}

// What oCreature's class variants add to the size limit of its wild shape, in size classes (fork_variant WildSize; -1 = one class smaller than its druid level allows). 0 without a variant. ApiLevel 206.
int OW_WildShapeSizeAdjust(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "WildShapeSizeAdjust");
    return NWNXPopInt();
}

// The lowest spell level whose spells oCreature's variant forbids giving up for a cure spell (fork_variant SpontCureLevel; the Soulborn cleric of 9th level: 5). 0 = no limit. ApiLevel 206.
int OW_SpontaneousCureLimit(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "SpontaneousCureLimit");
    return NWNXPopInt();
}

// The failure chance in percent OW_PowersCheck would roll against for oCreature at nPercent (no roll).
int OW_PowersChance(object oCreature, int nPercent)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nPercent);
    NWNXCall("NWNX_OpenWinter", "PowersChance");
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
const int OW_WARD_CHAOTIC = 5;          // chaotic creatures (request 441)
const int OW_WARD_LAWFUL = 6;           // lawful creatures
const int OW_WARD_NOT_CHAOTIC = 7;      // creatures that aren't chaotic
const int OW_WARD_NOT_LAWFUL = 8;       // creatures that aren't lawful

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

// 接口 524 (PHB antilife shell: keeps out animals, aberrations, dragons, fey, giants, humanoids, magical beasts, monstrous
// humanoids, oozes, plants and vermin). Call after OW_Ward: only creatures of these types are barred by it, sTypes the type
// names (Humanoid, Aberration, Animal, Construct, Dragon, Elemental, Fey, Giant, MagicalBeast, MonstrousHumanoid, Ooze, Outsider,
// Plant, Undead, Vermin) with ";" between, or "Living" for all but construct, elemental, outsider and undead; "" = any.
// TRUE when the owner has such a ward.
int OW_WardTypes(object oOwner, string sTag, string sTypes)
{
    NWNXPushObject(oOwner);
    NWNXPushString(sTag);
    NWNXPushString(sTypes);
    NWNXCall("NWNX_OpenWinter", "WardTypes");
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

// Marks every effect of eEffect as giving bonuses of the 3.5 type sType (enhancement, insight, morale, luck, resistance,
// competence, sacred, profane, deflection, natural, size, armor, shield, racial, alchemical, inherent, dodge, circumstance,
// untyped), for the same-type-no-stack rule (PnP rules; the fork_bonus_type table types a spell without a script):
// of one number (ability, saving throw, skill, attack) only the largest of a type counts; dodge, circumstance and untyped add.
// On an old engine, or for a name that is not a type, eEffect comes back as it was.
effect OW_EffectBonusType(effect eEffect, string sType)
{
    NWNXPushEffect(eEffect);
    NWNXPushString(sType);
    NWNXCall("NWNX_OpenWinter", "MarkBonusType");
    if (NWNXPopInt() != OW_YES) return eEffect;
    return NWNXPopEffect();
}

// A temporary size change (enlarge person, reduce person, ...): nStep +1 one size larger, -1 one smaller, for fSeconds,
// from oCaster at nCasterLevel (dispel magic checks against that level; leave them out for none). Strength +2 Dexterity -2
// (smaller: the reverse), attack, armour class, reach, the weapons in hand and the model's scale follow the new size.
// Returns OW_SIZE_DONE (1), OW_SIZE_NOT_APPLICABLE (2: not a creature, polymorphed, already the smallest or largest, immune),
// OW_SIZE_CANCELLED (3: the opposite change was on it, both end), 0 on an old engine. The same size change again replaces the old one.
const int OW_SIZE_DONE = 1;
const int OW_SIZE_NOT_APPLICABLE = 2;
const int OW_SIZE_CANCELLED = 3;
int OW_SizeChange(object oTarget, int nStep, float fSeconds, object oCaster = OBJECT_INVALID, int nCasterLevel = 0)
{
    NWNXPushObject(oTarget);
    NWNXPushInt(nStep);
    NWNXPushFloat(fSeconds);
    NWNXPushObject(oCaster);
    NWNXPushInt(nCasterLevel);
    NWNXCall("NWNX_OpenWinter", "SizeChange");
    return NWNXPopInt();
}

// 3.5 conditions (PHB glossary). On an old engine these are the game's own effects without the engine's extras.
const string OW_CONDITION_FASCINATED = "FASCINATED";
const string OW_CONDITION_SICKENED = "SICKENED";
const string OW_CONDITION_SHAKEN = "SHAKEN";
const string OW_CONDITION_CALMED = "CALMED";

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

// Nauseated (request 647): can't attack, cast, concentrate or make attacks of opportunity; one move action a round, and it
// still moves. Classic rules: dazed. OW_EndCondition(o, OW_CONDITION_NAUSEATED) ends it.
const string OW_CONDITION_NAUSEATED = "NAUSEATED";
effect OW_EffectNauseated()
{
    effect e = EffectVisualEffect(VFX_DUR_MIND_AFFECTING_NEGATIVE);
    if (OW_IsClassic()) e = EffectDazed();
    return OW_MarkCondition(e, OW_CONDITION_NAUSEATED);
}

// Shaken (fear aura, Frighten): -2 on attack rolls, saving throws, skill checks and (PnP rules) ability checks. The engine's own
// fear effects (Frighten, a feat's on-hit Shaken) make the same; OW_HasCondition(o, OW_CONDITION_SHAKEN) finds either.
effect OW_EffectShaken()
{
    effect e = EffectLinkEffects(EffectAttackDecrease(2), EffectSavingThrowDecrease(SAVING_THROW_ALL, 2));
    e = EffectLinkEffects(e, EffectSkillDecrease(SKILL_ALL_SKILLS, 2));
    return OW_MarkCondition(e, OW_CONDITION_SHAKEN);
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

// Calmed (calm emotions, aura of calm): can't attack (still parries) or cast a hostile spell; anything else it may
// do. Being attacked, damaged or the target of a hostile spell ends it at once, under both rules; the engine fires
// OW_ON_CALM_END (REASON, BY). On an old engine only the visual is left: scripts there use EffectDazed instead.
effect OW_EffectCalmed()
{
    return OW_MarkCondition(EffectVisualEffect(VFX_DUR_MIND_AFFECTING_POSITIVE), OW_CONDITION_CALMED);
}

// Marks eEffect as a curse for Remove Curse (PHB p.272) without making it one for everything else: the effect stays
// what it is (a paralysis stays a paralysis: Remove Paralysis, Freedom of Movement still see it), and Remove Curse also
// lifts it. The mark is the effect tag OW_CURSE, so it replaces any other tag on eEffect. A supernatural effect is
// still not dispelled; Remove Curse takes it (nw_s0_remeffect). Needs the patched nw_s0_remeffect; on an unpatched
// script the effect is simply the game's own.
const string OW_CURSE_TAG = "OW_CURSE";
effect OW_EffectCurse(effect eEffect)
{
    return TagEffect(eEffect, OW_CURSE_TAG);
}

// Whether eEffect is a curse to Remove Curse: the game's own EffectCurse, or one marked with OW_EffectCurse.
int OW_GetIsCurseEffect(effect eEffect)
{
    return GetEffectType(eEffect) == EFFECT_TYPE_CURSE || GetEffectTag(eEffect) == OW_CURSE_TAG;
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

// ---------------------------------------------------------------- sized areas of effect (ApiLevel 8)

const int OW_AOE_SHAPE_CIRCLE    = 1;
const int OW_AOE_SHAPE_RECTANGLE = 2;
const int OW_AOE_SHAPE_CELLS     = 3;

// Gives an EffectAreaOfEffect its own size instead of the fixed vfx_persistent.2da one (PnP rules; the classic
// rules keep the table's size). Metres (FeetToMeters for the book's feet).
//   OW_AOE_SHAPE_CIRCLE:    fSize = radius.
//   OW_AOE_SHAPE_RECTANGLE: fSize = length along the facing, fWidth = width across it.
//   OW_AOE_SHAPE_CELLS:     fSize = a square's side; sCells = "x,y;x,y" in squares from the centre, x along the
//                           facing and y across it ("0,0;1,0;2,0": three squares in a row ahead).
// The engine still draws the table's visual effect. On an old engine, or a size of 0, eAoE comes back as it was.
effect OW_ShapeAreaOfEffect(effect eAoE, int nShape, float fSize, float fWidth = 0.0, string sCells = "")
{
    NWNXPushEffect(eAoE);
    NWNXPushInt(nShape);
    NWNXPushFloat(fSize);
    NWNXPushFloat(fWidth);
    NWNXPushString(sCells);
    NWNXCall("NWNX_OpenWinter", "ShapeAreaOfEffect");
    if (NWNXPopInt() != OW_YES) return eAoE;
    return NWNXPopEffect();
}

// 接口 432 item 4: a circular EffectAreaOfEffect of any radius (OW_ShapeAreaOfEffect with the circle): Storm of Vengeance's cloud is
// 360 ft. = 109.728 m. Metres. To stop ranged weapon attacks across it (the storm: no ranged attacks under it), set the int
// OW_WIND_ZONE to -1 on the area of effect object once it exists (GetAreaOfEffectObject... the object the effect made): a shot
// whose line crosses it misses (接口 327). Not in the classic rules, nor on an old engine: eAoE comes back as it was.
effect OW_AreaOfEffectRadius(effect eAoE, float fRadiusMeters)
{
    return OW_ShapeAreaOfEffect(eAoE, 1, fRadiusMeters);
}

// ---------------------------------------------------------------- hidden areas of effect (ApiLevel 8)

// Hides an EffectAreaOfEffect until a Search check against nDC finds it (PnP rules; the classic rules: always seen).
// Its creator and the creator's party know it from the start; other players' sides search it like a trap (every
// round within reach, half the skill outside detect mode). What it does to those inside is unchanged. Works with
// OW_ShapeAreaOfEffect in either order. On an old engine, or nDC 0, eAoE comes back as it was.
effect OW_HideAreaOfEffect(effect eAoE, int nDC)
{
    NWNXPushEffect(eAoE);
    NWNXPushInt(nDC);
    NWNXCall("NWNX_OpenWinter", "HideAreaOfEffect");
    if (NWNXPopInt() != OW_YES) return eAoE;
    return NWNXPopEffect();
}

// Whether oCreature's side knows oAoE is there: OW_YES, OW_NO, OW_OLD_ENGINE. An area of effect in plain sight: OW_YES.
int OW_AreaOfEffectKnown(object oAoE, object oCreature)
{
    NWNXPushObject(oAoE);
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "AreaOfEffectKnown");
    return NWNXPopInt();
}

// Shows a hidden oAoE to oCreature, its player and their associates (a detect magic, a rogue's find told by
// script); OW_YES when they didn't know it before.
int OW_RevealAreaOfEffect(object oAoE, object oCreature)
{
    NWNXPushObject(oAoE);
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "RevealAreaOfEffect");
    return NWNXPopInt();
}

// ---------------------------------------------------------------- shielding areas of effect (ApiLevel 8)

// Gives an EffectAreaOfEffect a shared pool of nPoints that soaks up damage from outside it for everyone inside
// (the holy guardian's area holy shield, Draconomicon p.97: 10 per class level). Only damage whose source stands
// outside the area is taken, after the target's own resistances and reduction; those inside can strike out, and harm
// from inside or with no source passes. Applied at a location it stays put; applied to a willing creature or an
// object it follows it. When the pool runs dry, or the time runs out, the area ends. Works with
// OW_ShapeAreaOfEffect and OW_HideAreaOfEffect. On an old engine, or nPoints 0, eAoE comes back as it was.
effect OW_ShieldAreaOfEffect(effect eAoE, int nPoints)
{
    NWNXPushEffect(eAoE);
    NWNXPushInt(nPoints);
    NWNXCall("NWNX_OpenWinter", "ShieldAreaOfEffect");
    if (NWNXPopInt() != OW_YES) return eAoE;
    return NWNXPopEffect();
}

// The points oAoE's shared pool still soaks up (0: none, or not a shield).
int OW_AreaOfEffectAbsorbLeft(object oAoE)
{
    NWNXPushObject(oAoE);
    NWNXCall("NWNX_OpenWinter", "AreaOfEffectAbsorbLeft");
    return NWNXPopInt();
}

// ---------------------------------------------------------------- familiar bond (ApiLevel 8)

// PHB 3.5 p.52-53 familiar abilities, also the arcane hierophant's companion (PnP rules; data sets the locals):
//   OW_EMPATHIC_LINK = 1 on the master: the engine tells the master when the familiar or companion drops below half
//     its hit points, is charmed, dominated or frightened, or gets out of range (another area or over a mile). NWNX
//     event OW_ON_EMPATHIC_LINK on the associate: MASTER, REASON (HURT, CHARMED, DOMINATED, FRIGHTENED, FAR); skip it
//     to drop the default line.
//   OW_SPEAK_MASTER = 1 on the associate: what it says only its master understands; others hear an animal.
//   OW_SPEAK_KIND on a creature: whom it can talk with, a RACIAL_TYPE_* or OW_SPEAK_KIND_APPEARANCE + an appearance
//     (a speak with animals spell sets RACIAL_TYPE_ANIMAL).
const int OW_SPEAK_KIND_APPEARANCE = 1000;

// Whether oTalker can talk with oTarget (either one's OW_SPEAK_KIND fits the other, or one is the other's associate):
// OW_YES, OW_NO, OW_OLD_ENGINE.
int OW_CanSpeakWith(object oTalker, object oTarget)
{
    NWNXPushObject(oTalker);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "CanSpeakWith");
    return NWNXPopInt();
}

// ---------------------------------------------------------------- aboleth: ability focus, slime, glyph cost (ApiLevel 8)

// Ability Focus on a special ability (MM 3.5 p.303) and the feats that add to one (Quickslime +2 to SLIME): table
// fork_abilityfocus (Feat Ability Bonus) plus the creature's local OW_ABILITY_DC_<ABILITY>. Slime (MM 3.5 p.8-9, PnP
// rules): a failed Fortitude save transforms the target over 1d4+1 minutes (rounds when quick); then natural armor -1
// (not below 0) and 1d12 damage every 10 minutes out of water (swimming, or OW_SLIME_MOIST = 1 on the creature or its
// area, keeps it moist). Remove disease cures it before the change completes, heal and mass heal at any time. NWNX
// event OW_ON_ABOLETH_SLIME on the creature: STAGE (AFFLICTED, TRANSFORMED, DRY, CURED), BY; skip DRY to drop the damage.
// Item-creation cost by feat: table fork_craftcost (Feat Kind Percent) plus the local OW_CRAFT_COST_<KIND> (a percent).
const string OW_ABILITY_SLIME = "SLIME";
const string OW_CRAFT_ABOLETH_GLYPH = "ABOLETH_GLYPH";
const int OW_SLIME_NONE = 0;
const int OW_SLIME_TRANSFORMING = 1;
const int OW_SLIME_TRANSFORMED = 2;

// What oCreature's feats (fork_abilityfocus) and local OW_ABILITY_DC_<sAbility> add to that special ability's DC.
int OW_AbilityDcBonus(object oCreature, string sAbility)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sAbility);
    NWNXCall("NWNX_OpenWinter", "AbilityDcBonus");
    return NWNXPopInt();
}

// A slime blow: oTarget saves (Fortitude, nDC plus oSource's OW_AbilityDcBonus for SLIME) or starts to transform
// (bQuick: Quickslime's rounds instead of minutes). Returns 1 afflicted, 0 saved, -1 no effect (classic rules, already slimed).
int OW_AbolethSlime(object oTarget, object oSource, int nDC, int bQuick = FALSE)
{
    NWNXPushObject(oTarget);
    NWNXPushObject(oSource);
    NWNXPushInt(nDC);
    NWNXPushInt(bQuick);
    NWNXCall("NWNX_OpenWinter", "AbolethSlime");
    return NWNXPopInt();
}

// Cures oCreature's slime: bComplete (heal, mass heal) at any stage, otherwise only before the change completes. OW_YES when cured.
int OW_CureAbolethSlime(object oCreature, int bComplete = FALSE)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(bComplete);
    NWNXCall("NWNX_OpenWinter", "CureAbolethSlime");
    return NWNXPopInt();
}

// OW_SLIME_NONE, OW_SLIME_TRANSFORMING or OW_SLIME_TRANSFORMED.
int OW_AbolethSlimeStage(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "AbolethSlimeStage");
    return NWNXPopInt();
}

// The percent of the usual gold and XP oCreature pays to craft sKind (100: the usual; Glyph Mastery: 75).
int OW_CraftCostPercent(object oCreature, string sKind)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sKind);
    NWNXCall("NWNX_OpenWinter", "CraftCostPercent");
    return NWNXPopInt();
}

// What crafting an aboleth glyph (base price caster level x spell level x 1,000 gp) costs oCrafter: gold (half), or
// with bXp the XP (1/25), times its OW_CraftCostPercent for OW_CRAFT_ABOLETH_GLYPH.
int OW_AbolethGlyphCost(object oCrafter, int nCasterLevel, int nSpellLevel, int bXp = FALSE)
{
    NWNXPushObject(oCrafter);
    NWNXPushInt(nCasterLevel);
    NWNXPushInt(nSpellLevel);
    NWNXPushInt(bXp);
    NWNXCall("NWNX_OpenWinter", "AbolethGlyphCost");
    return NWNXPopInt();
}

// ---------------------------------------------------------------- auras, ranged true seeing, areas along a line (ApiLevel 8)

// Auras by feat (Draconomicon p.89-98): table fork_aura (Feat Aoe Feet Enter Heartbeat Exit Pnp) keeps an area of
// effect from vfx_persistent row Aoe on every creature with the feat, Feet ft. in radius; the creature's local
// OW_AURA_FEET_<row> overrides the radius (the awe aura's radius the dragon picks). Scripts run on entering, every
// round (heartbeat) and on leaving. It comes back after loading, area changes, rest, resurrection and dispelling.
// True seeing within a range (clear sight): the creature's local OW_TRUESIGHT (feet) or an effect tagged
// OW_TRUESIGHT_<feet> (TagEffect; goes with the effect).

// The area of effect row nRow's aura keeps on oCreature, or OBJECT_INVALID.
object OW_AuraAreaOfEffect(object oCreature, int nRow)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nRow);
    NWNXCall("NWNX_OpenWinter", "AuraAreaOfEffect");
    return NWNXPopObject();
}

// The radius in feet of row nRow's aura on oCreature (its OW_AURA_FEET_<row>, or the table's).
int OW_AuraFeet(object oCreature, int nRow)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nRow);
    NWNXCall("NWNX_OpenWinter", "AuraFeet");
    return NWNXPopInt();
}

// The feet of oCreature's ranged true seeing (0: none, or the old engine).
int OW_TrueSightFeet(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "TrueSightFeet");
    return NWNXPopInt();
}

// Whether oObserver sees oTarget as it is (true seeing, or ranged true seeing that reaches it): a mundane disguise
// fails (OW_DISG_ON). OW_YES, OW_NO, OW_OLD_ENGINE.
int OW_SeesTrueForm(object oObserver, object oTarget)
{
    NWNXPushObject(oObserver);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "SeesTrueForm");
    return NWNXPopInt();
}

// The nNth (from 0, nearest vFrom first) area of effect in oArea that the line from vFrom to vTo crosses, whose tag
// starts with sTag ("" any): a profane burst destroys the wall of force in its way (DestroyObject). OBJECT_INVALID
// when none, or on the old engine.
object OW_AreaOfEffectBetween(object oArea, vector vFrom, vector vTo, string sTag = "", int nNth = 0)
{
    NWNXPushObject(oArea);
    NWNXPushVector(vFrom);
    NWNXPushVector(vTo);
    NWNXPushString(sTag);
    NWNXPushInt(nNth);
    NWNXCall("NWNX_OpenWinter", "AreaOfEffectBetween");
    return NWNXPopObject();
}

// ---------------------------------------------------------------- the kensai's oath (ApiLevel 8)
// Complete Warrior p.50-51: under the PnP rules a kensai who stops being lawful, gives away or sells its signature
// weapon (OW_ON_KENSAI_FORSAKE first, which may skip it), or breaks its oath of service (the script's judgement)
// loses every kensai ability and kensai levels until an atonement lands on it. The classic rules look at alignment only.

// OW_YES when oCreature's broken oath waits for an atonement, OW_NO when not, OW_OLD_ENGINE.
int OW_KensaiOathBroken(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "KensaiOathBroken");
    return NWNXPopInt();
}

// Breaks oCreature's kensai oath (an oath of service broken, a signature weapon dropped and left behind). OW_YES done,
// OW_NO under the classic rules or when broken already, OW_OLD_ENGINE.
int OW_KensaiBreakOath(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "KensaiBreakOath");
    return NWNXPopInt();
}

// Ends oCreature's broken oath as an atonement does (the engine does it itself when a spell labelled Atonement from a
// caster of its alignment lands on it). OW_YES done, OW_NO nothing was broken, OW_OLD_ENGINE.
int OW_KensaiAtone(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "KensaiAtone");
    return NWNXPopInt();
}

// ---------------------------------------------------------------------------------------------------------------
// psionic senses (ApiLevel 8)
// 接口 175. An effect tagged OW_ENERGY_STRIKE_<DAMAGE_TYPE_*> on a creature energizes its natural weapons (claw of
// energy): +1d6 of that energy a hit, and 1d10 / 2d10 / 3d10 more on a critical hit (x2 / x3 / x4). The weapon item's
// local int OW_ENERGY_STRIKE (= the damage type) does the same for that weapon. The newest such effect counts.
// The creature's local int OW_STEADFAST_SIGHT, or an effect tagged OW_STEADFAST_SIGHT: immune to figments and glamers
// (invisibility, concealment from illusion spells). Negative levels on a psionic creature (tabletop rules) take one
// known power each from its highest level, with that power's cost from its maximum power points.

// Whether oCreature's sight is immune to figments and glamers (steadfast perception). OW_YES, OW_NO, OW_OLD_ENGINE.
int OW_SteadfastSight(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "SteadfastSight");
    return NWNXPopInt();
}

// Whether a negative level has taken power nSpell (spells.2da row) from oCreature for now. OW_YES, OW_NO, OW_OLD_ENGINE.
int OW_PsionicPowerLost(object oCreature, int nSpell)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nSpell);
    NWNXCall("NWNX_OpenWinter", "PsionicPowerLost");
    return NWNXPopInt();
}

// ---------------------------------------------------------------------------------------------------------------
// remote viewing, creatures known (ApiLevel 8)
// 接口 196. OW_ViewFrom puts an unseen, untouchable sensor (tag OW_VIEW_SENSOR) at a spot or on a creature and gives the
// player control of it, as of a possessed familiar: the camera, sight and hearing go there (another area too), the body
// stays put. On a creature the sensor keeps to it. The view ends when the time is up, by OW_ViewEnd, when the player lets
// go, when the body is hurt, dies or leaves, or when the creature viewed is gone; then the NWNX event OW_ON_VIEW_END runs
// on the body (SENSOR, SUBJECT, REASON: time, ended, released, gone, body, replaced). Powers with fork_powers Remote = 1
// may be manifested by the sensor from where it is, out of the body's power points; their scripts run on the sensor.
// A player's character notes the creatures it sees (through its sensor too) for powers and spells that reach a
// creature it knows: the OW_KnownCreature* functions, and the creature-pick request in the spellbook.

// Starts oCreature (a player's own character) viewing from oSubject (OBJECT_INVALID: from lAt) for fSeconds (0.0:
// until ended). The sensor, or OBJECT_INVALID when it can't (or on the old engine).
object OW_ViewFrom(object oCreature, object oSubject, location lAt, float fSeconds = 0.0)
{
    NWNXPushObject(oCreature);
    NWNXPushObject(oSubject);
    NWNXPushLocation(lAt);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "ViewFrom");
    return NWNXPopObject();
}

// Ends the view of a body (or of the body a sensor belongs to). OW_YES when one ended, OW_NO, OW_OLD_ENGINE.
int OW_ViewEnd(object oBodyOrSensor)
{
    NWNXPushObject(oBodyOrSensor);
    NWNXCall("NWNX_OpenWinter", "ViewEnd");
    return NWNXPopInt();
}

// 接口 313 (XPH Remote Viewing). Lets the view of a body attempt one power through the sensor: any power the body knows,
// at nCostFactor times the points (still within the manifester level), with the body's Concentration check against
// nConcentrationDC + the power's level. Manifested or not, the view then ends (OW_ON_VIEW_END, REASON manifested).
// OW_YES, OW_NO when there is no view, OW_OLD_ENGINE.
int OW_ViewManifest(object oBodyOrSensor, int nConcentrationDC = 20, int nCostFactor = 2)
{
    NWNXPushObject(oBodyOrSensor);
    NWNXPushInt(nConcentrationDC);
    NWNXPushInt(nCostFactor);
    NWNXCall("NWNX_OpenWinter", "ViewManifest");
    return NWNXPopInt();
}

// The body a sensor belongs to; OBJECT_INVALID for anything else.
object OW_ViewBody(object oSensor)
{
    NWNXPushObject(oSensor);
    NWNXCall("NWNX_OpenWinter", "ViewBody");
    return NWNXPopObject();
}

// The sensor a body is viewing through; OBJECT_INVALID for none.
object OW_ViewSensor(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ViewSensor");
    return NWNXPopObject();
}

// 接口 312-315. Looking from afar: the NWNX event OW_ON_SCRY runs on what is looked at (the creature or object; the
// area for a bare spot) and on every creature whose local int OW_SCRY_WATCH (feet) reaches the spot (VIEWER, TARGET,
// SENSOR, SPELL_ID, KIND: view or script, AREA, POS_X, POS_Y, POS_Z); skipping it stops the scrying. OW_ViewFrom raises
// it itself. Only creatures with True Seeing or See Invisibility perceive a sensor. NUI windows made on the body or the
// sensor work during a view (and a possession); those on the sensor close when it ends.

// For a scrying of your own that uses no sensor: raises OW_ON_SCRY. TRUE when a handler stopped it (then give up).
int OW_NotifyScry(object oViewer, object oTarget, location lAt, int nSpell = -1)
{
    NWNXPushObject(oViewer);
    NWNXPushObject(oTarget);
    NWNXPushLocation(lAt);
    NWNXPushInt(nSpell);
    NWNXCall("NWNX_OpenWinter", "NotifyScry");
    return NWNXPopInt();
}

// What can be done to the sensor of a view (call after OW_ViewFrom). nNoticeDC above 0: each creature with
// Intelligence 12 or more within 40 ft. rolls an Intelligence check against it once (on success: local object
// OW_NOTICED_SENSOR and the NWNX event OW_ON_SENSOR_NOTICED on it, SENSOR). nCasterLevel above 0: dispelling the
// magical effect of nSpell on the sensor ends the view (REASON dispelled). nHitPoints above 0: the sensor is no longer
// ethereal and that much damage ends the view (REASON destroyed). OW_YES, OW_NO (no view), OW_OLD_ENGINE.
int OW_ViewSensorSet(object oBodyOrSensor, int nNoticeDC = 20, int nSpell = -1, int nCasterLevel = 0, int nHitPoints = 0)
{
    NWNXPushObject(oBodyOrSensor);
    NWNXPushInt(nNoticeDC);
    NWNXPushInt(nSpell);
    NWNXPushInt(nCasterLevel);
    NWNXPushInt(nHitPoints);
    NWNXCall("NWNX_OpenWinter", "ViewSensorSet");
    return NWNXPopInt();
}

// 接口 520 (XPH Remote Viewing). The other way to notice a sensor, instead of OW_ViewSensorSet's Intelligence check (the last one
// called counts): any creature within 120 ft. rolls Spot (d20 + Spot, 1 less per 10 ft.) once against the sensor's Hide (d20 + its
// Hide + nHideStill while what it watches holds still, nHideMoving while it moves, for 2 seconds after it last did); winners notice it as
// there (OW_NOTICED_SENSOR, OW_ON_SENSOR_NOTICED). OW_YES, OW_NO (no view), OW_OLD_ENGINE.
int OW_ViewSensorSpot(object oBodyOrSensor, int nHideStill = 40, int nHideMoving = 20)
{
    NWNXPushObject(oBodyOrSensor);
    NWNXPushInt(nHideStill);
    NWNXPushInt(nHideMoving);
    NWNXCall("NWNX_OpenWinter", "ViewSensorSpot");
    return NWNXPopInt();
}

// 接口 517 (XPH Clairvoyant Sense, Remote Viewing). Call after OW_ViewFrom: nOn 1 = the view gives only sight and hearing
// (blindsight, blindsense, tremorsense and the other special senses of the body get nothing through the sensor), 0 = all
// the senses the sensor has. OW_YES, OW_NO (no view), OW_OLD_ENGINE.
int OW_ViewSightOnly(object oBodyOrSensor, int nOn = 1)
{
    NWNXPushObject(oBodyOrSensor);
    NWNXPushInt(nOn);
    NWNXCall("NWNX_OpenWinter", "ViewSightOnly");
    return NWNXPopInt();
}

// 接口 319. Items tied to a creature (kept on the item, saved with it).
const int OW_LINK_LIKENESS = 1;     // a portrait or picture of it
const int OW_LINK_POSSESSION = 2;   // something it owned or wore
const int OW_LINK_BODY = 3;         // a part of its body: hair, nails ...

// Ties oItem to oCreature (nKind: OW_LINK_*; 0 unties). OW_YES, OW_NO, OW_OLD_ENGINE.
int OW_ItemLinkSet(object oItem, object oCreature, int nKind)
{
    NWNXPushObject(oItem);
    NWNXPushObject(oCreature);
    NWNXPushInt(nKind);
    NWNXCall("NWNX_OpenWinter", "ItemLinkSet");
    return NWNXPopInt();
}

// The creature oItem is tied to; OBJECT_INVALID when none or not in the module.
object OW_ItemLinkCreature(object oItem)
{
    NWNXPushObject(oItem);
    NWNXCall("NWNX_OpenWinter", "ItemLinkCreature");
    return NWNXPopObject();
}

// How oItemOrHolder is tied to oCreature: for an item its own tie, for a creature the closest among what it carries and
// wears. OW_LINK_* or 0.
int OW_ItemLinkKind(object oItemOrHolder, object oCreature)
{
    NWNXPushObject(oItemOrHolder);
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ItemLinkKind");
    return NWNXPopInt();
}

// 接口 318. Wind that tells only on ranged weapon attacks (DMG: strong -2, severe -4, windstorm and worse impossible).
const int OW_WIND_IMPOSSIBLE = -1;

// e carries the wind: ranged weapon attacks by or at its holder take nWind off the attack roll, or with
// OW_WIND_IMPOSSIBLE miss (0 unmarks). For a whole area set its local int OW_RANGED_WIND the same way. Winds don't add
// up. Saved with the effect. On an old engine e comes back as it was.
effect OW_EffectRangedWind(effect e, int nWind)
{
    NWNXPushEffect(e);
    NWNXPushInt(nWind);
    NWNXCall("NWNX_OpenWinter", "MarkRangedWind");
    if (NWNXPopInt() != OW_YES) return e;
    return NWNXPopEffect();
}

// Creatures a character knows of (kept on the creature, saved with it).
// nWhat: 0 count, 1 add, 2 remove, 3 pick, 4 the picked one.
void OW_KnownCreature_(object oCreature, int nWhat, int nIndex, object oTarget)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nWhat);
    NWNXPushInt(nIndex);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "KnownCreature");
}

int OW_KnownCreatureNumber_(object oCreature, int nWhat, int nIndex, object oTarget)
{
    OW_KnownCreature_(oCreature, nWhat, nIndex, oTarget);
    if (NWNXPopInt() != OW_YES) return -1;
    return NWNXPopInt();
}

// How many creatures oCreature knows of.
int OW_KnownCreatureCount(object oCreature) { return OW_KnownCreatureNumber_(oCreature, 0, -1, OBJECT_INVALID); }
// Notes oTarget (one already known is brought up to date). Its index, or -1.
int OW_KnownCreatureAdd(object oCreature, object oTarget) { return OW_KnownCreatureNumber_(oCreature, 1, -1, oTarget); }
// Forgets one. TRUE when there was one.
int OW_KnownCreatureRemove(object oCreature, int nIndex) { return OW_KnownCreatureNumber_(oCreature, 2, nIndex, OBJECT_INVALID) == 1; }
// Chooses the creature a spell or power reaches (what the creature-pick request does for a player). TRUE when there is one.
int OW_KnownCreaturePick(object oCreature, int nIndex) { return OW_KnownCreatureNumber_(oCreature, 3, nIndex, OBJECT_INVALID) == 1; }
// The chosen one's index; -1 for none.
int OW_KnownCreaturePicked(object oCreature) { return OW_KnownCreatureNumber_(oCreature, 4, -1, OBJECT_INVALID); }

// A known creature's name ("" for none). nIndex -1: the chosen one.
string OW_KnownCreatureName(object oCreature, int nIndex = -1)
{
    OW_KnownCreature_(oCreature, nIndex < 0 ? 4 : 0, nIndex, OBJECT_INVALID);
    if (NWNXPopInt() != OW_YES) return "";
    NWNXPopInt();
    return NWNXPopString();
}

// The creature a known one stands for in this module (the same one, else the first of that tag and name);
// OBJECT_INVALID when none. nIndex -1: the chosen one.
object OW_KnownCreatureObject(object oCreature, int nIndex = -1)
{
    OW_KnownCreature_(oCreature, nIndex < 0 ? 4 : 0, nIndex, OBJECT_INVALID);
    if (NWNXPopInt() != OW_YES) return OBJECT_INVALID;
    NWNXPopInt();
    NWNXPopString();
    return NWNXPopObject();
}

// ---------------------------------------------------------------------------------------------------------------
// time since death (ApiLevel 8)
// 接口 197. A creature that dies gets the local float OW_DIED_AT (the game time, seconds).

// Whole rounds (6 seconds) since oCreature died; -1 when it is alive, has no time of death, or on the old engine.
int OW_DeadRounds(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "DeadRounds");
    if (NWNXPopInt() != OW_YES) return -1;
    return NWNXPopInt();
}

// ---------------------------------------------------------------------------------------------------------------
// initiative bonus effects (ApiLevel 8)
// 接口 202. Bonuses of one type don't stack (the highest counts); untyped, circumstance and every penalty add up.

const int OW_BONUS_UNTYPED      = 0;
const int OW_BONUS_MORALE       = 1;
const int OW_BONUS_INSIGHT      = 2;
const int OW_BONUS_LUCK         = 3;
const int OW_BONUS_COMPETENCE   = 4;
const int OW_BONUS_ENHANCEMENT  = 5;
const int OW_BONUS_CIRCUMSTANCE = 6;
const int OW_BONUS_SACRED       = 7;
const int OW_BONUS_PROFANE      = 8;

// An effect that shows nothing and adds nBonus (a penalty when negative) to its creature's initiative while it
// lasts. On the old engine: an effect that does nothing.
effect OW_EffectInitiative(int nBonus, int nType = OW_BONUS_UNTYPED)
{
    NWNXPushInt(nBonus);
    NWNXPushInt(nType);
    NWNXCall("NWNX_OpenWinter", "EffectInitiative");
    if (NWNXPopInt() != OW_YES) return EffectVisualEffect(VFX_NONE);
    return NWNXPopEffect();
}

// ---------------------------------------------------------------------------------------------------------------
// one-time bonuses that last a while (ApiLevel 8)
// 接口 219 (CPsi Soul of War). Both effects show nothing; apply them with a duration, on their own (not linked): once
// used, the effect is removed. On the old engine: effects that do nothing.

// Once while it lasts: nBonus on a saving throw. Used only on a save that failed and that nBonus turns into a success
// (not on a natural 1), as if the creature had picked that save; of several, the smallest that is enough.
effect OW_EffectSaveOnce(int nBonus)
{
    NWNXPushInt(nBonus);
    NWNXCall("NWNX_OpenWinter", "EffectSaveOnce");
    if (NWNXPopInt() != OW_YES) return EffectVisualEffect(VFX_NONE);
    return NWNXPopEffect();
}

// Once while it lasts: a critical threat confirmed without the confirmation roll. Used only when the roll failed and
// the target can be critically hit.
effect OW_EffectConfirmOnce()
{
    NWNXCall("NWNX_OpenWinter", "EffectConfirmOnce");
    if (NWNXPopInt() != OW_YES) return EffectVisualEffect(VFX_NONE);
    return NWNXPopEffect();
}

// ---------------------------------------------------------------------------------------------------------------
// more or fewer dice on the next energy ability (ApiLevel 8)
// 接口 224 (CPsi Energy Manipulation). An effect that shows nothing: the next spell, power or breath dealing cold,
// electricity, fire or sonic damage with dice gets nDice more (negative: fewer; 5 of 10 dice takes half off). With
// fRange 0 it is the next one of the creature the effect is on; with a range (metres), of any creature that close to
// the effect's bearer when the damage comes. The first such ability uses it up, on every target it hits. A creature
// hostile to the bearer with spell resistance is first checked against the effect's caster level. Variable damage is
// what the ability's script rolled (d2-d12); damage with no dice rolled for it is left alone. On the old engine: an
// effect that does nothing.
effect OW_EffectEnergyDice(int nDice, float fRange = 0.0, int bWaiting = FALSE)
{
    NWNXPushInt(nDice);
    NWNXPushFloat(fRange);
    NWNXPushInt(bWaiting);
    NWNXCall("NWNX_OpenWinter", "EffectEnergyDice");
    if (NWNXPopInt() != OW_YES) return EffectVisualEffect(VFX_NONE);
    return NWNXPopEffect();
}

// ---------------------------------------------------------------------------------------------------------------
// the next variable effect on oneself at its minimum (ApiLevel 10)
// 接口 236 (CPsi Energy Dampening). An effect that shows nothing: the next spell or power whose damage or healing lands
// on the creature it is on has every die its script rolled (d2-d12) count as 1 there (a 5d6 ray deals 5); all of that
// spell's damage and healing on the creature in the same cast is minimized, then the effect is gone. Only that
// creature: the spell's other targets roll as usual. Damage made without dice is left alone. Apply it on its own,
// temporary, for as long as it should wait (until the end of your next turn: 12 seconds). On the old engine: an
// effect that does nothing.
// Request 565 item 8: nFeet above 0 makes the same cast's dice minimum for every creature within nFeet of the bearer too.
effect OW_EffectMinimizeNext(int nFeet = 0)
{
    NWNXPushInt(nFeet);
    NWNXCall("NWNX_OpenWinter", "EffectMinimizeNext");
    if (NWNXPopInt() != OW_YES) return EffectVisualEffect(VFX_NONE);
    return NWNXPopEffect();
}

// ---------------------------------------------------------------------------------------------------------------
// an effect only against one creature (ApiLevel 10)
// 接口 261 (CPsi Attraction and other charms: Bluff, Diplomacy, Intimidate and Sense Motive bonuses only toward the
// creature charmed). Every part of e that VersusRacialTypeEffect would take (skills, saves, attack, damage, AC,
// concealment, immunity...) then counts only where oTarget is the other side, as a race versus does, and not in the
// plain rank. Skill checks take the other side from the script asking: GetIsSkillSuccessful's OBJECT_SELF (a
// conversation's speaker). Kept in saves. OBJECT_INVALID: against anyone again. On an old engine e comes back as it was.
effect OW_VersusCreature(effect e, object oTarget)
{
    NWNXPushEffect(e);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "VersusCreature");
    if (NWNXPopInt() != OW_YES) return e;
    return NWNXPopEffect();
}

// 接口 304: the wind a script set on oArea (SetAreaWind): the direction it blows toward, as long as its magnitude.
// [0,0,0] where none was set (the wind power of an area file has no direction), and on an engine without it.
vector OW_AreaWind(object oArea)
{
    NWNXPushObject(oArea);
    NWNXCall("NWNX_Area", "GetAreaWind");
    NWNXPopFloat();                         // pitch
    NWNXPopFloat();                         // yaw
    float fMagnitude = NWNXPopFloat();
    vector vDirection = NWNXPopVector();
    return VectorNormalize(vDirection) * fMagnitude;
}

// 接口 323 (DMG Table 3-24 Wind Effects): what a wind of nForce does to oCreature, by the size the wind takes it as
// (its int local OW_WIND_SIZE: that many sizes smaller; OW_WIND_BLOWN not 0: blown away by any wind strong or worse).
// Returns OW_WIND_NONE, OW_WIND_CHECKED, OW_WIND_KNOCKED_DOWN or OW_WIND_BLOWN_AWAY. OW_WindSaveDC gives the Fortitude DC.
const int OW_WIND_LIGHT = 0;
const int OW_WIND_MODERATE = 1;
const int OW_WIND_STRONG = 2;
const int OW_WIND_SEVERE = 3;
const int OW_WIND_WINDSTORM = 4;
const int OW_WIND_HURRICANE = 5;
const int OW_WIND_TORNADO = 6;
const int OW_WIND_NONE = 0;
const int OW_WIND_CHECKED = 1;
const int OW_WIND_KNOCKED_DOWN = 2;
const int OW_WIND_BLOWN_AWAY = 3;

int OW_WindEffect(object oCreature, int nForce)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nForce);
    NWNXCall("NWNX_OpenWinter", "WindEffect");
    NWNXPopInt();                           // the Fortitude DC
    return NWNXPopInt();
}

int OW_WindSaveDC(int nForce)
{
    if (nForce < OW_WIND_STRONG) return 0;
    if (nForce == OW_WIND_STRONG) return 10;
    if (nForce == OW_WIND_SEVERE) return 15;
    if (nForce == OW_WIND_WINDSTORM) return 18;
    if (nForce == OW_WIND_HURRICANE) return 20;
    return 30;
}

// 接口 330 (DMG: the Ethereal Plane and the Plane of Shadow lie over the Material Plane): the layer of its area oCreature
// is on. Tabletop rules with the plane traits on; otherwise everything is material. Only the same layer can be attacked,
// aimed at, bumped or picked up (force spells from the material reach the ethereal); the ethereal see the material 60 ft
// around and walk through its walls and doors, the shadow layer sees it, the material one sees an ethereal creature only
// with see-ethereal. OW_PlaneLayerSet returns OW_YES, 0 for a layer that doesn't exist.
const int OW_PLANE_LAYER_MATERIAL = 0;
const int OW_PLANE_LAYER_ETHEREAL = 1;
const int OW_PLANE_LAYER_SHADOW = 2;
const int OW_PLANE_LAYER_FORCE = 3;   // things only: a force effect, on every layer, stops the ethereal

int OW_PlaneLayerSet(object oCreature, int nLayer)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nLayer);
    NWNXCall("NWNX_OpenWinter", "PlaneLayerSet");
    return NWNXPopInt();
}

int OW_PlaneLayerGet(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "PlaneLayerGet");
    return NWNXPopInt();
}

// 接口 302 (XPH Body Equilibrium): e's holder walks on deep water: at its walking speed and in its walking motion, no
// Swim check, drawn on the surface; saved with the effect. One that can't swim and loses it over deep water is put on
// the nearest ground. bOn FALSE unmarks. For a lasting one set the creature's int local OW_WATERWALK instead. On an
// old engine e comes back as it was (OW_SWIM still gets it across, swimming).
effect OW_EffectWaterWalk(effect e, int bOn = TRUE)
{
    NWNXPushEffect(e);
    NWNXPushInt(bOn);
    NWNXCall("NWNX_OpenWinter", "MarkWaterWalk");
    if (NWNXPopInt() != OW_YES) return e;
    return NWNXPopEffect();
}

// 接口 287 (XPH Cloud Mind): an effect for the observer: while on it, none of its senses reaches oUnseen (sight,
// hearing, blindsense, blindsight, scent, tremorsense), it can't attack it or cast at it, and a player observer isn't
// shown it. Apply it to the observer (one per observer for the mass version); it ends like any effect and is saved.
// Others perceive oUnseen as before; areas of effect still catch it. On an old engine: an effect that does nothing.
effect OW_EffectUnaware(object oUnseen)
{
    effect eMark = EffectVisualEffect(VFX_DUR_CESSATE_NEUTRAL);
    NWNXPushEffect(eMark);
    NWNXPushObject(oUnseen);
    NWNXCall("NWNX_OpenWinter", "MarkUnaware");
    if (NWNXPopInt() != OW_YES) return eMark;
    return NWNXPopEffect();
}

// ---------------------------------------------------------------------------------------------------------------
// damage scripts, covering one-time rerolls and bonuses, lost levels (ApiLevel 10)
// 接口 300. Attaches the script sScript to oObject under sTag, to run when it is about to be damaged, besides any
// NWNX_Damage script (read and change the damage with NWNX_Damage_GetDamageEventData / SetDamageEventData). The same
// tag again replaces its script. Saved with the object. Neither text may hold ';' or '='. OW_YES / OW_NO / old engine.
int OW_AddDamageScript(object oObject, string sTag, string sScript);

// Takes the script attached under sTag off oObject. OW_YES, OW_NO (none had that tag), or the old engine.
int OW_RemoveDamageScript(object oObject, string sTag);

// 接口 345 (psionic disciplines: Guardian, Judgment, Consumption; tabletop and classic). Like OW_AddDamageScript but for the
// creatures NEAR a victim: sScript runs, with oCreature as OBJECT_SELF, when another creature within
// OW_NEAR_DAMAGE_RANGE (a float local in metres, default 3.0) is about to be hurt. It sees the victim's damage event
// (NWNX_Damage_GetDamageEventData / SetDamageEventData: what is left is what the victim takes) after the victim's own scripts.
// While it runs the local objects OW_NEAR_VICTIM (who is hurt) and OW_NEAR_DAMAGER (by whom) are set on oCreature; the script
// decides for itself who counts as an ally (GetIsFriend) and spends the immediate action (OW_SpendAction). Same tag again
// replaces; saved with the creature. OW_YES / OW_NO / old engine.
int OW_AddNearDamageScript(object oCreature, string sTag, string sScript);
int OW_RemoveNearDamageScript(object oCreature, string sTag);

// 接口 293. Effects that show nothing, applied with a duration and on their own (not linked). nKinds adds up: 1 attack
// rolls, 2 saving throws, 8 skill checks, 16 ability checks. Whichever of those comes first spends the effect.
// One reroll, of the first such roll that fails; the new roll stands.
effect OW_EffectRerollOnce(int nKinds);

// nBonus once, on the first such roll that fails and that nBonus turns into a success (not an attack or save on a 1).
effect OW_EffectBonusOnce(int nBonus, int nKinds);
// Add to nKinds of OW_EffectBonusOnce: use it on the next covered roll whatever the result (default: only on one it turns into a success).
const int OW_ONCE_ALWAYS = 32;
// Add to nKinds (request 747, guidance): never used by itself; the bearer declares it before a roll (the button on its status row, or
// OW_DeclareBonusOnce: 1 declare, 0 take back; returns the bonus, 0 none held), then it goes to the next covered roll.
const int OW_ONCE_DECLARE = 256;
int OW_DeclareBonusOnce(object oCreature, int bOn = TRUE);

// For a roll a script makes itself (an ability check) that failed: OW_YES when a reroll covering nKind is on
// oCreature; it is spent, roll again.
int OW_TakeRerollOnce(object oCreature, int nKind);

// The same for a bonus: the roll fell nShortBy short; returns the bonus that makes it (now spent), or 0.
int OW_TakeBonusOnce(object oCreature, int nKind, int nShortBy);

// 接口 308. How many levels oCreature has lost for good (a failed save against a negative level) and not had back,
// counting those no older than nWithinHours game hours (0: any). 0 on the old engine.
int OW_LostLevels(object oCreature, int nWithinHours = 0);

// Gives back the experience of the latest such loss within nWithinHours and forgets it; returns the experience
// given (the level is taken again by levelling up), 0 when there is none.
int OW_RestoreLostLevel(object oCreature, int nWithinHours = 0);

// ---------------------------------------------------------------------------------------------------------------
// forms (接口 363; fork_form.2da; tabletop rules)
// Puts oCreature into the form sLabel (fork_form Label; "" its normal shape): Mode poly is an EffectPolymorph of the
// polymorph.2da row Poly, Mode keep keeps gear and casting and changes only the looks and effects. The form's effects are
// tagged OW_FORM_<Label> and go with it; its Specials, Cast, Gear and Control cells are in the creature locals
// OW_FORM_SPECIALS, OW_FORM_CAST, OW_FORM_GEAR, OW_FORM_CONTROL. race_skin runs afterwards with oCreature as OBJECT_SELF;
// OW_ON_FORM_BEFORE (skip it and nothing changes) and OW_ON_FORM_AFTER carry FORM and FROM. Returns 1 done, 0 not a
// creature or an old engine, -1 no such form, -2 it is in it already, -5 classic rules, -6 a script skipped it.
int OW_ShiftForm(object oCreature, string sLabel);

// The label of the form oCreature is in ("" none; the creature local string OW_FORM).
string OW_GetForm(object oCreature);

// 612: the labels (";" between) of every form oCreature may take now: its templates' Forms, and each form's Variant and
// Req cells (the wild shape variants' forms, a level each). ShiftForm answers -4 for a form the creature is not qualified for.
string OW_FormsAvailable(object oCreature);

// ---------------------------------------------------------------------------------------------------------------
// the journey through the Astral Plane (接口 597 item 13; XPH Astral Caravan; tabletop rules)
// The leader begins a journey with the creatures that carry the creature int OW_ASTRAL_TRAVELER = 1 and hold hands with it
// (nFlags 1: the membrane, no hand-holding, speed 40, a check each 12 hours). Moving everyone to the Astral Plane and to the
// destination is the module's (OW_PlaneTravel). The engine keeps the chain (2 rounds apart: stranded), a Knowledge (Planes)
// check against DC 20 (creature int OW_ASTRAL_DC) + nModifier every 24 hours (6 passes in 12 days: arrived, 10-1000 miles off,
// the leader's int OW_ASTRAL_MILES), and the travelers' ints OW_ASTRAL_SPEED (feet) and OW_ASTRAL_CORD. When it ends the module
// script named by the module string OW_ON_ASTRAL_END runs with the leader as OBJECT_SELF; its string OW_ASTRAL_RESULT says
// arrived, stranded or the text OW_AstralEnd was given. Returns 1 begun, -2 already on a journey, -3 classic rules, -4 bad.
int OW_AstralBegin(object oLeader, int nFlags = 0, int nModifier = 0);
// Ends the leader's journey with that result text; 1, or 0 when it had none.
int OW_AstralEnd(object oLeader, string sResult = "dismissed");
// The passes in the last 12 days (-1 on no journey); the creatures on the journey, the leader first.
int OW_AstralProgress(object oLeader);
int OW_AstralMemberCount(object oLeader);
object OW_AstralMember(object oLeader, int nIndex);
// Request 642 (tabletop rules). A polymorph into the creature blueprint sResRef: its Strength, Dexterity, Constitution, natural
// armour, looks, size, type, sound set and creature weapons; an EffectPolymorph like any other (gear is put away). nMaxHD 0 = any;
// fSeconds 0 = until removed. 0 done, 1 classic rules, 2 no such creature, 3 too many hit dice, 4 not allowed.
// Request 669: oCreature uses the rune circle it stands in: "gnomecharm" (oTarget), "goliathword" (oTarget in another circle
// of words, sMessage) or "reply" (sMessage, back to whoever sent the last word). "" done, else why not.
string OW_RuneCircleUse(object oCreature, string sAbility, object oTarget = OBJECT_INVALID, string sMessage = "");
// Request 690: opens oPC's enchanting page for one wish (no feat, spells, gold or days; twice the experience and 5000 more).
// nCasterLevel 0: the running spell's. Don't charge the spell's experience yourself. TRUE when it opened.
int OW_WishEnchant(object oPC, int nCasterLevel = 0, int bBasePaid = FALSE);
// (request 747) bBasePaid TRUE: the 5000 was paid already (a scroll of wish), so only twice the work's experience is taken.
// Request 657: changing shape by a fork_shiftprofile row ("wild", "changeshape" ...) into a creature blueprint, for fSeconds
// (0: until changed back). nKeepGear chooses for a profile whose gear is chosen. 0 done, 1 not the new system or classic,
// 2 no such blueprint, 3 no such profile, 4 refused, 5 an OW_ON_SHIFT_BEFORE script skipped it.
int OW_ShiftTo(object oCreature, string sResRef, string sProfile, float fSeconds = 0.0, int nKeepGear = FALSE);
// Request 658: oCreature's own change into a form: checks it may (fork_shiftlimit, Hit Dice, size, type), pays a daily use
// and changes. "" done, else why not (text for the player).
string OW_ShiftUse(object oCreature, string sResRef, string sProfile, int nKeepGear = FALSE);
// Remembers oTarget's form for sProfile in oCreature's list. "" done, else why not.
string OW_ShiftLearn(object oCreature, object oTarget, string sProfile);
// Takes the creature's own shape again; FALSE when it had not changed this way.
int OW_ShiftBack(object oCreature);
// "profile|blueprint" while changed, else "".
string OW_ShiftCurrent(object oCreature);
int OW_PolymorphAs(object oCreature, string sResRef, int nMaxHD = 15, float fSeconds = 0.0);
// A silver sword's blow on an astral traveller's silver cord, the damage rolled by the caller after its sunder attack: -1 no cord,
// 0 the hardness (10) took it, 1 damaged, 2 thrown back into its body (Fortitude 13), 3 severed (20 hit points): dead.
int OW_SilverCordHit(object oAttacker, object oTraveler, int nDamage);
// An effect that takes away its bearer's own noises: footsteps and voice.
effect OW_EffectMuteSounds();
// Request 650: the cognizance crystal oCreature pays its powers from (OBJECT_INVALID: none). 0 ready, 1 attuning (10 minutes), 2 not a crystal it carries.
int OW_PsiPoolSource(object oCreature, object oCrystal);
// Puts up to nPoints of oCreature's power points into the item's pool; returns how many went in.
int OW_PsiPoolCharge(object oCreature, object oItem, int nPoints);
// Request 654: shows the player the window of fork_choice picks due (or that may be made again); 0 when there is none.
int OW_ChoiceOpen(object oCreature);
// Request 665: dispel psionics as a burst around oSource (powers only, d20+nBonus, one on each creature); how many ended.
int OW_DispelPsionics(object oSource, float fRadius, int nBonus);
// Veils a placeable, door or item (request 677; PHB Veil on objects, tabletop rules): a placeable takes placeables.2da appearance nAppearance (-1 keeps its own), sName is its name ("" keeps it). One who examines
// or uses it gets one Will save (nDC) to see through, and then takes nDice d6 unless spell resistance holds against nCasterLevel. fSeconds 0: until OW_Unveil or a dispel. Returns 1 when veiled.
int OW_Veil(object oTarget, object oCaster, int nAppearance, string sName, int nDC, int nCasterLevel, int nDice, float fSeconds, int nSpell = -1);
int OW_Unveil(object oTarget);
int OW_SawThrough(object oViewer, object oTarget);
// Sends out an eye (nKind 0) or a hand (nKind 1) of oOwner's as a small creature the player may control (request 677; CM Crawling Eye, Disembodied Hand; tabletop rules). nAppearance -1: the owner's look, made small.
// Returns the part, or OBJECT_INVALID (one is out or growing back already, or the owner has no player).
object OW_SeverPart(object oOwner, int nKind, int nCasterLevel, int nAppearance = -1);
// What was picked for a fork_choice row, as "v,v" (empty: nothing).
string OW_ChoicePicked(object oCreature, string sLabel);

// ---------------------------------------------------------------------------------------------------------------
// shadow walk (接口 597 item 13; PHB Shadow Walk and its psionic version; tabletop rules)
// 1 when oCreature stands where the spell can be used (dim light or darker), else 0.
int OW_ShadowWalkReady(object oCreature);
// Where the party stands when the spell ends, aimed at lAimed: 1d10 x 100 feet off in a random horizontal direction; if that
// is no open ground another 1d10 x 1000 feet the same way; if still none, the nearest open ground to lAimed. oCreature's int
// OW_SHADOW_TIRED is 1 then: fatigue every traveller (OW_Fatigue). Travel in the plane is 50 miles an hour (wait for it with
// DelayCommand); the unwilling make a Will save (the script's). Invalid location for no creature or area.
location OW_ShadowWalkLand(object oCreature, location lAimed);
// What a traveller that lost the leader does: 1 wanders the Plane of Shadow, 2 falls back to the Material Plane.
int OW_ShadowWalkStray();

// forced landing and surfacing (接口 563 item 11; Mind Lock and the like)
// For fSeconds: a flier comes down and can not fly, a swimmer stays at the surface (swims on, never goes under, breath starts over). 0 or less lets it go; a
// longer hold already on stays. Ends by itself. 1 done, 0 no creature.
int OW_ForceGround(object oCreature, float fSeconds);
// 1 while a forced hold is on oCreature.
int OW_GroundHeld(object oCreature);
// things out of the time stream (接口 577 item 2; an item on the ground or a placeable up to nMaxPounds, 300 by default)
// Takes oObject out for fSeconds: nobody sees it (not sent to clients) or touches it (no pick-up, use, attack, spell), a placeable no longer blocks
// walkers; back in place when the time is up (it stays in its area and is saved with it). A placeable has no weight of its own: set its int
// OW_WEIGHT_LB (pounds), one without it is too heavy. 1 done, -1 not an item on the ground or placeable, -2 too heavy / no weight / static, -3 no time.
int OW_OutOfTime(object oObject, float fSeconds, int nMaxPounds = 300);
// Puts it back now: 1 when it was out.
int OW_BackInTime(object oObject);
// The seconds still left out of the time stream (0 when it is not).
float OW_OutOfTimeLeft(object oObject);
// incorporeal for a while (接口 626; MM p.310, tabletop rules)
// Makes oCreature incorporeal for fSeconds (as OW_INCORPOREAL 1, which it gives back when the time is up: one that is incorporeal of its own stays so);
// a longer time already running stays; 0 or less ends it. 1 done, 0 no creature.
int OW_IncorporealFor(object oCreature, float fSeconds);
// The seconds left on that timer (0 when none).
float OW_IncorporealLeft(object oCreature);
// time on the road (接口 629; DMG p.164 Forced March; tabletop rules)
// The game seconds oCreature (a player) has spent moving on land since it last rested: not flying, swimming, burrowing or clinging; the count starts over
// after a rest. The same number is its int OW_WALKED_SECONDS. Whoever sets the Constitution checks reads it.
int OW_WalkedSeconds(object oCreature);
// a visible change around the caster (接口 564 item 12; Mind Blank and the like)
// The NWNX event OW_ON_VISIBLE_CHANGE runs on the one who made it (data: KIND "area" or "script", SPELL_ID, AREA, POS_X, POS_Y, POS_Z). The engine raises it
// when a creature makes an area of effect that is not hidden; this raises it for a change of a script's own (a conjured wall, a changed terrain). 1 raised.
int OW_NotifyVisibleChange(object oActor, location lAt, int nSpell = -1);
// how big a thing is (接口 564 item 13; Isolation's 2 cubic feet a level)
// oObject's volume in cubic feet: its int OW_VOLUME_CUFT, else fork_volume.2da (Type Item/Placeable/Door, Row = baseitems row or appearance row, Cuft); -1 when unknown.
int OW_ObjectVolume(object oObject);
// moving and resizing an area of effect already there (接口 565 item 9; Control Flames)
// Moves oAoE to lTo (the same area): 1 moved, -1 not an area of effect, -2 lTo is in another area. Who is in it is worked out again, the clients are told.
int OW_AreaOfEffectMove(object oAoE, location lTo);
// Sets a circle's radius (metres) or a rectangle's length and width; 0 or less keeps what it was. 1 done, -1 not an area of effect. Who is in it is worked out
// again; the look of a persistent visual effect is for the script to remake.
int OW_AreaOfEffectResize(object oAoE, float fRadiusMeters, float fLength = 0.0, float fWidth = 0.0);

// ---------------------------------------------------------------------------------------------------------------
// templates (接口 332; fork_template.2da; tabletop rules, the classic rules keep PRC8's templates.2da)
// Lays the template sLabel (fork_template Label) on oCreature: its ability changes, natural armour, damage reduction,
// resistances, immunities, spell resistance and feats, and the type it makes the creature. Returns 1 done, 0 not a
// creature or an old engine, -1 no such template, -2 it has it already, -3 it can't stand beside one it has, -4 not for
// its race or type, -5 classic rules, -6 a script skipped OW_ON_TEMPLATE_BEFORE (sent with TEMPLATE and ADDED, also
// when it is taken off: OW_ON_TEMPLATE_AFTER is where a looks script puts the appearance back). Its level adjustment
// is added to PRC's template_LA (experience and ECL).
int OW_ApplyTemplate(object oCreature, string sLabel);

// Takes the template off oCreature (its effects, the feats it gave, the type it made); 1 done, 0 it hadn't it.
int OW_RemoveTemplate(object oCreature, string sLabel);

// TRUE when oCreature has the template.
int OW_HasTemplate(object oCreature, string sLabel);

// What OW_ApplyTemplate would answer, without laying it on (1: it may take it).
int OW_CanTakeTemplate(object oCreature, string sLabel);

// The level adjustment of oCreature's templates (the engine's; PRC's own are in its template_LA).
int OW_GetTemplateLA(object oCreature);

// oCreature's templates, their labels separated by ";" (the creature local string OW_TEMPLATES).
string OW_GetTemplates(object oCreature);

// The templates oCreature may take, labels separated by ";": nKind 1 the inherited ones (for character creation), 0 any.
// Empty under the classic rules or with PRC8's templates chosen.
string OW_GetTemplatesFor(object oCreature, int nKind = 1);

// A template's level adjustment (0 no such template), and its name for a player (fork_template Name, else the label).
int OW_GetTemplateLevelAdjustment(string sLabel);
string OW_GetTemplateName(string sLabel);

// ---------------------------------------------------------------------------------------------------------------
// items that exist for a while (ApiLevel 8)
// 接口 225 (Minor/Major/True Creation, Summon Armor). Makes the item on oTarget as CreateItemOnObject does and puts on
// it a hidden temporary magical effect for fDuration seconds: when the effect goes (time up, dispelled, removed) the
// item is destroyed, wherever it is. Stores won't buy it. With fOffBody above 0 it also goes once it has been off its
// holder's body that long (Summon Armor: 12.0, two rounds); equip it with ActionEquipItem. Returns the item, or
// OBJECT_INVALID. On the old engine: a plain CreateItemOnObject that never goes.
object OW_CreateTempItem(object oTarget, string sResRef, float fDuration, int nStack = 1, float fOffBody = 0.0)
{
    NWNXPushObject(oTarget);
    NWNXPushString(sResRef);
    NWNXPushFloat(fDuration);
    NWNXPushInt(nStack);
    NWNXPushFloat(fOffBody);
    NWNXCall("NWNX_OpenWinter", "CreateTempItem");
    if (NWNXPopInt() != OW_YES) return CreateItemOnObject(sResRef, oTarget, nStack);
    return NWNXPopObject();
}

// ---------------------------------------------------------------------------------------------------------------
// undead traits as an effect (ApiLevel 8)
// 接口 222 (Stygian Veil and the like). An effect that shows nothing, giving a creature that isn't undead the parts of
// the undead traits that EffectImmunity doesn't cover (link those beside it: mind, poison, sleep, paralysis, stun,
// disease, death, critical hits, sneak attack, ability decrease, negative levels). nParts adds up the OW_UNDEAD_*
// below (0: all). Inversion leaves a creature undead by race to the scripts. On the old engine: an effect that does nothing.
const int OW_UNDEAD_FORTITUDE = 1;     // immune to whatever asks for a Fortitude save (the save comes back as 2, immune)
const int OW_UNDEAD_FATIGUE = 2;       // can't be fatigued or exhausted
const int OW_UNDEAD_NONLETHAL = 4;     // takes no nonlethal damage
const int OW_UNDEAD_NO_CON = 8;        // no Constitution bonus or penalty to hit points
const int OW_UNDEAD_INVERSION = 16;    // a spell's healing hurts (positive damage), negative damage heals
const int OW_UNDEAD_NO_BREATH = 32;    // doesn't breathe
const int OW_UNDEAD_ALL = 63;          // everything above except OW_UNDEAD_PHYSICAL
const int OW_UNDEAD_PHYSICAL = 64;     // no ability damage to Strength, Dexterity or Constitution (not part of OW_UNDEAD_ALL)

// Spell resistance nValue that counts only against spells and powers with one of the descriptor bits
// nDescriptors (prc_spells.2da Descriptor; mind-affecting is 65536). On the old engine: no effect.
effect OW_EffectSpellResistanceAgainst(int nValue, int nDescriptors)
{
    NWNXPushInt(nValue);
    NWNXPushInt(nDescriptors);
    NWNXCall("NWNX_OpenWinter", "EffectSpellResistanceAgainst");
    if (NWNXPopInt() != OW_YES) return EffectVisualEffect(VFX_NONE);
    return NWNXPopEffect();
}

effect OW_EffectUndeadTraits(int nParts = 0)
{
    NWNXPushInt(nParts);
    NWNXCall("NWNX_OpenWinter", "EffectUndeadTraits");
    if (NWNXPopInt() != OW_YES) return EffectVisualEffect(VFX_NONE);
    return NWNXPopEffect();
}

// TRUE if oCreature has nPart (an OW_UNDEAD_*, 0: any) of the undead traits: undead by race, or by such an effect.
// On the old engine: undead by race only.
int OW_HasUndeadTraits(object oCreature, int nPart = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nPart);
    NWNXCall("NWNX_OpenWinter", "UndeadTraits");
    if (NWNXPopInt() != OW_YES) return GetRacialType(oCreature) == RACIAL_TYPE_UNDEAD;
    return NWNXPopInt();
}

// 接口 229：这里能不能制造或召唤不死生物（祝圣术范围、未被亵渎压住的崇圣存在 20 尺内）。旧引擎回 FALSE。
int OW_UndeadCreationBlocked(location lAt)
{
    NWNXPushLocation(lAt);
    NWNXCall("NWNX_OpenWinter", "UndeadCreationBlocked");
    if (NWNXPopInt() != OW_YES) return FALSE;
    return NWNXPopInt();
}

// ---------------------------------------------------------------------------------------------------------------
// soul bind (ApiLevel 8)
// 接口 205. A corpse with the local int OW_SOUL_BOUND 1 and the local object OW_SOUL_GEM (an item) can't be raised
// (every EffectResurrection fails, the Respawn button refuses) until the gem is gone, or - when bound through
// OW_SoulBind - the effect it put on the gem is dispelled. Freed, the corpse's two locals are cleared; it stays dead.

// Holds oCorpse's soul in oGem: sets both locals and puts on the gem a permanent magical effect that shows nothing,
// with eSpell's caster level and spell (any effect the spell script made), which Dispel Magic on the gem removes.
// TRUE when bound. On the old engine: only the two locals.
int OW_SoulBind(object oCorpse, object oGem, effect eSpell)
{
    NWNXPushObject(oCorpse);
    NWNXPushObject(oGem);
    NWNXPushEffect(eSpell);
    NWNXCall("NWNX_OpenWinter", "SoulBind");
    if (NWNXPopInt() != OW_YES)
    {
        SetLocalInt(oCorpse, "OW_SOUL_BOUND", 1);
        SetLocalObject(oCorpse, "OW_SOUL_GEM", oGem);
        return TRUE;
    }
    return NWNXPopInt();
}

// TRUE while oCorpse's soul is held (clears the locals when it has gone free). On the old engine: the local.
int OW_SoulBound(object oCorpse)
{
    NWNXPushObject(oCorpse);
    NWNXCall("NWNX_OpenWinter", "SoulBound");
    if (NWNXPopInt() != OW_YES) return GetLocalInt(oCorpse, "OW_SOUL_BOUND") == 1 && GetIsObjectValid(GetLocalObject(oCorpse, "OW_SOUL_GEM"));
    return NWNXPopInt();
}

// ---------------------------------------------------------------------------------------------------------------
// temporary power points (ApiLevel 8)
// 接口 215. Gifts of one tag don't stack (one at least as large as what is left of the old replaces it); tabletop
// rules spend them first; classic rules add them to the PRC pool (PRC_PowerPoints) and take the unspent off again.

// Gives oCreature nPoints temporary power points for fDuration seconds (0.0: until removed). TRUE when given.
int OW_PsiTempPoints(object oCreature, int nPoints, float fDuration, string sTag = "")
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nPoints);
    NWNXPushFloat(fDuration);
    NWNXPushString(sTag);
    NWNXCall("NWNX_OpenWinter", "PsiTempPoints");
    if (NWNXPopInt() != OW_YES) return FALSE;
    return NWNXPopInt();
}

// The temporary power points oCreature has left (tabletop rules); 0 on the old engine.
int OW_PsiTempPointsLeft(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "PsiTempPointsLeft");
    if (NWNXPopInt() != OW_YES) return 0;
    return NWNXPopInt();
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

effect OW_VersusExtraplanarEffect(effect e)
{
    return TagEffect(VersusRacialTypeEffect(e, RACIAL_TYPE_OUTSIDER), "ZH_RACE:Extraplanar");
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

int OW_PathAction(object oCreature, location lTarget)
{
    NWNXPushObject(oCreature);
    NWNXPushLocation(lTarget);
    NWNXCall("NWNX_OpenWinter", "PathAction");
    return NWNXPopInt();
}

object OW_PathActionObject(object oCreature, location lTarget)
{
    NWNXPushObject(oCreature);
    NWNXPushLocation(lTarget);
    NWNXCall("NWNX_OpenWinter", "PathActionObject");
    return NWNXPopObject();
}

int OW_DestinationPanel(object oPC, string sScript)
{
    NWNXPushObject(oPC);
    NWNXPushString(sScript);
    NWNXCall("NWNX_OpenWinter", "DestinationPanel");
    return NWNXPopInt();
}

location OW_DestinationPicked()
{
    NWNXCall("NWNX_OpenWinter", "DestinationPicked");
    return NWNXPopLocation();
}

location OW_NearestExit(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "NearestExit");
    return NWNXPopLocation();
}

object OW_RuneCircleCreate(object oMaker, location lAt, string sLabel, int nRadiusFeet = 0)
{
    NWNXPushObject(oMaker);
    NWNXPushLocation(lAt);
    NWNXPushString(sLabel);
    NWNXPushInt(nRadiusFeet);
    NWNXCall("NWNX_OpenWinter", "RuneCircleCreate");
    return NWNXPopObject();
}

string OW_RuneCircleLabel(object oCircle)
{
    NWNXPushObject(oCircle);
    NWNXCall("NWNX_OpenWinter", "RuneCircleLabel");
    return NWNXPopString();
}

int OW_RuneCircleCount(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "RuneCircleCount");
    return NWNXPopInt();
}

int OW_CanSeeExactHitPoints(object oViewer, object oCreature)
{
    NWNXPushObject(oViewer);
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "CanSeeExactHitPoints");
    return NWNXPopInt();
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

int OW_Fallen(object oCreature, int nClass, int nFall = 1)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nClass);
    NWNXPushInt(nFall);
    NWNXCall("NWNX_OpenWinter", "Fallen");
    return NWNXPopInt();
}

int OW_GetFallen(object oCreature, int nClass)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nClass);
    NWNXCall("NWNX_OpenWinter", "FallenOf");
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

int OW_ClassPrereqCount(object oCreature, int nClass)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nClass);
    NWNXCall("NWNX_OpenWinter", "ClassPrereqCount");
    return NWNXPopInt();
}

string OW_ClassPrereqField(object oCreature, int nClass, int nIndex, string sField)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nClass);
    NWNXPushInt(nIndex);
    NWNXPushString(sField);
    NWNXCall("NWNX_OpenWinter", "ClassPrereqField");
    return NWNXPopString();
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

int OW_RaiseGround(object oArea, vector vCentre, float fRadius, float fMetres)
{
    NWNXPushObject(oArea);
    NWNXPushInt(0);
    NWNXPushFloat(vCentre.x);
    NWNXPushFloat(vCentre.y);
    NWNXPushFloat(fRadius);
    NWNXPushFloat(0.0);
    NWNXPushFloat(fMetres);
    NWNXCall("NWNX_OpenWinter", "RaiseGround");
    return NWNXPopInt();
}

int OW_RaiseGroundRect(object oArea, vector vCorner1, vector vCorner2, float fMetres)
{
    NWNXPushObject(oArea);
    NWNXPushInt(1);
    NWNXPushFloat(vCorner1.x);
    NWNXPushFloat(vCorner1.y);
    NWNXPushFloat(vCorner2.x);
    NWNXPushFloat(vCorner2.y);
    NWNXPushFloat(fMetres);
    NWNXCall("NWNX_OpenWinter", "RaiseGround");
    return NWNXPopInt();
}

int OW_LevelGround(object oArea, int nChange = 0)
{
    NWNXPushObject(oArea);
    NWNXPushInt(nChange);
    NWNXCall("NWNX_OpenWinter", "LevelGround");
    return NWNXPopInt();
}

int OW_GroundPatchRemove(object oArea, int nPatch = 0)
{
    NWNXPushObject(oArea);
    NWNXPushInt(nPatch);
    NWNXCall("NWNX_OpenWinter", "GroundPatchRemove");
    return NWNXPopInt();
}

int OW_HeightPatch(object oArea, vector vCentre, float fRadius, float fRise)
{
    NWNXPushObject(oArea);
    NWNXPushInt(0);
    NWNXPushFloat(vCentre.x);
    NWNXPushFloat(vCentre.y);
    NWNXPushFloat(fRadius);
    NWNXPushFloat(0.0);
    NWNXPushFloat(fRise);
    NWNXCall("NWNX_OpenWinter", "HeightPatch");
    return NWNXPopInt();
}

int OW_HeightPatchRect(object oArea, vector vCorner1, vector vCorner2, float fRise)
{
    NWNXPushObject(oArea);
    NWNXPushInt(1);
    NWNXPushFloat(vCorner1.x);
    NWNXPushFloat(vCorner1.y);
    NWNXPushFloat(vCorner2.x);
    NWNXPushFloat(vCorner2.y);
    NWNXPushFloat(fRise);
    NWNXCall("NWNX_OpenWinter", "HeightPatch");
    return NWNXPopInt();
}

int OW_HeightPatchRemove(object oArea, int nPatch = 0)
{
    NWNXPushObject(oArea);
    NWNXPushInt(nPatch);
    NWNXCall("NWNX_OpenWinter", "HeightPatchRemove");
    return NWNXPopInt();
}

int OW_WaterLevel(object oArea, vector vCentre, float fRadius, float fFeet)
{
    NWNXPushObject(oArea);
    NWNXPushInt(0);
    NWNXPushFloat(vCentre.x);
    NWNXPushFloat(vCentre.y);
    NWNXPushFloat(fRadius);
    NWNXPushFloat(0.0);
    NWNXPushFloat(fFeet);
    NWNXCall("NWNX_OpenWinter", "WaterLevel");
    return NWNXPopInt();
}

int OW_DrainWater(object oArea, vector vCentre, float fRadius)
{
    return OW_WaterLevel(oArea, vCentre, fRadius, -100.0);
}

int OW_WaterLevelRect(object oArea, vector vCorner1, vector vCorner2, float fFeet)
{
    NWNXPushObject(oArea);
    NWNXPushInt(1);
    NWNXPushFloat(vCorner1.x);
    NWNXPushFloat(vCorner1.y);
    NWNXPushFloat(vCorner2.x);
    NWNXPushFloat(vCorner2.y);
    NWNXPushFloat(fFeet);
    NWNXCall("NWNX_OpenWinter", "WaterLevel");
    return NWNXPopInt();
}

int OW_WaterLevelRevert(object oArea, int nChange = 0)
{
    NWNXPushObject(oArea);
    NWNXPushInt(nChange);
    NWNXCall("NWNX_OpenWinter", "WaterLevelRevert");
    return NWNXPopInt();
}

float OW_WaterLevelAt(object oArea, vector vAt)
{
    NWNXPushObject(oArea);
    NWNXPushFloat(vAt.x);
    NWNXPushFloat(vAt.y);
    NWNXCall("NWNX_OpenWinter", "WaterLevelAt");
    return NWNXPopFloat();
}

int OW_TerrainIllusion(object oArea, string sPainting)
{
    NWNXPushObject(oArea);
    NWNXPushString(sPainting);
    NWNXCall("NWNX_OpenWinter", "TerrainIllusion");
    return NWNXPopInt();
}

int OW_TerrainIllusionDisbelieve(object oArea, int nIllusion, object oCreature)
{
    NWNXPushObject(oArea);
    NWNXPushInt(nIllusion);
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "TerrainIllusionDisbelieve");
    return NWNXPopInt();
}

int OW_TerrainIllusionSees(object oArea, int nIllusion, object oCreature)
{
    NWNXPushObject(oArea);
    NWNXPushInt(nIllusion);
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "TerrainIllusionSees");
    return NWNXPopInt();
}

int OW_TerrainIllusionEnd(object oArea, int nIllusion = 0)
{
    NWNXPushObject(oArea);
    NWNXPushInt(nIllusion);
    NWNXCall("NWNX_OpenWinter", "TerrainIllusionEnd");
    return NWNXPopInt();
}

float OW_GroundRiseAt(object oArea, vector vAt)
{
    NWNXPushObject(oArea);
    NWNXPushFloat(vAt.x);
    NWNXPushFloat(vAt.y);
    NWNXCall("NWNX_OpenWinter", "GroundRise");
    return NWNXPopFloat();
}

int OW_TerrainMark(object oArea)
{
    NWNXPushObject(oArea);
    NWNXCall("NWNX_OpenWinter", "TerrainMark");
    return NWNXPopInt();
}

int OW_TerrainRevert(object oArea, int nMark)
{
    NWNXPushObject(oArea);
    NWNXPushInt(nMark);
    NWNXCall("NWNX_OpenWinter", "TerrainRevert");
    return NWNXPopInt();
}

int OW_TerrainForget(object oArea, int nMark)
{
    NWNXPushObject(oArea);
    NWNXPushInt(nMark);
    NWNXCall("NWNX_OpenWinter", "TerrainForget");
    return NWNXPopInt();
}

int OW_SpeakFrom(object oSpeaker, location lAt, string sText, int nVolume = TALKVOLUME_TALK)
{
    NWNXPushObject(oSpeaker);
    NWNXPushLocation(lAt);
    NWNXPushString(sText);
    NWNXPushInt(nVolume);
    NWNXCall("NWNX_OpenWinter", "SpeakFrom");
    return NWNXPopInt();
}

int OW_WallHidden(object oWall, int bHidden = TRUE)
{
    NWNXPushObject(oWall);
    NWNXPushInt(bHidden);
    NWNXCall("NWNX_OpenWinter", "WallHidden");
    return NWNXPopInt();
}

int OW_WallBreakers(object oWall, string sSpells)
{
    NWNXPushObject(oWall);
    NWNXPushString(sSpells);
    NWNXCall("NWNX_OpenWinter", "WallBreakers");
    return NWNXPopInt();
}

int OW_WallBreakBy(object oWall, int nSpell)
{
    NWNXPushObject(oWall);
    NWNXPushInt(nSpell);
    NWNXCall("NWNX_OpenWinter", "WallBreakBy");
    return NWNXPopInt();
}

int OW_WallWeakness(object oWall, int nTypes, int nPercent)
{
    NWNXPushObject(oWall);
    NWNXPushInt(nTypes);
    NWNXPushInt(nPercent);
    NWNXCall("NWNX_OpenWinter", "WallWeakness");
    return NWNXPopInt();
}

effect OW_EffectMissOnce(int nKinds = 0)
{
    NWNXPushInt(nKinds);
    NWNXCall("NWNX_OpenWinter", "EffectMissOnce");
    if (NWNXPopInt() != OW_YES) return EffectVisualEffect(VFX_NONE);
    return NWNXPopEffect();
}

int OW_Hoist(object oCreature, float fFeet)
{
    NWNXPushObject(oCreature);
    NWNXPushFloat(fFeet);
    NWNXCall("NWNX_OpenWinter", "Hoist");
    return NWNXPopInt();
}

int OW_HoistMove(object oCreature, location lAt)
{
    NWNXPushObject(oCreature);
    NWNXPushLocation(lAt);
    NWNXCall("NWNX_OpenWinter", "HoistMove");
    return NWNXPopInt();
}

int OW_HoistDrop(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "HoistDrop");
    return NWNXPopInt();
}

object OW_gAnimatedPlant = OBJECT_INVALID;

int OW_AnimatePlant(object oPlant, float fSeconds, object oMaster, string sCreature = "", float fLeash = 0.0, int nMaxHD = 0)
{
    NWNXPushObject(oPlant);
    NWNXPushFloat(fSeconds);
    NWNXPushObject(oMaster);
    NWNXPushString(sCreature);
    NWNXPushFloat(fLeash);
    NWNXPushInt(nMaxHD);
    NWNXCall("NWNX_OpenWinter", "AnimatePlant");
    int nStatus = NWNXPopInt();
    OW_gAnimatedPlant = NWNXPopObject();
    return nStatus;
}

object OW_AnimatedPlant()
{
    return OW_gAnimatedPlant;
}

int OW_PlantRest(object oAnimated)
{
    NWNXPushObject(oAnimated);
    NWNXCall("NWNX_OpenWinter", "PlantRest");
    return NWNXPopInt();
}

float OW_PlantLeft(object oAnimated)
{
    NWNXPushObject(oAnimated);
    NWNXCall("NWNX_OpenWinter", "PlantLeft");
    return NWNXPopFloat();
}

int OW_IsPlantObject(object oObject)
{
    NWNXPushObject(oObject);
    NWNXCall("NWNX_OpenWinter", "IsPlantObject");
    return NWNXPopInt();
}

int OW_SecretMark(object oObject, int nDC)
{
    NWNXPushObject(oObject);
    NWNXPushInt(nDC);
    NWNXCall("NWNX_OpenWinter", "SecretMark");
    return NWNXPopInt();
}

int OW_SecretFound(object oObject, object oFinder = OBJECT_INVALID)
{
    NWNXPushObject(oObject);
    NWNXPushObject(oFinder);
    NWNXCall("NWNX_OpenWinter", "SecretFound");
    return NWNXPopInt();
}

int OW_SecretKnown(object oObject)
{
    NWNXPushObject(oObject);
    NWNXCall("NWNX_OpenWinter", "SecretKnown");
    return NWNXPopInt() != 2 ? OW_YES : OW_NO;   // an old engine (0) has no secrets
}

int OW_HiddenFromClients(object oObject)
{
    NWNXPushObject(oObject);
    NWNXCall("NWNX_OpenWinter", "HiddenFromClients");
    return NWNXPopInt();
}

int OW_Illusion(object oCaster, location lAt, string sKind, string sText, float fRadius, float fSeconds = 0.0)
{
    NWNXPushObject(oCaster);
    NWNXPushLocation(lAt);
    NWNXPushString(sKind);
    NWNXPushString(sText);
    NWNXPushFloat(fRadius);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "Illusion");
    return NWNXPopInt();
}

int OW_IllusionEnd(int nId)
{
    NWNXPushInt(nId);
    NWNXCall("NWNX_OpenWinter", "IllusionEnd");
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

int OW_AbilityCheckRoll(object oCreature, int nAbility)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nAbility);
    NWNXCall("NWNX_OpenWinter", "AbilityCheckRoll");
    return NWNXPopInt();
}

int OW_PassiveAgain(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "PassiveAgain");
    return NWNXPopInt();
}

int OW_FamiliarPick(object oMaster, int nRow, int bOn = TRUE)
{
    NWNXPushObject(oMaster);
    NWNXPushInt(nRow);
    NWNXPushInt(bOn);
    NWNXCall("NWNX_OpenWinter", "FamiliarPick");
    return NWNXPopInt();
}

int OW_FamiliarOption(object oMaster, int nIndex)
{
    NWNXPushObject(oMaster);
    NWNXPushInt(nIndex);
    NWNXCall("NWNX_OpenWinter", "FamiliarOption");
    return NWNXPopInt();
}

int OW_FamiliarPicks(object oMaster, int nGroup = 0)
{
    NWNXPushObject(oMaster);
    NWNXPushInt(nGroup);
    NWNXCall("NWNX_OpenWinter", "FamiliarPicks");
    return NWNXPopInt();
}

int OW_ReactionCount(object oCreature, int nEvent)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nEvent);
    NWNXCall("NWNX_OpenWinter", "ReactionCount");
    return NWNXPopInt();
}

string OW_Reaction(object oCreature, int nEvent, int nIndex)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nEvent);
    NWNXPushInt(nIndex);
    NWNXCall("NWNX_OpenWinter", "Reaction");
    return NWNXPopString();
}

string OW_Soulborn(object oCreature, int nFeat, int nKind, int nSpell = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nFeat);
    NWNXPushInt(nKind);
    NWNXPushInt(nSpell);
    NWNXCall("NWNX_OpenWinter", "Soulborn");
    return NWNXPopString();
}

int OW_FeatOfKind(object oCreature, string sKinds, int nIndex)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sKinds);
    NWNXPushInt(nIndex);
    NWNXCall("NWNX_OpenWinter", "FeatOfKind");
    return NWNXPopInt();
}

int OW_PowerKnown(object oCreature, int nIndex)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nIndex);
    NWNXCall("NWNX_OpenWinter", "PowerKnown");
    return NWNXPopInt();
}

int OW_InRuneCircle(object oCreature, string sLabel)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sLabel);
    NWNXCall("NWNX_OpenWinter", "InRuneCircle");
    return NWNXPopInt();
}

int OW_PowerLevelOf(object oCreature, int nPower)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nPower);
    NWNXCall("NWNX_OpenWinter", "PowerLevelOf");
    return NWNXPopInt();
}

int OW_PowerForget(object oCreature, int nLevel, int nCount = 1)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nLevel);
    NWNXPushInt(nCount);
    NWNXCall("NWNX_OpenWinter", "PowerForget");
    return NWNXPopInt();
}

int OW_MetaconcertJoin(object oConductor, object oMember, int nPoints, float fSeconds)
{
    NWNXPushObject(oConductor);
    NWNXPushObject(oMember);
    NWNXPushInt(nPoints);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "MetaconcertJoin");
    return NWNXPopInt();
}

int OW_MetaconcertLeave(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "MetaconcertLeave");
    return NWNXPopInt();
}

int OW_MetaconcertPool(object oCreature, int nWhat = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nWhat);
    NWNXCall("NWNX_OpenWinter", "MetaconcertPool");
    return NWNXPopInt();
}

int OW_ParasiteAct(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ParasiteAct");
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

int OW_StatusArgs(object oCreature, string sId, string sTitleArgs, string sValueArgs = "")
{
    NWNXPushObject(oCreature);
    NWNXPushString(sId);
    NWNXPushString(sTitleArgs);
    NWNXPushString(sValueArgs);
    NWNXCall("NWNX_OpenWinter", "StatusArgs");
    return NWNXPopInt();
}

int OW_StatusAim(object oCreature, string sId, int nFeat, int nSub = 0, int nArg = 0, object oTarget = OBJECT_INVALID)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sId);
    NWNXPushInt(nFeat);
    NWNXPushInt(nSub);
    NWNXPushInt(nArg);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "StatusAim");
    return NWNXPopInt();
}

// ---------------------------------------------------------------------------------------------------------------
// gravity (ApiLevel 9)
// 接口 168. The gravity of a place (OW_GRAVITY on a trigger or the area, OW_PLANE_GRAVITY, or the plane's trait; always
// normal under classic rules), and the die a fall rolls there. The engine's own falls already use it; a pit or trap
// script calls OW_FallDamage. On an old engine: normal gravity, d6.
const int OW_GRAVITY_NORMAL = 0;
const int OW_GRAVITY_HEAVY = 1;
const int OW_GRAVITY_LIGHT = 2;
const int OW_GRAVITY_NONE = 3;
const int OW_GRAVITY_OBJECTIVE = 4;
const int OW_GRAVITY_SUBJECTIVE = 5;

// OW_GRAVITY_NORMAL ... OW_GRAVITY_SUBJECTIVE at lAt.
int OW_GravityAt(location lAt)
{
    NWNXPushLocation(lAt);
    NWNXCall("NWNX_OpenWinter", "GravityAt");
    if (NWNXPopInt() != OW_YES) return OW_GRAVITY_NORMAL;
    return NWNXPopInt();
}

// The die of falling damage for every 10 feet where oCreature is: 6, 10 in heavy gravity, 4 in light, 0 in none (no fall).
int OW_FallDie(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "FallDie");
    if (NWNXPopInt() != OW_YES) return 6;
    return NWNXPopInt();
}

// Rolls the damage of a fall of fFeet for oCreature: one of OW_FallDie for every 10 feet, at most 20 (0 when it doesn't fall).
int OW_FallDamage(object oCreature, float fFeet)
{
    int nDie = OW_FallDie(oCreature);
    int nDice = FloatToInt(fFeet / 10.0);
    if (nDice > 20) nDice = 20;
    int nDamage = 0;
    int i;
    if (nDie <= 0) return 0;
    for (i = 0; i < nDice; i++) nDamage += Random(nDie) + 1;
    return nDamage;
}

// Subjective directional gravity: the DC of the Wisdom check to change "down" after nRoundsInRow rounds in a row of
// doing it (16, 6 more each), and the feet a creature falls toward its own "down" in a round (150 the first, then 300).
int OW_GravityChangeDownDc(int nRoundsInRow) { return 16 + 6 * (nRoundsInRow < 0 ? 0 : nRoundsInRow); }
int OW_SubjectiveFallFeet(int bFirstRound) { return bFirstRound ? 150 : 300; }

int OW_Bury(object oCreature, int nKind, int nPounds)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nKind);
    NWNXPushInt(nPounds);
    NWNXCall("NWNX_OpenWinter", "Bury");
    return NWNXPopInt();
}

int OW_DigOut(object oDigger, object oBuried, int bTools = FALSE)
{
    NWNXPushObject(oDigger);
    NWNXPushObject(oBuried);
    NWNXPushInt(bTools);
    NWNXCall("NWNX_OpenWinter", "DigOut");
    return NWNXPopInt();
}

int OW_Carry(object oCarrier, object oCarried, float fSeconds = 0.0)
{
    NWNXPushObject(oCarrier);
    NWNXPushObject(oCarried);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "Carry");
    return NWNXPopInt();
}

int OW_CarryDrop(object oCarried)
{
    NWNXPushObject(oCarried);
    NWNXCall("NWNX_OpenWinter", "CarryDrop");
    return NWNXPopInt();
}

int OW_NegativeLevel(object oTarget, int nLevels, int nFortDc, object oCreator = OBJECT_SELF)
{
    NWNXPushObject(oTarget);
    NWNXPushInt(nLevels);
    NWNXPushInt(nFortDc);
    NWNXPushObject(oCreator);
    NWNXCall("NWNX_OpenWinter", "NegativeLevel");
    return NWNXPopInt();
}

effect OW_EffectPacified()
{
    return TagEffect(EffectVisualEffect(VFX_DUR_MIND_AFFECTING_POSITIVE), "OW_PACIFIED");
}

effect OW_EffectNoPhysical()
{
    return TagEffect(EffectVisualEffect(VFX_DUR_CESSATE_NEUTRAL), "OW_NO_PHYSICAL");
}

int OW_MayBeMoved(object oTarget, object oMover = OBJECT_SELF, int bTelekinetic = FALSE, int nBonus = 0)
{
    NWNXPushObject(oTarget);
    NWNXPushObject(oMover);
    NWNXPushInt(bTelekinetic);
    NWNXPushInt(nBonus);
    NWNXCall("NWNX_OpenWinter", "MayBeMoved");
    return NWNXPopInt();
}

int OW_SpendAction(object oCreature, int nAction)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nAction);
    NWNXCall("NWNX_OpenWinter", "SpendAction");
    return NWNXPopInt();
}

int OW_Swallow(object oSwallower, object oVictim)
{
    NWNXPushObject(oSwallower);
    NWNXPushObject(oVictim);
    NWNXCall("NWNX_OpenWinter", "Swallow");
    return NWNXPopInt();
}

int OW_SwallowExpel(object oVictim)
{
    NWNXPushObject(oVictim);
    NWNXCall("NWNX_OpenWinter", "SwallowExpel");
    return NWNXPopInt();
}

int OW_Extract(object oHolder, object oHeld)
{
    NWNXPushObject(oHolder);
    NWNXPushObject(oHeld);
    NWNXCall("NWNX_OpenWinter", "Extract");
    return NWNXPopInt();
}

int OW_BladeOut(object oCreature, string sLabel)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sLabel);
    NWNXCall("NWNX_OpenWinter", "BladeOut");
    return NWNXPopInt();
}

int OW_BraceAgainstCharge(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "BraceAgainstCharge");
    return NWNXPopInt();
}

int OW_BodyMadeOf(object oCreature, string sMaterials)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sMaterials);
    NWNXCall("NWNX_OpenWinter", "BodyMadeOf");
    return NWNXPopInt();
}

int OW_BladeAway(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "BladeAway");
    return NWNXPopInt();
}

int OW_ExtractCount(object oHolder)
{
    NWNXPushObject(oHolder);
    NWNXCall("NWNX_OpenWinter", "ExtractCount");
    return NWNXPopInt();
}

int OW_RecheckDeath(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "RecheckDeath");
    return NWNXPopInt();
}

int OW_ForceRetreat(object oCreature, object oFrom, float fSeconds)
{
    NWNXPushObject(oCreature);
    NWNXPushObject(oFrom);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "ForceRetreat");
    return NWNXPopInt();
}

int OW_HiddenBladeDC(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "HiddenBladeDC");
    return NWNXPopInt();
}

object OW_AbolethGlyphCreate(object oMaker, location lAt, int nSpell, int nCasterLevel)
{
    NWNXPushObject(oMaker);
    NWNXPushLocation(lAt);
    NWNXPushInt(nSpell);
    NWNXPushInt(nCasterLevel);
    NWNXCall("NWNX_OpenWinter", "AbolethGlyphCreate");
    return NWNXPopObject();
}

object OW_AbolethGlyphMaster(object oMaker, location lAt, string sLabel)
{
    NWNXPushObject(oMaker);
    NWNXPushLocation(lAt);
    NWNXPushString(sLabel);
    NWNXCall("NWNX_OpenWinter", "AbolethGlyphMaster");
    return NWNXPopObject();
}

int OW_PsiSealPlace(object oMaker, object oTarget, int nSpell, int nManifesterLevel)
{
    NWNXPushObject(oMaker);
    NWNXPushObject(oTarget);
    NWNXPushInt(nSpell);
    NWNXPushInt(nManifesterLevel);
    NWNXCall("NWNX_OpenWinter", "PsiSealPlace");
    return NWNXPopInt();
}

int OW_RollCount()
{
    NWNXCall("NWNX_OpenWinter", "RollCount");
    return NWNXPopInt();
}

int OW_RollId(int nIndex)
{
    NWNXPushInt(nIndex);
    NWNXCall("NWNX_OpenWinter", "RollId");
    return NWNXPopInt();
}

int OW_RollInt(int nId, string sField)
{
    NWNXPushInt(nId);
    NWNXPushString(sField);
    NWNXCall("NWNX_OpenWinter", "RollInt");
    return NWNXPopInt();
}

object OW_RollObject(int nId, int nWhich)
{
    NWNXPushInt(nId);
    NWNXPushInt(nWhich);
    NWNXCall("NWNX_OpenWinter", "RollObject");
    return NWNXPopObject();
}

int OW_RollAgain(int nId)
{
    NWNXPushInt(nId);
    NWNXCall("NWNX_OpenWinter", "RollAgain");
    return NWNXPopInt();
}

int OW_LuckPoints(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "LuckPoints");
    return NWNXPopInt();
}

int OW_LuckSpend(object oCreature, string sRoll, int nSkill = -1)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sRoll);
    NWNXPushInt(nSkill);
    NWNXCall("NWNX_OpenWinter", "LuckSpend");
    return NWNXPopInt();
}

int OW_LuckReroll(object oCreature, int nRollId)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nRollId);
    NWNXCall("NWNX_OpenWinter", "LuckReroll");
    return NWNXPopInt();
}

int OW_ActNow(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ActNow");
    return NWNXPopInt();
}

int OW_TimeRewindTurn(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "TimeRewindTurn");
    return NWNXPopInt();
}

effect OW_EffectBonusOnceVersus(int nBonus, int nKinds, int nRace)
{
    NWNXPushInt(nBonus);
    NWNXPushInt(nKinds);
    NWNXPushInt(nRace);
    NWNXCall("NWNX_OpenWinter", "EffectBonusOnceVersus");
    NWNXPopInt();
    return NWNXPopEffect();
}

// Request 721: for fSeconds oWho can't attack, cast at or use anything on oWhom (0 or less lifts it). 1 when done.
int OW_CannotTarget(object oWho, object oWhom, float fSeconds)
{
    NWNXPushFloat(fSeconds);
    NWNXPushObject(oWhom);
    NWNXPushObject(oWho);
    NWNXCall("NWNX_OpenWinter", "CannotTarget");
    return NWNXPopInt();
}

// Request 731: a living spell engulfs oTarget, or all it can (OBJECT_INVALID). How many failed the save, or -1.
int OW_Engulf(object oLivingSpell, object oTarget = OBJECT_INVALID)
{
    NWNXPushObject(oLivingSpell);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "Engulf");
    return NWNXPopInt();
}

int OW_StrikeTwo(object oCreature, object oFirst, object oSecond)
{
    NWNXPushObject(oCreature);
    NWNXPushObject(oFirst);
    NWNXPushObject(oSecond);
    NWNXCall("NWNX_OpenWinter", "StrikeTwo");
    return NWNXPopInt();
}

int OW_QuickRecovery(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "QuickRecovery");
    return NWNXPopInt();
}

int OW_MimicVoice(object oCreature, object oTarget)
{
    NWNXPushObject(oCreature);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "MimicVoice");
    return NWNXPopInt();
}

// Request 642: the nearest marked danger (OW_CLIFF feet, OW_FIRE, OW_LAVA) within fMetres, and driving a creature into it.
object OW_FindHazard(object oCreature, float fMetres)
{
    NWNXPushObject(oCreature);
    NWNXPushFloat(fMetres);
    NWNXCall("NWNX_OpenWinter", "FindHazard");
    return NWNXPopObject();
}

int OW_DriveIntoHazard(object oCreature, object oHazard, float fSeconds)
{
    NWNXPushObject(oCreature);
    NWNXPushObject(oHazard);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "DriveIntoHazard");
    return NWNXPopInt();
}

int OW_GrantSwiftStep(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "GrantSwiftStep");
    return NWNXPopInt();
}

int OW_Fall(object oCreature, float fMetres, int nSource)
{
    NWNXPushObject(oCreature);
    NWNXPushFloat(fMetres);
    NWNXPushInt(nSource);
    NWNXCall("NWNX_OpenWinter", "Fall");
    return NWNXPopInt();
}

int OW_Fling(object oHolder, object oHeld, object oToward = OBJECT_INVALID)
{
    NWNXPushObject(oHolder);
    NWNXPushObject(oHeld);
    NWNXPushObject(oToward);
    NWNXCall("NWNX_OpenWinter", "Fling");
    return NWNXPopInt();
}

int OW_Mount(object oRider, object oMount)
{
    NWNXPushObject(oRider);
    NWNXPushObject(oMount);
    NWNXCall("NWNX_OpenWinter", "Mount");
    return NWNXPopInt();
}

int OW_Dismount(object oRider)
{
    NWNXPushObject(oRider);
    NWNXCall("NWNX_OpenWinter", "Dismount");
    return NWNXPopInt();
}

object OW_MountOf(object oRider)
{
    NWNXPushObject(oRider);
    NWNXCall("NWNX_OpenWinter", "MountOf");
    return NWNXPopObject();
}

object OW_RiderOf(object oMount)
{
    NWNXPushObject(oMount);
    NWNXCall("NWNX_OpenWinter", "RiderOf");
    return NWNXPopObject();
}

int OW_Encase(object oCreature, int nHardness, int nHitPoints, float fSeconds = 0.0, int nFlags = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nHardness);
    NWNXPushInt(nHitPoints);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "Encase");
    int nDone = NWNXPopInt();
    if (nDone == 1 && nFlags != 0)
    {
        NWNXPushObject(oCreature);
        NWNXPushInt(nFlags);
        NWNXCall("NWNX_OpenWinter", "EncaseFlags");
        NWNXPopInt();
    }
    return nDone;
}

int OW_EncaseBreak(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "EncaseBreak");
    return NWNXPopInt();
}

int OW_GrappleAction(object oHolder, string sAction)
{
    NWNXPushObject(oHolder);
    NWNXPushString(sAction);
    NWNXCall("NWNX_OpenWinter", "GrappleAction");
    return NWNXPopInt();
}

int OW_SpecialAttack(object oUser, string sLabel, object oToward = OBJECT_INVALID)
{
    NWNXPushObject(oUser);
    NWNXPushString(sLabel);
    NWNXPushObject(oToward);
    NWNXCall("NWNX_OpenWinter", "SpecialAttack");
    return NWNXPopInt();
}

int OW_Breath(object oUser, string sLabel, object oToward = OBJECT_INVALID, int nDamageType = 0)
{
    NWNXPushObject(oUser);
    NWNXPushString(sLabel);
    NWNXPushObject(oToward);
    NWNXPushInt(nDamageType);
    NWNXCall("NWNX_OpenWinter", "Breath");
    return NWNXPopInt();
}

int OW_AbsorbBody(object oGolem, object oBody, string sPart, int bTakeNewAbility = 1, string sLose = "")
{
    NWNXPushObject(oGolem);
    NWNXPushObject(oBody);
    NWNXPushString(sPart);
    NWNXPushInt(bTakeNewAbility);
    NWNXPushString(sLose);
    NWNXCall("NWNX_OpenWinter", "AbsorbBody");
    return NWNXPopInt();
}

int OW_GrappleBreath(object oCreature, int nDC = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nDC);
    NWNXCall("NWNX_OpenWinter", "GrappleBreath");
    return NWNXPopInt();
}

int OW_SuppressItem(object oItem, float fSeconds)
{
    NWNXPushObject(oItem);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "SuppressItem");
    return NWNXPopInt();
}

int OW_Volley(object oShooter, object oTarget1, int nArrows = 2, int bSeparate = FALSE, object oTarget2 = OBJECT_INVALID, object oTarget3 = OBJECT_INVALID, object oTarget4 = OBJECT_INVALID)
{
    NWNXPushObject(oShooter);
    NWNXPushObject(oTarget1);
    NWNXPushObject(oTarget2);
    NWNXPushObject(oTarget3);
    NWNXPushObject(oTarget4);
    NWNXPushInt(nArrows);
    NWNXPushInt(bSeparate);
    NWNXCall("NWNX_OpenWinter", "Volley");
    return NWNXPopInt();
}

int OW_MoveAttack(object oAttacker, object oTarget, location lBefore, location lAfter)
{
    NWNXPushObject(oAttacker);
    NWNXPushObject(oTarget);
    NWNXPushLocation(lBefore);
    NWNXPushLocation(lAfter);
    NWNXCall("NWNX_OpenWinter", "MoveAttack");
    return NWNXPopInt();
}

int OW_CanTouch(object oAttacker, object oDefender)
{
    NWNXPushObject(oAttacker);
    NWNXPushObject(oDefender);
    NWNXCall("NWNX_OpenWinter", "CanTouch");
    return NWNXPopInt();
}

int OW_LoseLevel(object oCreature, int nLevels = 1)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nLevels);
    NWNXCall("NWNX_OpenWinter", "LoseLevel");
    return NWNXPopInt();
}

int OW_DeadSince(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "DeadSince");
    return NWNXPopInt();
}

int OW_RaisedHitPoints(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "RaisedHitPoints");
    return NWNXPopInt();
}

int OW_SpellLoss(object oCreature, int nPercent = 50)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nPercent);
    NWNXCall("NWNX_OpenWinter", "SpellLoss");
    return NWNXPopInt();
}

int OW_AreaLink(object oArea, int nSide, object oOther, int nOtherSide, float fOffset = 0.0)
{
    NWNXPushObject(oArea);
    NWNXPushInt(nSide);
    NWNXPushObject(oOther);
    NWNXPushInt(nOtherSide);
    NWNXPushFloat(fOffset);
    NWNXCall("NWNX_OpenWinter", "AreaLink");
    return NWNXPopInt();
}

int OW_GuardianShield(object oGuardian, int nOn = 1)
{
    NWNXPushObject(oGuardian);
    NWNXPushInt(nOn);
    NWNXCall("NWNX_OpenWinter", "GuardianShield");
    return NWNXPopInt();
}

int OW_GuardianStore(object oGuardian, int nSpell, int nCasterLevel, int nSaveDc)
{
    NWNXPushObject(oGuardian);
    NWNXPushInt(nSpell);
    NWNXPushInt(nCasterLevel);
    NWNXPushInt(nSaveDc);
    NWNXCall("NWNX_OpenWinter", "GuardianStore");
    return NWNXPopInt();
}

int OW_GuardianRelease(object oGuardian, object oTarget)
{
    NWNXPushObject(oGuardian);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "GuardianRelease");
    return NWNXPopInt();
}

int OW_AreaUnlink(object oArea, int nSide)
{
    NWNXPushObject(oArea);
    NWNXPushInt(nSide);
    NWNXCall("NWNX_OpenWinter", "AreaUnlink");
    return NWNXPopInt();
}

int OW_FlybyAttack(object oAttacker, object oTarget, location lBefore, location lAfter)
{
    NWNXPushObject(oAttacker);
    NWNXPushObject(oTarget);
    NWNXPushLocation(lBefore);
    NWNXPushLocation(lAfter);
    NWNXCall("NWNX_OpenWinter", "FlybyAttack");
    return NWNXPopInt();
}

int OW_FreeAttack(object oAttacker, object oTarget)
{
    NWNXPushObject(oAttacker);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "FreeAttack");
    return NWNXPopInt();
}

int OW_PromptText(object oPlayer, string sPrompt, int nMaxChars, string sCallback)
{
    NWNXPushObject(oPlayer);
    NWNXPushString(sPrompt);
    NWNXPushInt(nMaxChars);
    NWNXPushString(sCallback);
    NWNXCall("NWNX_OpenWinter", "PromptText");
    return NWNXPopInt();
}

string OW_GetPromptText(object oPlayer)
{
    NWNXPushObject(oPlayer);
    NWNXCall("NWNX_OpenWinter", "PromptAnswer");
    return NWNXPopString();
}

int OW_PickCreature(object oPlayer, int nMaxHD, string sCallback, string sTable = "")
{
    NWNXPushObject(oPlayer);
    NWNXPushInt(nMaxHD);
    NWNXPushString(sCallback);
    NWNXPushString(sTable);
    NWNXCall("NWNX_OpenWinter", "PickCreature");
    return NWNXPopInt();
}

string OW_GetPicked(object oPlayer)
{
    NWNXPushObject(oPlayer);
    NWNXCall("NWNX_OpenWinter", "PickedCreature");
    return NWNXPopString();
}

int OW_GetPickedAppearance(object oPlayer)
{
    NWNXPushObject(oPlayer);
    NWNXCall("NWNX_OpenWinter", "PickedLook");
    return NWNXPopInt();
}

int OW_PromptOk(object oPlayer)
{
    NWNXPushObject(oPlayer);
    NWNXCall("NWNX_OpenWinter", "PromptOk");
    return NWNXPopInt();
}

int OW_GrappleCheck(object oFirst, object oSecond, int nBonus = 0)
{
    NWNXPushObject(oFirst);
    NWNXPushObject(oSecond);
    NWNXPushInt(nBonus);
    NWNXCall("NWNX_OpenWinter", "GrappleCheck");
    return NWNXPopInt();
}

int OW_GetPowerResistance(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "PowerResistance");
    return NWNXPopInt();
}

int OW_InWater(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "InWater");
    return NWNXPopInt();
}

int OW_Shapechange(object oCreature, int nAppearance, string sResRef = "", int nMaxHD = 0, float fSeconds = 0.0, int bPlantsOnly = FALSE)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nAppearance);
    NWNXPushString(sResRef);
    NWNXPushInt(nMaxHD);
    NWNXPushFloat(fSeconds);
    NWNXPushInt(bPlantsOnly);
    NWNXCall("NWNX_OpenWinter", "Shapechange");
    return NWNXPopInt();
}

int OW_ShapechangeEnd(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ShapechangeEnd");
    return NWNXPopInt();
}

int OW_ShapechangePlants()
{
    NWNXCall("NWNX_OpenWinter", "ShapechangePlants");
    return NWNXPopInt();
}

string OW_ShapechangePlant(int nIndex)
{
    NWNXPushInt(nIndex);
    NWNXCall("NWNX_OpenWinter", "ShapechangePlant");
    return NWNXPopString();
}

int OW_Madness(object oReader, int nDC = 0, object oSource = OBJECT_INVALID)
{
    NWNXPushObject(oReader);
    NWNXPushInt(nDC);
    NWNXPushObject(oSource);
    NWNXCall("NWNX_OpenWinter", "Madness");
    return NWNXPopInt();
}

int OW_MadnessCure(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "MadnessCure");
    return NWNXPopInt();
}

int OW_ThrowMelee(object oThrower, object oTarget)
{
    NWNXPushObject(oThrower);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "ThrowMelee");
    return NWNXPopInt();
}

int OW_DanceStart(object oWielder, object oWeapon)
{
    NWNXPushObject(oWielder);
    NWNXPushObject(oWeapon);
    NWNXCall("NWNX_OpenWinter", "DanceStart");
    return NWNXPopInt();
}

int OW_ClassExtend(object oCreature, int nClass, string sEffect, int nDefault = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nClass);
    NWNXPushString(sEffect);
    NWNXCall("NWNX_OpenWinter", "ClassExtend");
    int nStatus = NWNXPopInt();
    int nValue = NWNXPopInt();
    return nStatus == OW_YES ? nValue : nDefault;
}

int OW_ClassExtendOwed(object oCreature, int nClass, string sEffect)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nClass);
    NWNXPushString(sEffect);
    NWNXCall("NWNX_OpenWinter", "ClassExtendOwed");
    int nStatus = NWNXPopInt();
    int nValue = NWNXPopInt();
    return nStatus == OW_YES ? nValue : 0;
}

int OW_ClassExtendPick(object oCreature, int nClass, int nFeat)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nClass);
    NWNXPushInt(nFeat);
    NWNXCall("NWNX_OpenWinter", "ClassExtendPick");
    return NWNXPopInt();
}

int OW_ClassExtendPaid(object oCreature, int nClass, string sEffect)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nClass);
    NWNXPushString(sEffect);
    NWNXCall("NWNX_OpenWinter", "ClassExtendPaid");
    return NWNXPopInt();
}

int OW_ClassDCLevel(object oCreature, int nClass)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nClass);
    NWNXCall("NWNX_OpenWinter", "ClassDCLevel");
    int nStatus = NWNXPopInt();
    int nValue = NWNXPopInt();
    return nStatus == OW_YES ? nValue : GetLevelByClass(nClass, oCreature);
}

int OW_LanguageOwed(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "LanguageOwed");
    return NWNXPopInt();
}

int OW_LanguagePaid(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "LanguagePaid");
    return NWNXPopInt();
}

int OW_LanguageAsk(string sFunction, object oCreature, int nLanguage)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nLanguage);
    NWNXCall("NWNX_OpenWinter", sFunction);
    int nStatus = NWNXPopInt();
    int nValue = NWNXPopInt();
    if (nStatus == 2) return -1;
    if (nStatus != 1) return OW_OLD_ENGINE;
    return nValue ? OW_YES : OW_NO;
}

int OW_LanguageKnown(object oCreature, int nLanguage)
{
    return OW_LanguageAsk("LanguageKnown", oCreature, nLanguage);
}

int OW_LanguageLearn(object oCreature, int nLanguage)
{
    return OW_LanguageAsk("LanguageLearn", oCreature, nLanguage);
}

int OW_LanguageParley(object oSpeaker, object oTarget, int nDC = 0)
{
    NWNXPushObject(oSpeaker);
    NWNXPushObject(oTarget);
    NWNXPushInt(nDC);
    NWNXCall("NWNX_OpenWinter", "LanguageParley");
    int nStatus = NWNXPopInt();
    int nValue = NWNXPopInt();
    return nStatus == 1 ? nValue : -1;
}

int OW_LanguageGuess(object oCreature, int nLanguage, object oSpeaker = OBJECT_SELF)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nLanguage);
    NWNXPushObject(oSpeaker);
    NWNXCall("NWNX_OpenWinter", "LanguageGuess");
    int nStatus = NWNXPopInt();
    int nValue = NWNXPopInt();
    return nStatus == 1 ? nValue : 0;
}

int OW_LanguagePenalty(object oSpeaker, object oListener, int nSkill)
{
    NWNXPushObject(oSpeaker);
    NWNXPushObject(oListener);
    NWNXPushInt(nSkill);
    NWNXCall("NWNX_OpenWinter", "LanguagePenalty");
    int nStatus = NWNXPopInt();
    int nValue = NWNXPopInt();
    return nStatus == 1 ? nValue : 0;
}

int OW_SendAway(object oCreature, float fSeconds)
{
    NWNXPushObject(oCreature);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "SendAway");
    return NWNXPopInt();
}

int OW_ComeBack(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ComeBack");
    return NWNXPopInt();
}

float OW_AwayLeft(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "AwayLeft");
    return NWNXPopFloat();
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

// ---------------------------------------------------------------- forced wild surge (接口 240)
// While OW_FORCED_SURGE is set on a creature, every power it manifests is a wild surge of that many levels (XPH):
// the levels add to its manifester level, augmenting up to them is free, no overchannel, 5% a level of psychic
// enervation. The power script reads OW_PSI_SURGE and OW_PSI_ENERVATED.

// Puts a forced wild surge on oCreature (nSurge 0 clears it).
void OW_SetForcedSurge(object oCreature, int nSurge)
{
    if (nSurge > 0) SetLocalInt(oCreature, "OW_FORCED_SURGE", nSurge);
    else DeleteLocalInt(oCreature, "OW_FORCED_SURGE");
}

// Chaos rift's surge: 1 per 3 manifester levels (at least 1).
int OW_ChaosRiftSurge(int nManifesterLevel)
{
    int n = nManifesterLevel / 3;
    return n < 1 ? 1 : n;
}

// ---------------------------------------------------------------- walls a script makes (接口 241)
// A wall is a placeable the engine gives a box of its own in the walkmesh: it blocks walking, flying, climbing and
// sight, has its own hit points and can be broken, and goes away when its time runs out (saved with the game).

// Which of walking and sight a wall stops (接口 291). 1 done, 0 not a wall, -1 not a placeable or an old engine.
int OW_WallBlocks(object oWall, int bMovement, int bSight)
{
    NWNXPushObject(oWall);
    NWNXPushInt(bMovement);
    NWNXPushInt(bSight);
    NWNXCall("NWNX_OpenWinter", "WallBlocks");
    return NWNXPopInt();
}

// Turns oPlaceable into a straight wall, centred on it and lying along its facing (metres). nHitPoints 0 keeps its
// own; fSeconds 0.0 stands until broken or destroyed. bBlocksMovement FALSE: creatures pass through it (an opaque
// energy wall); bBlocksSight FALSE: seen through. 1 done, 0 bad sizes, -1 not a placeable.
int OW_MakeWall(object oPlaceable, float fLength, float fHeight, float fThickness, int nHitPoints, float fSeconds = 0.0, int bBlocksMovement = TRUE, int bBlocksSight = TRUE)
{
    NWNXPushObject(oPlaceable);
    NWNXPushFloat(fLength);
    NWNXPushFloat(fHeight);
    NWNXPushFloat(fThickness);
    NWNXPushInt(nHitPoints);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "MakeWall");
    int nMade = NWNXPopInt();
    if (nMade == 1 && (!bBlocksMovement || !bBlocksSight)) OW_WallBlocks(oPlaceable, bBlocksMovement, bBlocksSight);
    return nMade;
}

// A straight wall of sResRef placeables centred on lCentre along its facing, one for each 10-foot square, each with
// nHpPerSquare hit points. Returns how many pieces were made.
int OW_CreateWall(string sResRef, location lCentre, float fLength, float fHeight, float fThickness, int nHpPerSquare, float fSeconds = 0.0, int bBlocksMovement = TRUE, int bBlocksSight = TRUE)
{
    object oArea = GetAreaFromLocation(lCentre);
    vector vCentre = GetPositionFromLocation(lCentre);
    float fFacing = GetFacingFromLocation(lCentre);
    int nPieces = FloatToInt(fLength / 3.048);
    if (IntToFloat(nPieces) * 3.048 < fLength - 0.01) nPieces++;
    if (nPieces < 1) nPieces = 1;
    float fPiece = fLength / IntToFloat(nPieces);
    vector vAlong = Vector(cos(fFacing), sin(fFacing), 0.0);
    int i, nMade = 0;
    for (i = 0; i < nPieces; i++)
    {
        float fAt = (IntToFloat(i) + 0.5) * fPiece - fLength / 2.0;
        object oPiece = CreateObject(OBJECT_TYPE_PLACEABLE, sResRef, Location(oArea, vCentre + vAlong * fAt, fFacing));
        if (OW_MakeWall(oPiece, fPiece, fHeight, fThickness, nHpPerSquare, fSeconds, bBlocksMovement, bBlocksSight) == 1) nMade++;
        else DestroyObject(oPiece);
    }
    return nMade;
}

// A ring of wall round lCentre (a sphere or hemisphere: on the ground the ring is what stands in the way), pieces of
// at most 10 feet, each with nHpPerSquare hit points. Returns how many pieces were made.
int OW_CreateWallRing(string sResRef, location lCentre, float fRadius, float fHeight, float fThickness, int nHpPerSquare, float fSeconds = 0.0, int bBlocksMovement = TRUE, int bBlocksSight = TRUE)
{
    object oArea = GetAreaFromLocation(lCentre);
    vector vCentre = GetPositionFromLocation(lCentre);
    int nPieces = FloatToInt(2.0 * 3.14159 * fRadius / 3.048) + 1;
    if (nPieces < 4) nPieces = 4;
    float fStep = 360.0 / IntToFloat(nPieces);
    float fChord = 2.0 * fRadius * sin(fStep / 2.0) + fThickness;
    int i, nMade = 0;
    for (i = 0; i < nPieces; i++)
    {
        float fAngle = IntToFloat(i) * fStep;
        vector vAt = vCentre + Vector(cos(fAngle) * fRadius, sin(fAngle) * fRadius, 0.0);
        object oPiece = CreateObject(OBJECT_TYPE_PLACEABLE, sResRef, Location(oArea, vAt, fAngle + 90.0));
        if (OW_MakeWall(oPiece, fChord, fHeight, fThickness, nHpPerSquare, fSeconds, bBlocksMovement, bBlocksSight) == 1) nMade++;
        else DestroyObject(oPiece);
    }
    return nMade;
}

// A dome of wall round lCentre (wall of ectoplasm, a hemisphere: XPH p.73 "round or half-round, radius up to 1 foot a level"): the
// rings of OW_CreateWallRing stacked up, each one fPieceHeight higher and with the radius the sphere has at that height, then a
// straight slab across the top. Needs the dome to be taller than a piece: fRadius > fPieceHeight. Returns how many pieces were made.
int OW_CreateWallDome(string sResRef, location lCentre, float fRadius, float fPieceHeight, float fThickness, int nHpPerSquare, float fSeconds = 0.0, int bBlocksMovement = TRUE, int bBlocksSight = TRUE)
{
    if (fPieceHeight <= 0.0 || fRadius <= fPieceHeight) return 0;
    object oArea = GetAreaFromLocation(lCentre);
    vector vCentre = GetPositionFromLocation(lCentre);
    float fFacing = GetFacingFromLocation(lCentre);
    int nMade = 0;
    float fZ = 0.0;
    while (fZ + fPieceHeight < fRadius)
    {
        float fRing = sqrt(fRadius * fRadius - fZ * fZ);
        vector vRing = Vector(vCentre.x, vCentre.y, vCentre.z + fZ);
        nMade += OW_CreateWallRing(sResRef, Location(oArea, vRing, fFacing), fRing, fPieceHeight, fThickness, nHpPerSquare, fSeconds, bBlocksMovement, bBlocksSight);
        fZ += fPieceHeight;
    }
    // the cap: one slab as wide as the last ring and fThickness thick, lying on top
    float fCap = sqrt(fRadius * fRadius - fZ * fZ);
    if (fCap > 0.1)
    {
        vector vTop = Vector(vCentre.x, vCentre.y, vCentre.z + fZ);
        object oSlab = CreateObject(OBJECT_TYPE_PLACEABLE, sResRef, Location(oArea, vTop, fFacing));
        if (OW_MakeWall(oSlab, 2.0 * fCap, fThickness, 2.0 * fCap, nHpPerSquare, fSeconds, bBlocksMovement, bBlocksSight) == 1) nMade++;
        else DestroyObject(oSlab);
    }
    return nMade;
}

// ---------------------------------------------------------------- no air for a while (request 411)
// For fSeconds nothing can be breathed where oCreature is (a slime cloud): an air breather holds its breath twice its
// Constitution in rounds, then suffocates. 1 done, 2 not applicable (not a creature, or it doesn't breathe air), 0 old engine.
int OW_NoAir(object oCreature, float fSeconds)
{
    NWNXPushObject(oCreature);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "NoAir");
    return NWNXPopInt();
}

// ---------------------------------------------------------------- an ability each round (接口 242)
// nUsesPerRound uses of nSpell for fSeconds, ready again at the start of every round, each a swift action (no casting
// time, no power points). OW_EndTempSpellLike-style ending: NWNX OpenWinter EndTempSpellLike with sSource. 1 granted, 2 not.
int OW_TempAbility(object oCreature, int nSpell, int nUsesPerRound, float fSeconds, int nCasterLevel = 0, string sSource = "")
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nSpell);
    NWNXPushInt(nUsesPerRound);
    NWNXPushFloat(fSeconds);
    NWNXPushInt(nCasterLevel);
    NWNXPushString(sSource);
    NWNXCall("NWNX_OpenWinter", "TempAbility");
    return NWNXPopInt();
}

// ---------------------------------------------------------------- one use for a while (request 656)
// One use of nSpell within fSeconds; used, it is gone. When the time is up, effects of that spell made by oCreature end.
// nCasterLevel 0: its hit dice. 1 granted, 2 not. A dragon blood elixir uses the source "OW_DRAGON_ELIXIR".
int OW_TempOnce(object oCreature, int nSpell, float fSeconds, int nCasterLevel = 0, string sSource = "")
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nSpell);
    NWNXPushFloat(fSeconds);
    NWNXPushInt(nCasterLevel);
    NWNXPushString(sSource);
    NWNXCall("NWNX_OpenWinter", "TempOnce");
    return NWNXPopInt();
}

// ---------------------------------------------------------------- several summons at once (接口 246)
// A summon that joins oMaster's others instead of sending them away (OW_SUMMON_KEEP is read when the effect is applied).
// It lasts fSeconds and leaves like any summon. How many a master may have is the calling script's count.
void OW_SummonExtra(object oMaster, string sResRef, location lWhere, float fSeconds, int nVfx = VFX_NONE)
{
    SetLocalInt(oMaster, "OW_SUMMON_KEEP", 1);
    AssignCommand(oMaster, ApplyEffectAtLocation(DURATION_TYPE_TEMPORARY, EffectSummonCreature(sResRef, nVfx), lWhere, fSeconds));
    AssignCommand(oMaster, DeleteLocalInt(oMaster, "OW_SUMMON_KEEP"));
}

// ---------------------------------------------------------------- recent deeds (requests 253, 254, 255)
// The engine records who did what, where and when. An area keeps what happened in it, a creature what it did and what
// was done to it, an item every creature that got it and lost it (it carries them as it changes hands). Kept per
// object: the newest OW_TRACE_MAX (module int, default 100) no older than OW_TRACE_HOURS game hours (default 24).
// Module int OW_TRACE_OFF = 1 records nothing. Old saves and old engines: none.
const int OW_TRACE_ALL = 0;
const int OW_TRACE_TELEPORT = 1;    // a teleport (not a walk through a door or transition); From: left, To: went
const int OW_TRACE_ENTER = 2;       // came into an area
const int OW_TRACE_LEAVE = 4;       // left an area
const int OW_TRACE_ATTACK = 8;      // attacked Other (once per pair per 30 seconds)
const int OW_TRACE_SPELL = 16;      // a spell or power took effect: Value the spells.2da row, Other its target
const int OW_TRACE_ACQUIRE = 32;    // got an item: Other whom or what from (invalid: made); on a creature, Other the item
const int OW_TRACE_LOSE = 64;       // lost an item (Other the item)
const int OW_TRACE_EQUIP = 512;     // on an item: someone wore or wielded it (Actor who)
const int OW_TRACE_CUSTOM = 128;    // a script's own (OW_AddTrace): Value its number, Text its words

// How many entries oObject (an area, creature or item) keeps of the kinds nKinds (bits, OW_TRACE_ALL any), no older than
// fSeconds (0.0: all kept).
int OW_TraceCount(object oObject, int nKinds = OW_TRACE_ALL, float fSeconds = 0.0)
{
    NWNXPushObject(oObject);
    NWNXPushInt(nKinds);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "TraceCount");
    return NWNXPopInt();
}

// The teleports from or to oArea in the last fSeconds (detect teleportation). Read each with OW_Trace.
int OW_RecentTeleports(object oArea, float fSeconds)
{
    return OW_TraceCount(oArea, OW_TRACE_TELEPORT, fSeconds);
}

// Reads entry nIndex (0 the newest) of those OW_TraceCount counts with the same arguments, and returns its kind
// (0: none). Its parts are then in OW_TraceAge() ... OW_TraceText() until the next OW_Trace.
int OW_Trace(object oObject, int nIndex, int nKinds = OW_TRACE_ALL, float fSeconds = 0.0)
{
    NWNXPushObject(oObject);
    NWNXPushInt(nIndex);
    NWNXPushInt(nKinds);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "Trace");
    object oM = GetModule();
    int nKind = NWNXPopInt();
    SetLocalFloat(oM, "OW_TRACE_PICK_AGE", NWNXPopFloat());
    SetLocalObject(oM, "OW_TRACE_PICK_ACTOR", NWNXPopObject());
    SetLocalString(oM, "OW_TRACE_PICK_ACTOR_NAME", NWNXPopString());
    SetLocalInt(oM, "OW_TRACE_PICK_RACE", NWNXPopInt());
    SetLocalInt(oM, "OW_TRACE_PICK_GENDER", NWNXPopInt());
    SetLocalInt(oM, "OW_TRACE_PICK_YEARS", NWNXPopInt());
    SetLocalObject(oM, "OW_TRACE_PICK_OTHER", NWNXPopObject());
    SetLocalString(oM, "OW_TRACE_PICK_OTHER_NAME", NWNXPopString());
    SetLocalInt(oM, "OW_TRACE_PICK_VALUE", NWNXPopInt());
    SetLocalLocation(oM, "OW_TRACE_PICK_FROM", NWNXPopLocation());
    SetLocalLocation(oM, "OW_TRACE_PICK_TO", NWNXPopLocation());
    SetLocalString(oM, "OW_TRACE_PICK_TEXT", NWNXPopString());
    NWNXPushObject(oObject);
    NWNXPushInt(nIndex);
    NWNXPushInt(nKinds);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "TraceAlignment");
    SetLocalInt(oM, "OW_TRACE_PICK_GOODEVIL", NWNXPopInt());
    SetLocalInt(oM, "OW_TRACE_PICK_LAWCHAOS", NWNXPopInt());
    return nKind;
}

// How long ago, in seconds (game time; an hour is the module's minutes per hour).
float OW_TraceAge() { return GetLocalFloat(GetModule(), "OW_TRACE_PICK_AGE"); }
// Who did it, and its name, racialtypes row, gender and age in years then (-1: not a creature). The object may be gone.
object OW_TraceActor() { return GetLocalObject(GetModule(), "OW_TRACE_PICK_ACTOR"); }
string OW_TraceActorName() { return GetLocalString(GetModule(), "OW_TRACE_PICK_ACTOR_NAME"); }
int OW_TraceActorRace() { return GetLocalInt(GetModule(), "OW_TRACE_PICK_RACE"); }
int OW_TraceActorGender() { return GetLocalInt(GetModule(), "OW_TRACE_PICK_GENDER"); }
int OW_TraceActorAge() { return GetLocalInt(GetModule(), "OW_TRACE_PICK_YEARS"); }
// Request 706-12: the actor's alignment then (0 to 100, -1 not kept). Kind 256 of OW_Trace: a creature only walked by.
int OW_TraceActorGoodEvil() { return GetLocalInt(GetModule(), "OW_TRACE_PICK_GOODEVIL"); }
int OW_TraceActorLawChaos() { return GetLocalInt(GetModule(), "OW_TRACE_PICK_LAWCHAOS"); }
// The other one (see the kinds above) and its name then.
object OW_TraceOther() { return GetLocalObject(GetModule(), "OW_TRACE_PICK_OTHER"); }
string OW_TraceOtherName() { return GetLocalString(GetModule(), "OW_TRACE_PICK_OTHER_NAME"); }
int OW_TraceValue() { return GetLocalInt(GetModule(), "OW_TRACE_PICK_VALUE"); }
// Where it happened (a teleport: where it left from), and a teleport's destination (trace teleport: jump there).
location OW_TraceFrom() { return GetLocalLocation(GetModule(), "OW_TRACE_PICK_FROM"); }
location OW_TraceTo() { return GetLocalLocation(GetModule(), "OW_TRACE_PICK_TO"); }
string OW_TraceText() { return GetLocalString(GetModule(), "OW_TRACE_PICK_TEXT"); }

// Records a deed of the module's own (OW_TRACE_CUSTOM) on oActor, its area and oOther: a conversation, a death, a
// promise... OW_YES kept, OW_NO not (no actor, or OW_TRACE_OFF), OW_OLD_ENGINE.
int OW_AddTrace(object oActor, int nNumber, string sText = "", object oOther = OBJECT_INVALID)
{
    NWNXPushObject(oActor);
    NWNXPushInt(nNumber);
    NWNXPushString(sText);
    NWNXPushObject(oOther);
    NWNXCall("NWNX_OpenWinter", "AddTrace");
    return NWNXPopInt();
}

// Has oPC's client open the graft panel on oBearer (OBJECT_INVALID: on oPC itself): what oPC could make for that body
// with the price of each, what the body wears, and the work under way. TRUE when oPC is a player's creature.
int OW_GraftPanel(object oPC, object oBearer = OBJECT_INVALID)
{
    NWNXPushObject(oPC);
    NWNXPushObject(oBearer);
    NWNXCall("NWNX_OpenWinter", "GraftPanel");
    return NWNXPopInt() == 1;
}

// A grafter who makes grafts for pay (request 465). Opens oPC's graft panel in commission mode: what oGrafter makes (the kinds it knows,
// OW_GRAFT_KNOW_<Label>, narrowed by its string local OW_GRAFT_SHOP = a fork_graftshop.2da Shop name) for oBearer (OBJECT_INVALID: oPC
// itself) with the price of each. TRUE when oPC is a player's creature.
int OW_GraftShopPanel(object oPC, object oGrafter, object oBearer = OBJECT_INVALID)
{
    NWNXPushObject(oPC);
    NWNXPushObject(oGrafter);
    NWNXPushObject(oBearer);
    NWNXCall("NWNX_OpenWinter", "GraftShopPanel");
    return NWNXPopInt() == 1;
}

// oPayer hires oGrafter to make nGraft for oBearer: the whole price in gold is taken from oPayer (no experience, no spells), the work is
// oGrafter's own. 1 when it was set to the work, else the code of OW_GraftBegin (-7 not enough gold, -9 already busy, -10 too far ...).
int OW_GraftShopCommission(object oPayer, object oGrafter, object oBearer, int nGraft)
{
    NWNXPushObject(oPayer);
    NWNXPushObject(oGrafter);
    NWNXPushObject(oBearer);
    NWNXPushInt(nGraft);
    NWNXCall("NWNX_OpenWinter", "GraftShopCommission");
    return NWNXPopInt();
}

// The gold oGrafter asks for nGraft (the market price times its shop's PriceMult); -1 when it does not make that graft.
int OW_GraftShopPrice(object oGrafter, int nGraft)
{
    NWNXPushObject(oGrafter);
    NWNXPushInt(nGraft);
    NWNXCall("NWNX_OpenWinter", "GraftShopPrice");
    return NWNXPopInt();
}

// ---------------------------------------------------------------- truth, light, false senses, hidden life (requests 260, 262-264)

// Who can't lie (zone of truth): a creature with the local int OW_NO_LIE, or an effect tagged OW_NO_LIE (it goes
// with the effect), fails OW_Bluff without a roll and its player's chat marked as a lie is not said. Ask with
// OW_CreatureInfo(oCreature, "CannotLie").
// And this makes an EffectAreaOfEffect a zone of truth: whoever is inside when it appears and whoever comes in later
// rolls nSave (SAVING_THROW_FORT 1, REFLEX 2, WILL 3) against nDC once, with nSaveType (SAVING_THROW_TYPE_*), against
// the zone's creator; those who fail can't lie while they stay inside, leaving ends it and coming back rolls again.
// The area's own enter and exit scripts still run (after the roll). On an old engine, or a bad value, eAoE comes
// back as it was.
effect OW_TruthAreaOfEffect(effect eAoE, int nDC, int nSave = 3, int nSaveType = 0)
{
    NWNXPushEffect(eAoE);
    NWNXPushInt(nDC);
    NWNXPushInt(nSave);
    NWNXPushInt(nSaveType);
    NWNXCall("NWNX_OpenWinter", "TruthAreaOfEffect");
    if (NWNXPopInt() != OW_YES) return eAoE;
    return NWNXPopEffect();
}

// Makes eAoE (already marked by OW_TruthAreaOfEffect) a zone of truth that spell resistance turns away: each who comes in rolls it first at nCasterLevel
// (nSpell: the spell or power row, for power resistance; -1 = spell resistance); one that resists is not held and rolls no save. ApiLevel 206. eAoE as it was on an old engine.
effect OW_TruthZoneResistance(effect eAoE, int nCasterLevel, int nSpell = -1)
{
    NWNXPushEffect(eAoE);
    NWNXPushInt(nCasterLevel);
    NWNXPushInt(nSpell);
    NWNXCall("NWNX_OpenWinter", "TruthZoneResistance");
    if (NWNXPopInt() != OW_YES) return eAoE;
    return NWNXPopEffect();
}

// What zone of truth oAoE did to oCreature: OW_YES it failed the save and can't lie in there, OW_NO it made the save, is not
// inside, or oAoE is not a zone of truth; OW_OLD_ENGINE.
int OW_TruthZoneHolds(object oAoE, object oCreature)
{
    NWNXPushObject(oAoE);
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "TruthZoneHolds");
    return NWNXPopInt();
}

// Makes it darker or brighter inside an EffectAreaOfEffect (control light): nPercent of the usual light, 0 pitch
// dark, 100 unchanged, 200 twice as bright, 300 three times (XPH control light: above 200 it holds one round, the
// script's to end). A creature standing in 50% or less is seen by those who need light only
// at that share of their sight range, at 0% not at all (low-light vision doesn't help; darkvision and blindsight
// reach as far as they reach); it gets +1 Hide for each 25% taken away, up to +4; in 150% or more it is seen that
// much farther. Where zones overlap the darkest wins. On an old engine, or nPercent out of 0-300, eAoE comes back
// as it was.
effect OW_LightAreaOfEffect(effect eAoE, int nPercent)
{
    NWNXPushEffect(eAoE);
    NWNXPushInt(nPercent);
    NWNXCall("NWNX_OpenWinter", "LightAreaOfEffect");
    if (NWNXPopInt() != OW_YES) return eAoE;
    return NWNXPopEffect();
}

// Changes the light of the live area of effect oAoE (the manifester turning it up or down): nPercent 0-300, -1 takes
// the change away. OW_YES, OW_NO (not an area of effect, out of range), OW_OLD_ENGINE.
int OW_AreaLight(object oAoE, int nPercent)
{
    NWNXPushObject(oAoE);
    NWNXPushInt(nPercent);
    NWNXCall("NWNX_OpenWinter", "AreaLight");
    return NWNXPopInt();
}

// The light at a spot in percent (100 where no zone changes it, and on an old engine). For a creature:
// OW_CreatureInfo(oCreature, "LightPercent", 100). Request 508: how well lit the place a creature stands is, 0 dark, 1 dim,
// 2 bright: OW_CreatureInfo(oCreature, "LightLevel", 2) (the area integer OW_LIGHT_LEVEL says it for an interior).
int OW_LightAt(object oArea, vector vPosition)
{
    if (OW_Supports("LightAt") != OW_YES) return 100;
    NWNXPushObject(oArea);
    NWNXPushFloat(vPosition.x);
    NWNXPushFloat(vPosition.y);
    NWNXPushFloat(vPosition.z);
    NWNXCall("NWNX_OpenWinter", "LightAt");
    return NWNXPopInt();
}

// False sensory input: what oObserver alone takes oThing (a creature, placeable or door) for. nAppearance a row of
// appearance.2da / placeables.2da / doortypes.2da (-1 its own), sName another name ("" its own), nScalePercent
// 50-150 for a creature (0 its own), nOpen 1 open / 0 shut for a door or placeable (-1 as it is). oThing itself is
// unchanged and everyone else sees it as it is. Call again to change it (each round, if you like); all four left at
// "its own" clears it, as does OW_SeenAsClear. A player observer is shown it at once; for a creature that is not a
// player only the answers below change. Not kept in a save. OW_YES, OW_NO (bad thing or value), OW_OLD_ENGINE.
int OW_SetAppearanceFor(object oObserver, object oThing, int nAppearance = -1, string sName = "", int nScalePercent = 0, int nOpen = -1)
{
    NWNXPushObject(oObserver);
    NWNXPushObject(oThing);
    NWNXPushInt(nAppearance);
    NWNXPushString(sName);
    NWNXPushInt(nScalePercent);
    NWNXPushInt(nOpen);
    NWNXCall("NWNX_OpenWinter", "SeenAs");
    return NWNXPopInt();
}

// oObserver sees oThing as it is again; OBJECT_INVALID: everything. Returns how many were cleared.
int OW_SeenAsClear(object oObserver, object oThing = OBJECT_INVALID)
{
    NWNXPushObject(oObserver);
    NWNXPushObject(oThing);
    NWNXCall("NWNX_OpenWinter", "SeenAsClear");
    return NWNXPopInt();
}

// What oObserver takes oThing for: nWhat 0 the appearance row, 1 the size percent, 2 open (1) or shut (0). -1 (0 for
// the size): as it is.
int OW_SeenAsWhat(object oObserver, object oThing, int nWhat)
{
    if (OW_Supports("SeenAsWhat") != OW_YES) return nWhat == 1 ? 0 : -1;
    NWNXPushObject(oObserver);
    NWNXPushObject(oThing);
    NWNXPushInt(nWhat);
    NWNXCall("NWNX_OpenWinter", "SeenAsWhat");
    return NWNXPopInt();
}

// The false name oObserver has for oThing, "" when it knows the true one.
string OW_SeenAsName(object oObserver, object oThing)
{
    NWNXPushObject(oObserver);
    NWNXPushObject(oThing);
    NWNXCall("NWNX_OpenWinter", "SeenAsName");
    return NWNXPopString();
}

// False sensory input for the senses besides sight (ApiLevel 206): oObserver takes oThing to sound (nSense 1), smell (2) or feel (3) like sText ("" takes it away).
// The engine has nothing of its own to change in these senses; the scripts that tell what is heard, smelled or felt ask OW_SenseAsWhat. Not saved. OW_YES, OW_NO.
int OW_SenseAs(object oObserver, object oThing, int nSense, string sText)
{
    NWNXPushObject(oObserver);
    NWNXPushObject(oThing);
    NWNXPushInt(nSense);
    NWNXPushString(sText);
    NWNXCall("NWNX_OpenWinter", "SenseAs");
    return NWNXPopInt();
}

// What oObserver takes oThing to sound, smell or feel like (nSense 1, 2, 3), "" when it senses it truly.
string OW_SenseAsWhat(object oObserver, object oThing, int nSense)
{
    NWNXPushObject(oObserver);
    NWNXPushObject(oThing);
    NWNXPushInt(nSense);
    NWNXCall("NWNX_OpenWinter", "SenseAsWhat");
    return NWNXPopString();
}

// Hidden signs of life (suspend life): a creature with the local int OW_HIDE_LIFE, or an effect tagged OW_HIDE_LIFE,
// reads as not alive and without thoughts. The scripts of powers that detect life or thoughts ask
// OW_CreatureInfo(oTarget, "LifeHidden") and pass such a creature over.
// And a script for when a tagged effect ends: set the local string "OW_EFFECT_END_" + the tag on the object to a
// script name; it runs on the object (OBJECT_SELF) when its last effect with that tag goes, however it goes: it ran
// out, dispel magic took it, a script removed it. The local int OW_EFFECT_END_EARLY on the object is then 1 when it
// went before its time, 0 when it ran out. This sets or clears ("") that local.
void OW_EffectEndScript(object oTarget, string sTag, string sScript)
{
    if (sScript == "") DeleteLocalString(oTarget, "OW_EFFECT_END_" + sTag);
    else SetLocalString(oTarget, "OW_EFFECT_END_" + sTag, sScript);
}

// ---- turn-based combat as scripts see it (接口 11)
// One encounter at a time. Under the classic rules, with turn-based combat off, and on an old engine, everything answers
// "not in an encounter". The module's local strings name scripts: OW_TB_BEGIN_SCRIPT and OW_TB_END_SCRIPT run on the
// encounter's area, OW_TB_TURN_BEGIN_SCRIPT and OW_TB_TURN_END_SCRIPT on the creature whose turn it is. The area local
// int OW_NO_TURN_BASED = 1 bars turn-based combat there; setting it during an encounter ends that at the next step.

// Kinds of action for OW_TurnCheck.
const int OW_TURN_MOVE = 0;
const int OW_TURN_FIVE_FOOT_STEP = 1;
const int OW_TURN_ATTACK = 2;
const int OW_TURN_FULL_ATTACK = 3;
const int OW_TURN_SPELL = 4;
const int OW_TURN_FEAT = 5;
const int OW_TURN_ITEM = 6;
const int OW_TURN_SKILL = 7;
const int OW_TURN_TOTAL_DEFENSE = 8;
const int OW_TURN_DELAY = 9;
const int OW_TURN_READY = 10;
const int OW_TURN_END = 11;

// Bits of OW_TurnActionsLeft.
const int OW_TURN_LEFT_STANDARD = 1;
const int OW_TURN_LEFT_MOVE = 2;
const int OW_TURN_LEFT_FULL_ROUND = 4;
const int OW_TURN_LEFT_SWIFT = 8;
const int OW_TURN_LEFT_IMMEDIATE = 16;
const int OW_TURN_LEFT_STEP = 32;

// OW_YES oObject is in the encounter under way (a creature in it, its area, the module, or OBJECT_INVALID for "is
// there one"), OW_NO, or OW_OLD_ENGINE.
int OW_TurnInEncounter(object oObject)
{
    NWNXPushObject(oObject);
    NWNXCall("NWNX_OpenWinter", "TurnInEncounter");
    return NWNXPopInt();
}

// The creature whose turn it is (or that carries out a readied action), OBJECT_INVALID without an encounter.
object OW_TurnCurrent()
{
    if (OW_Supports("TurnCurrent") != OW_YES) return OBJECT_INVALID;
    NWNXCall("NWNX_OpenWinter", "TurnCurrent");
    return NWNXPopObject();
}

// The round: 0 the surprise round, 1 the first regular one, -1 without an encounter.
int OW_TurnRound()
{
    if (OW_Supports("TurnRound") != OW_YES) return -1;
    NWNXCall("NWNX_OpenWinter", "TurnRound");
    return NWNXPopInt();
}

// TRUE in the surprise round (one standard or move action each).
int OW_TurnIsSurprise()
{
    return OW_TurnRound() == 0;
}

// Seconds of acting left in the turn under way (a turn is 6 seconds of acting; thinking doesn't count).
float OW_TurnSecondsLeft()
{
    if (OW_Supports("TurnSecondsLeft") != OW_YES) return 0.0;
    NWNXCall("NWNX_OpenWinter", "TurnSecondsLeft");
    return NWNXPopFloat();
}

// May oCreature take an action of nKind (OW_TURN_*) now? nCost 0 for the kind's usual one, else the engine's action cost
// (1 standard, 2 move, 3 full-round, 4 swift, 5 immediate, 6 free); fFeet the length of a move. Returns 0 it may, 1 not
// its turn, 2 used, 3 needs the whole round, 4 one action only (surprise round), 5 already moved, 6 already stepped,
// 7 too far, 8 flat-footed, 9 not the readied action; -1 bad call or old engine. Without an encounter the answer is
// that of real time. Nothing is spent.
int OW_TurnCheck(object oCreature, int nKind, int nCost = 0, float fFeet = 0.0)
{
    if (OW_Supports("TurnCheck") != OW_YES) return -1;
    NWNXPushObject(oCreature);
    NWNXPushInt(nKind);
    NWNXPushInt(nCost);
    NWNXPushFloat(fFeet);
    NWNXCall("NWNX_OpenWinter", "TurnCheck");
    return NWNXPopInt();
}

// What oCreature could still do, as OW_TURN_LEFT_* bits; 0 on an old engine.
int OW_TurnActionsLeft(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "TurnActionsLeft");
    return NWNXPopInt();
}

// Feet oCreature could still move in this turn; 0 off turn, without an encounter, and on an old engine.
float OW_TurnFeetLeft(object oCreature)
{
    if (OW_Supports("TurnFeetLeft") != OW_YES) return 0.0;
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "TurnFeetLeft");
    return NWNXPopFloat();
}

// Ends oCreature's turn (a companion's AI that is done): OW_YES, OW_NO (not its turn), OW_OLD_ENGINE.
int OW_TurnEnd(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "TurnEnd");
    return NWNXPopInt();
}

// Ends the encounter under way, back to real time: OW_YES, OW_NO (there was none), OW_OLD_ENGINE. The fight goes on; a
// new encounter starts only when somebody enters combat again (bar the area with OW_NO_TURN_BASED to keep it away).
int OW_TurnEncounterEnd()
{
    NWNXCall("NWNX_OpenWinter", "TurnEncounterEnd");
    return NWNXPopInt();
}

int OW_AddDamageScript(object oObject, string sTag, string sScript)
{
    NWNXPushObject(oObject);
    NWNXPushString(sTag);
    NWNXPushString(sScript);
    NWNXCall("NWNX_OpenWinter", "AddDamageScript");
    return NWNXPopInt();
}

int OW_RemoveDamageScript(object oObject, string sTag)
{
    NWNXPushObject(oObject);
    NWNXPushString(sTag);
    NWNXCall("NWNX_OpenWinter", "RemoveDamageScript");
    return NWNXPopInt();
}

int OW_AddNearDamageScript(object oCreature, string sTag, string sScript)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sTag);
    NWNXPushString(sScript);
    NWNXCall("NWNX_OpenWinter", "AddNearDamageScript");
    return NWNXPopInt();
}

int OW_RemoveNearDamageScript(object oCreature, string sTag)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sTag);
    NWNXCall("NWNX_OpenWinter", "RemoveNearDamageScript");
    return NWNXPopInt();
}

effect OW_EffectRerollOnce(int nKinds)
{
    NWNXPushInt(nKinds);
    NWNXCall("NWNX_OpenWinter", "EffectRerollOnce");
    if (NWNXPopInt() != OW_YES) return EffectVisualEffect(VFX_NONE);
    return NWNXPopEffect();
}

effect OW_EffectBonusOnce(int nBonus, int nKinds)
{
    NWNXPushInt(nBonus);
    NWNXPushInt(nKinds);
    NWNXCall("NWNX_OpenWinter", "EffectBonusOnce");
    if (NWNXPopInt() != OW_YES) return EffectVisualEffect(VFX_NONE);
    return NWNXPopEffect();
}

int OW_TakeRerollOnce(object oCreature, int nKind)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nKind);
    NWNXCall("NWNX_OpenWinter", "TakeRerollOnce");
    return NWNXPopInt();
}

int OW_TakeBonusOnce(object oCreature, int nKind, int nShortBy)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nKind);
    NWNXPushInt(nShortBy);
    NWNXCall("NWNX_OpenWinter", "TakeBonusOnce");
    return NWNXPopInt();
}

int OW_LostLevels(object oCreature, int nWithinHours = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nWithinHours);
    NWNXCall("NWNX_OpenWinter", "LostLevels");
    return NWNXPopInt();
}

int OW_RestoreLostLevel(object oCreature, int nWithinHours = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nWithinHours);
    NWNXCall("NWNX_OpenWinter", "RestoreLostLevel");
    return NWNXPopInt();
}

int OW_TemplateCall(string sFunction, object oCreature, string sLabel)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sLabel);
    NWNXCall("NWNX_OpenWinter", sFunction);
    return NWNXPopInt();
}

int OW_ShiftForm(object oCreature, string sLabel)
{
    return OW_TemplateCall("ShiftForm", oCreature, sLabel);
}

string OW_GetForm(object oCreature)
{
    return GetLocalString(oCreature, "OW_FORM");
}

string OW_FormsAvailable(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "FormsAvailable");
    return NWNXPopString();
}

int OW_AstralBegin(object oLeader, int nFlags = 0, int nModifier = 0)
{
    NWNXPushObject(oLeader);
    NWNXPushInt(nFlags);
    NWNXPushInt(nModifier);
    NWNXCall("NWNX_OpenWinter", "AstralBegin");
    return NWNXPopInt();
}

int OW_AstralEnd(object oLeader, string sResult = "dismissed")
{
    NWNXPushObject(oLeader);
    NWNXPushString(sResult);
    NWNXCall("NWNX_OpenWinter", "AstralEnd");
    return NWNXPopInt();
}

int OW_AstralProgress(object oLeader)
{
    NWNXPushObject(oLeader);
    NWNXCall("NWNX_OpenWinter", "AstralProgress");
    return NWNXPopInt();
}

int OW_AstralMemberCount(object oLeader)
{
    NWNXPushObject(oLeader);
    NWNXCall("NWNX_OpenWinter", "AstralMemberCount");
    return NWNXPopInt();
}

object OW_AstralMember(object oLeader, int nIndex)
{
    NWNXPushObject(oLeader);
    NWNXPushInt(nIndex);
    NWNXCall("NWNX_OpenWinter", "AstralMember");
    return NWNXPopObject();
}

int OW_ShadowWalkReady(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ShadowWalkReady");
    return NWNXPopInt();
}

location OW_ShadowWalkLand(object oCreature, location lAimed)
{
    NWNXPushObject(oCreature);
    NWNXPushLocation(lAimed);
    NWNXCall("NWNX_OpenWinter", "ShadowWalkLand");
    return NWNXPopLocation();
}

int OW_ShadowWalkStray()
{
    NWNXCall("NWNX_OpenWinter", "ShadowWalkStray");
    return NWNXPopInt();
}

int OW_ApplyTemplate(object oCreature, string sLabel)
{
    return OW_TemplateCall("ApplyTemplate", oCreature, sLabel);
}

int OW_RemoveTemplate(object oCreature, string sLabel)
{
    return OW_TemplateCall("RemoveTemplate", oCreature, sLabel);
}

int OW_HasTemplate(object oCreature, string sLabel)
{
    return OW_TemplateCall("HasTemplate", oCreature, sLabel);
}

int OW_CanTakeTemplate(object oCreature, string sLabel)
{
    return OW_TemplateCall("CanTakeTemplate", oCreature, sLabel);
}

int OW_GetTemplateLA(object oCreature)
{
    return OW_CreatureInfo(oCreature, "TemplateLA");
}

string OW_GetTemplates(object oCreature)
{
    return GetLocalString(oCreature, "OW_TEMPLATES");
}

string OW_GetTemplatesFor(object oCreature, int nKind = 1)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nKind);
    NWNXCall("NWNX_OpenWinter", "TemplatesFor");
    return NWNXPopString();
}

int OW_GetTemplateLevelAdjustment(string sLabel)
{
    NWNXPushString(sLabel);
    NWNXCall("NWNX_OpenWinter", "TemplateLA");
    return NWNXPopInt();
}

string OW_GetTemplateName(string sLabel)
{
    NWNXPushString(sLabel);
    NWNXCall("NWNX_OpenWinter", "TemplateName");
    return NWNXPopString();
}

int OW_HasHome(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "HasHome");
    return NWNXPopInt();
}

int OW_ClaimHome(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ClaimHome");
    return NWNXPopInt();
}

object OW_EnterHome(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "EnterHome");
    int nStatus = NWNXPopInt();
    object oHome = NWNXPopObject();
    return nStatus == OW_YES ? oHome : OBJECT_INVALID;
}

int OW_SaveHome(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "SaveHome");
    return NWNXPopInt();
}

int OW_LeaveHome(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "LeaveHome");
    return NWNXPopInt();
}

int OW_ForgetHome(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ForgetHome");
    return NWNXPopInt();
}

int OW_GiveFurniture(object oCreature, object oFurniture)
{
    NWNXPushObject(oCreature);
    NWNXPushObject(oFurniture);
    NWNXCall("NWNX_OpenWinter", "GiveFurniture");
    return NWNXPopInt();
}

// The turning level fork_turnlevel.2da gives oCreature (Class, Offset, Divisor per row), 0 without a row. Add it to your own
// count in an overriding nw_s2_turndead; the book-rules engine adds it by itself.
int OW_GetTurnLevel(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "TurnLevel");
    return NWNXPopInt();
}

// 接口 354 ①. A creature bound to a phylactery rises again after days in a new body (book rules; creatures, never a
// player's character). The creature's string local OW_REBIRTH_ANCHOR is the tag of the object that holds its life (a
// placeable, an item lying in an area or carried); OW_REBIRTH_DAYS the dice of days. When it dies with that object in the
// world its corpse stays (with its things) and the day it comes back is set; then a copy stands up beside the object (or its
// carrier): full hit points, nothing carried, still bound, the NWNX event OW_ON_REBIRTH runs on it (CORPSE, ANCHOR).
// The object destroyed before that, or the corpse raised, and nothing comes back.

// Binds oCreature to the object tagged sAnchorTag (empty: unbinds) with sDays dice of days ("1d10"; empty: the default).
// 1 bound, 2 bound but the old engine rules are on (nothing rises), 3 not a creature the engine can do this for.
int OW_SetRebirth(object oCreature, string sAnchorTag, string sDays = "1d10")
{
    NWNXPushObject(oCreature);
    NWNXPushString(sAnchorTag);
    NWNXPushString(sDays);
    NWNXCall("NWNX_OpenWinter", "RebirthBind");
    return NWNXPopInt();
}

// Request 551. Notes the deed sDeed (a Deed label of fork_deed.2da) as done for the player's character oPC: the way a class's
// "has done this" prerequisite (ReqType DEED) is met by a story event. 1 noted, 0 not a player or no such deed in the table.
int OW_DeedDone(object oPC, string sDeed)
{
    NWNXPushObject(oPC);
    NWNXPushString(sDeed);
    NWNXCall("NWNX_OpenWinter", "DeedDone");
    return NWNXPopInt();
}

// Request 551. 1 if oCreature has done the deed sDeed (a HoardValue deed counts what it carries now), 0 if not.
int OW_HasDeed(object oCreature, string sDeed)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sDeed);
    NWNXCall("NWNX_OpenWinter", "DeedHas");
    return NWNXPopInt();
}

// Request 549. The kinds a template class (fork_templateclass.2da Variants: the half-dragon's colours) can be taken as, ';' between,
// e.g. "Black;Blue;..."; empty for a class with one template. nClass is its classes.2da row.
string OW_GetTemplateClassChoices(int nClass)
{
    NWNXPushInt(nClass);
    NWNXCall("NWNX_OpenWinter", "TemplateClassChoices");
    return NWNXPopString();
}

// Request 549. Chooses the kind (one of the above) oCreature takes the template class nClass as; only before its first level in it.
// 1 chosen, 0 not one of its kinds or a level is already taken.
int OW_ChooseTemplateClassKind(object oCreature, int nClass, string sKind)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nClass);
    NWNXPushString(sKind);
    NWNXCall("NWNX_OpenWinter", "TemplateClassChoose");
    return NWNXPopInt();
}

// Request 554. The sects of an element caster class (the shugenja, fork_sect.2da) and the elements each lets one prefer:
// "label:air,earth;label:fire;...". nClass is its classes.2da row; empty for a class that is not one (fork_elemcaster.2da).
string OW_GetElementChoices(int nClass)
{
    NWNXPushInt(nClass);
    NWNXCall("NWNX_OpenWinter", "ElementChoices");
    return NWNXPopString();
}

// Request 554. oCreature takes the sect sSect and the preferred element sElement (air, earth, fire, water) of the class nClass, once.
// From then on its level-ups add the sect's spells, refuse the opposed element and ask for the preferred one.
// 1 chosen, 0 not an element class, -1 no such sect, -2 the sect does not allow the element, -3 already chosen.
int OW_ChooseElement(object oCreature, int nClass, string sSect, string sElement)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nClass);
    NWNXPushString(sSect);
    NWNXPushString(sElement);
    NWNXCall("NWNX_OpenWinter", "ElementChoose");
    return NWNXPopInt();
}

// Request 557 (DMG p.292). Gives oTarget the disease nDisease: a row of fork_disease.2da (Id column) or else of disease.2da. It takes hold
// only on a failed Fortitude save against nDC (0 = the table's); then after the incubation it saves every day, a failure deals the row's
// ability damage, two successes cure it (Cures column), Remove Disease and the Heal skill cure it, an ability left at the minimum runs the
// row's Zero script. oSource is who gave it. 1 it took hold, 0 not (immune, saved, already diseased, no such disease).
int OW_Infect(object oTarget, int nDisease, object oSource = OBJECT_INVALID, int nDC = 0)
{
    NWNXPushObject(oTarget);
    NWNXPushInt(nDisease);
    NWNXPushObject(oSource);
    NWNXPushInt(nDC);
    NWNXCall("NWNX_OpenWinter", "Infect");
    return NWNXPopInt();
}

// Request 557 (PHB, Heal). oHealer makes a Heal check against oPatient's disease; until the next daily save the patient may use that total
// in place of the save. Returns the total, -1 when the patient has no disease.
int OW_TreatDisease(object oHealer, object oPatient)
{
    NWNXPushObject(oHealer);
    NWNXPushObject(oPatient);
    NWNXCall("NWNX_OpenWinter", "TreatDisease");
    return NWNXPopInt();
}

// Request 557. Opens a bleeding wound on oTarget: nPerRound hit points off every round, wounds stack. Stopped by a Heal check of 10 or any
// healing effect (a cure spell). 1 opened, 0 it can't bleed (dead, immune to critical hits).
int OW_Wound(object oTarget, int nPerRound, object oSource = OBJECT_INVALID)
{
    NWNXPushObject(oTarget);
    NWNXPushObject(oSource);
    NWNXPushInt(nPerRound);
    NWNXCall("NWNX_OpenWinter", "Wound");
    return NWNXPopInt();
}

// Request 557. The hit points a round oTarget is losing to bleeding wounds.
int OW_GetWoundRate(object oTarget)
{
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "WoundRate");
    return NWNXPopInt();
}

// Request 557. Stops all bleeding on oTarget (the same as a Heal check of 10 or a cure spell). Returns how many wounds ended.
int OW_StopWounds(object oTarget)
{
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "StopWounds");
    return NWNXPopInt();
}

// Request 569. The alignment code of the deity sDeity (LG LN LE NG N NE CG CN CE; the name as on the character, fork_deity.2da), "" when unknown.
string OW_GetDeityAlignment(string sDeity)
{
    NWNXPushString(sDeity);
    NWNXCall("NWNX_OpenWinter", "DeityAlignment");
    return NWNXPopString();
}

// Request 569. How many steps along the nine-alignment grid (up, down, left, right; the diagonal is not a step) oCreature's alignment is from
// sDeity's: 0 the same, 1 next to it, and so on; -1 when the deity is unknown. "Within one step" = 0 or 1.
int OW_GetDeityDistance(object oCreature, string sDeity)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sDeity);
    NWNXCall("NWNX_OpenWinter", "DeityDistance");
    return NWNXPopInt();
}

// Request 548 (XPH p.22). oMaster's psicrystal while the two are still linked: alive, in the same area, within the link range (a mile,
// or its own OW_LINK_RANGE) even if it stays elsewhere (OW_STAY). OBJECT_INVALID when it has none or it is out of reach.
object OW_GetLinkedCrystal(object oMaster)
{
    NWNXPushObject(oMaster);
    NWNXCall("NWNX_OpenWinter", "LinkedCrystal");
    return NWNXPopObject();
}

// Request 548. oMaster goes to where its linked psicrystal is (clears its actions first). 1 it went, 0 it has no linked psicrystal.
// The script gives the rule's own limits (a power's cost, once a day...) and checks the tabletop rules.
int OW_JumpToCrystal(object oMaster)
{
    NWNXPushObject(oMaster);
    NWNXCall("NWNX_OpenWinter", "JumpToCrystal");
    return NWNXPopInt();
}

// Request 533c. Binds oCreature (not a player's character) to rise again without an object, the way of a ghost (MM p.147): it
// comes back sDays dice of days after dying ("2d4"; empty unbinds) if 1d20 plus its Hit Dice reaches nDC (0: no check), where
// the object tagged sHomeTag stands, or else where its corpse lies. A failed check: it just dies. The same returns as OW_SetRebirth;
// OW_GetRebirthHours, OW_CancelRebirth and the event OW_ON_REBIRTH (no ANCHOR) work for it too. fork_rebirth.2da binds a template's
// carriers by data (see docs/FORK_API.md).
int OW_SetRevenant(object oCreature, string sDays = "2d4", int nDC = 16, string sHomeTag = "")
{
    NWNXPushObject(oCreature);
    NWNXPushString(sDays);
    NWNXPushInt(nDC);
    NWNXPushString(sHomeTag);
    NWNXCall("NWNX_OpenWinter", "RevenantBind");
    return NWNXPopInt();
}

// Hours until the corpse oCorpse rises (rounded up); 0 if it isn't waiting.
int OW_GetRebirthHours(object oCorpse)
{
    NWNXPushObject(oCorpse);
    NWNXCall("NWNX_OpenWinter", "RebirthHours");
    return NWNXPopInt();
}

// Ends the waiting of oCorpse (and unbinds it). 1 it was waiting, 0 it wasn't.
int OW_CancelRebirth(object oCorpse)
{
    NWNXPushObject(oCorpse);
    NWNXCall("NWNX_OpenWinter", "RebirthCancel");
    return NWNXPopInt();
}

// 接口 354 ②. The spirit leaves the body and acts alone (both rule sets). OW_Project makes a spirit (a copy of the player's
// own character without anything carried, tag OW_PROJECTION) that the player takes control of as of a possessed familiar,
// for fSeconds (0.0: until ended), on plane layer nLayer (0 material, 1 ethereal, 2 shadow: see OW_PlaneLayerSet). The body stays, helpless. It ends when the time
// is up, by OW_Unproject, when the spirit dies, or when the player stops driving it; the spirit fades and the NWNX event
// OW_ON_PROJECTION_END (REASON: ended, time, spirit, body, released) runs on the body. The uses a day are your own count.

// The spirit, or OBJECT_INVALID when it can't (not a player's own character, dead, driving or viewing something else).
object OW_Project(object oBody, float fSeconds = 0.0, int nLayer = 0)
{
    NWNXPushObject(oBody);
    NWNXPushFloat(fSeconds);
    NWNXPushInt(nLayer);
    NWNXCall("NWNX_OpenWinter", "Project");
    return NWNXPopObject();
}

// Calls the spirit home (give the body or the spirit). 1 ended, 2 none was out.
int OW_Unproject(object oBodyOrSpirit)
{
    NWNXPushObject(oBodyOrSpirit);
    NWNXCall("NWNX_OpenWinter", "Unproject");
    return NWNXPopInt();
}

// The spirit oBody has out; OBJECT_INVALID for none.
object OW_GetProjectionSpirit(object oBody)
{
    NWNXPushObject(oBody);
    NWNXCall("NWNX_OpenWinter", "ProjectionSpirit");
    return NWNXPopObject();
}

// The body a spirit belongs to; OBJECT_INVALID for any other creature.
object OW_GetProjectionBody(object oSpirit)
{
    NWNXPushObject(oSpirit);
    NWNXCall("NWNX_OpenWinter", "ProjectionBody");
    return NWNXPopObject();
}

// 接口 366. Class variants (the tabletop rules with the VARIANTS system; fork_vslot / fork_variant).
// The labels of the variants the creature took for the class (class row), ";" between; "" when it has none or the system is off.
string OW_GetClassVariants(object oCreature, int nClass)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nClass);
    NWNXCall("NWNX_OpenWinter", "ClassVariants");
    return NWNXPopString();
}

// Takes a variant for the class: 1 taken, 0 not a creature, -1 no such variant, -2 wrong class, -3 race, -4 has it already,
// -5 clashes with one it has, -6 too late (before the first slot it replaces; a substitution level only as that level is
// taken), -7 classic rules or the system off, -8 alignment, -9 too many substitution levels, -10 domain.
int OW_AddClassVariant(object oCreature, int nClass, string sLabel)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nClass);
    NWNXPushString(sLabel);
    NWNXCall("NWNX_OpenWinter", "AddClassVariant");
    return NWNXPopInt();
}

// TRUE when one of the creature's variants takes the place of the class's slot (fork_vslot Slot).
int OW_GetClassSlotReplaced(object oCreature, int nClass, string sSlot)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nClass);
    NWNXPushString(sSlot);
    NWNXCall("NWNX_OpenWinter", "ClassSlotReplaced");
    return NWNXPopInt();
}

// 接口 374. A swimmer with the integer OW_INK_CLOUD (radius in feet) lets out its cloud of ink where it is: a minute, once a game
// day, concealing (50%) whoever stands in it. It does so by itself when hurt in the water. Returns 1 let out, 0 no cloud for it,
// -1 not in water, -2 already today, -5 classic rules.
int OW_InkCloud(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "InkCloud");
    return NWNXPopInt();
}

// 接口 375. A swimmer with the integer OW_JET_FT (feet) shoots that far in a straight line, away from oFrom (OBJECT_INVALID:
// backwards), stopping where the water ends; once a minute. Returns 1 gone, 0 no jet for it, -1 not in water, -2 too soon, -5 classic rules.
int OW_Jet(object oCreature, object oFrom = OBJECT_INVALID)
{
    NWNXPushObject(oCreature);
    NWNXPushObject(oFrom);
    NWNXCall("NWNX_OpenWinter", "Jet");
    return NWNXPopInt();
}

// 接口 384. A creature with the integer OW_STAMPEDE = 1 is one of a herd: this sets its herd running (every such creature within
// 30 feet that is no enemy and no follower) the same straight way off, away from oFrom (OBJECT_INVALID: the nearest enemy, else
// backwards), OW_STAMPEDE_FT feet (default 60); they trample what is smaller in the way (OW_TRAMPLE dice, else 2d6; Reflex DC
// OW_STAMPEDE_DC, default 24, halves). Happens by itself when one of the herd is hurt. Returns how many ran, 0 not a herd member,
// -5 classic rules.
int OW_Stampede(object oCreature, object oFrom = OBJECT_INVALID)
{
    NWNXPushObject(oCreature);
    NWNXPushObject(oFrom);
    NWNXCall("NWNX_OpenWinter", "Stampede");
    return NWNXPopInt();
}

// 接口 424. Sets oCreature on fire for nRounds rounds (1d6 fire damage a round; water puts it out), lit by oSource (may be OBJECT_INVALID).
// Returns 1 burning, 0 cannot burn (dead, swimming, 0 rounds), -5 classic rules.
int OW_Ignite(object oCreature, int nRounds, object oSource = OBJECT_INVALID, int nDice = 1, int nSides = 6, int nDouseDC = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nRounds);
    NWNXPushObject(oSource);
    if (nDice != 1 || nSides != 6 || nDouseDC != 0)
    {
        NWNXPushInt(nDice);
        NWNXPushInt(nSides);
        NWNXPushInt(nDouseDC);
    }
    NWNXCall("NWNX_OpenWinter", "Ignite");
    return NWNXPopInt();
}

// 接口 424. Puts oCreature's fire out; bSpendMove = TRUE makes it spend a move action for it. Returns 1 put out, 2 was not burning,
// -1 no move action left, 0 not a creature, -5 classic rules.
int OW_Extinguish(object oCreature, int bSpendMove = FALSE)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(bSpendMove);
    NWNXCall("NWNX_OpenWinter", "Extinguish");
    return NWNXPopInt();
}

// 接口 424（旋风）. oCreature (one with the int OW_WHIRLWIND, an air elemental) turns into a whirlwind (bOn = TRUE) or ends it (FALSE).
// Once every 10 minutes, 1 round per 2 Hit Dice, as fast on the ground as it flies; no slam attacks meanwhile; smaller creatures
// that touch it make Reflex saves or take damage and are caught up. Returns, for bOn: 1 done, 2 already one, -1 not ready,
// -2 under water, 0 cannot, -5 classic rules; for FALSE: 1 ended, 0 it was none.
int OW_Whirlwind(object oCreature, int bOn = TRUE)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(bOn);
    NWNXCall("NWNX_OpenWinter", "Whirlwind");
    return NWNXPopInt();
}

// 接口 424. oCreature (a water elemental with OW_VORTEX = 1) turns into a whirlpool (bOn = TRUE) under water, once every 10 minutes, for
// 1 round per 2 Hit Dice, or takes its own shape again (bOn = FALSE). Returns 1 done, 2 already one, 0 not able, -1 not under water,
// -2 used in the last 10 minutes, -5 classic rules.
int OW_Vortex(object oCreature, int bOn = TRUE)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(bOn);
    NWNXCall("NWNX_OpenWinter", "Vortex");
    return NWNXPopInt();
}

// 接口 424. The whirlpool oElemental lets oVictim go (OBJECT_INVALID: everyone). Returns how many went free.
int OW_VortexRelease(object oElemental, object oVictim = OBJECT_INVALID)
{
    NWNXPushObject(oElemental);
    NWNXPushObject(oVictim);
    NWNXCall("NWNX_OpenWinter", "VortexRelease");
    return NWNXPopInt();
}

// 接口 424. The water elemental whose whirlpool holds oCreature, OBJECT_INVALID for none.
object OW_VortexHolder(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "VortexHolder");
    return NWNXPopObject();
}

// 接口 432. The sum of the highest positive and the lowest negative value of the zone variable sName among the zones oObject stands in
// (0 when none): sName "OW_ZONE_TURN" is the turning modifier (Hallow +4, Desecrate -4), "OW_ZONE_NO_UNDEAD" = 1 forbids creating undead.
int OW_ZoneMark(object oObject, string sName)
{
    NWNXPushObject(oObject);
    NWNXPushString(sName);
    NWNXCall("NWNX_OpenWinter", "ZoneMark");
    return NWNXPopInt();
}

// 接口 409. oCreature crushes ("crush") or sweeps its tail ("sweep"), if fork_bigattack.2da gives it that: every enemy within
// the reach (and, for the sweep, the half circle behind it) and small enough makes a Reflex save, DC 10 + half its Hit Dice +
// its Strength modifier, or takes the dice of its size as bludgeoning damage (the row says: half on a save, thrown down on a
// failure). A standard action. Returns how many enemies were caught, 0 none or no such attack, -5 classic rules.
int OW_BigAttack(object oCreature, string sKind)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sKind);
    NWNXCall("NWNX_OpenWinter", "BigAttack");
    return NWNXPopInt();
}

// 接口 117. How well oCreature knows a place it can teleport to: 0 very familiar, 1 studied carefully, 2 seen casually,
// 3 viewed once (PHB Teleport). nIndex -1: the chosen place. nSet 0 to 3 sets it first; -1 only asks. Returns it, -1 for no
// such place or an old engine. A place noted without it is very familiar.
int OW_PlaceFamiliar(object oCreature, int nIndex = -1, int nSet = -1)
{
    if (OW_Supports("PlaceFamiliar") != OW_YES) return -1;
    NWNXPushObject(oCreature);
    NWNXPushInt(nIndex);
    NWNXPushInt(nSet);
    NWNXCall("NWNX_OpenWinter", "PlaceFamiliar");
    if (NWNXPopInt() != OW_YES) return -1;
    return NWNXPopInt();
}

// Request 655. Asks oPC's player to choose a known place (OW_PICK_PLACE) or creature (OW_PICK_CREATURE); sScript then runs
// on oPC and reads OW_PlacePicked / OW_KnownCreaturePicked (-1: cancelled). FALSE: no player to ask, or an old engine.
const int OW_PICK_PLACE = 0;
const int OW_PICK_CREATURE = 1;
int OW_PickAsk(object oPC, int nKind, string sScript)
{
    if (OW_Supports("PickAsk") != OW_YES) return FALSE;
    NWNXPushObject(oPC);
    NWNXPushInt(nKind);
    NWNXPushString(sScript);
    NWNXCall("NWNX_OpenWinter", "PickAsk");
    return NWNXPopInt() == OW_YES;
}

// Request 655 (PHB p.274 Scrying). How well oViewer knows oTarget, and the connection it holds.
const int OW_KNOW_NONE = 0;
const int OW_KNOW_SECONDHAND = 1;
const int OW_KNOW_FIRSTHAND = 2;
const int OW_KNOW_FAMILIAR = 3;
const int OW_CONNECTION_NONE = 0;
const int OW_CONNECTION_LIKENESS = 1;
const int OW_CONNECTION_POSSESSION = 2;
const int OW_CONNECTION_BODY_PART = 3;

int OW_ScryKnowledge_(object oViewer, object oTarget, int nSet, int nConnection, int bModifier)
{
    if (OW_Supports("ScryKnowledge") != OW_YES) return 0;
    NWNXPushObject(oViewer);
    NWNXPushObject(oTarget);
    NWNXPushInt(nSet);
    NWNXPushInt(nConnection);
    NWNXCall("NWNX_OpenWinter", "ScryKnowledge");
    if (NWNXPopInt() != OW_YES) return 0;
    int nLevel = NWNXPopInt();
    int nModifier = NWNXPopInt();
    return bModifier ? nModifier : nLevel;
}

// OW_KNOW_*: a party member is familiar, a known creature firsthand, anyone else none, unless set.
int OW_ScryKnowledge(object oViewer, object oTarget) { return OW_ScryKnowledge_(oViewer, oTarget, -2, 0, FALSE); }
// Sets it (-1: back to what the engine works out).
void OW_SetScryKnowledge(object oViewer, object oTarget, int nLevel) { OW_ScryKnowledge_(oViewer, oTarget, nLevel, 0, FALSE); }
// Added to oTarget's Will save against oViewer's scrying (lower the DC by it). Classic rules: 0.
int OW_ScrySaveModifier(object oViewer, object oTarget, int nConnection = OW_CONNECTION_NONE) { return OW_ScryKnowledge_(oViewer, oTarget, -2, nConnection, TRUE); }

// Request 731 item 11: taint (Heroes of Horror). Tracks and ways of taking points away.
const int OW_TAINT_CORRUPTION = 0;
const int OW_TAINT_DEPRAVITY = 1;
const int OW_TAINT_CURE = 0;
const int OW_TAINT_ATONEMENT = 1;
const int OW_TAINT_WISH = 2;
// nWant: 0 what changed, 1 the stage, 2 the points
int OW_Taint_(object oCreature, int nTrack, int nAct, int nValue, int nExtra, int nWant)
{
    if (OW_Supports("Taint") != OW_YES) return 0;
    NWNXPushObject(oCreature);
    NWNXPushInt(nTrack);
    NWNXPushInt(nAct);
    NWNXPushInt(nValue);
    NWNXPushInt(nExtra);
    NWNXCall("NWNX_OpenWinter", "Taint");
    int nPoints = NWNXPopInt();
    int nStage = NWNXPopInt();
    int nChanged = NWNXPopInt();
    return nWant == 2 ? nPoints : nWant == 1 ? nStage : nChanged;
}
// Gains taint (a Fortitude or Will save against nSaveDC avoids it; 0: no save). Returns the points gained.
int OW_GainTaint(object oCreature, int nTrack, int nPoints, int nSaveDC = 0) { return OW_Taint_(oCreature, nTrack, 1, nPoints, nSaveDC, 0); }
// Takes points away the OW_TAINT_CURE, _ATONEMENT or _WISH way (a wish ignores nPoints). Returns the points that went.
int OW_ReduceTaint(object oCreature, int nTrack, int nPoints, int nHow = 0) { return OW_Taint_(oCreature, nTrack, 2, nPoints, nHow, 0); }
// 0 clean, 1 mild, 2 moderate, 3 severe, 4 lost.
int OW_TaintStage(object oCreature, int nTrack) { return OW_Taint_(oCreature, nTrack, 0, 0, 0, 1); }
int OW_TaintPoints(object oCreature, int nTrack) { return OW_Taint_(oCreature, nTrack, 0, 0, 0, 2); }

// Request 767 item 4 (Monster Manual, curing lycanthropy; afflicted templates "LycanAcq...", tabletop rules). nWay: 1 belladonna
// (call this from the herb; within an hour of the bite, one try; it also poisons), 2 a cleric's treatment (within three days),
// 3 a full-moon rite (Will DC 20), 4 lift it outright. Returns 1 cured, 0 the save failed, -1 not afflicted, -2 wrong time,
// -3 the herb was already tried. Remove disease, heal, remove curse and break enchantment cast as spells work by themselves.
const int OW_LYCAN_BELLADONNA = 1;
const int OW_LYCAN_TREATMENT  = 2;
const int OW_LYCAN_FULL_MOON  = 3;
const int OW_LYCAN_LIFT       = 4;
int OW_LycanCure(object oPatient, int nWay, object oHealer = OBJECT_INVALID)
{
    NWNXPushObject(oPatient);
    NWNXPushObject(oHealer);
    NWNXPushInt(nWay);
    NWNXCall("NWNX_OpenWinter", "LycanCure");
    return NWNXPopInt();
}
// Game hours since the bite that gave it; -1 unknown, -2 it has no afflicted lycanthropy.
int OW_LycanHoursSince(object oPatient) { return OW_LycanCure(oPatient, 0); }

// Request 735 item 1 (an illusion it believes). A creature no player drives takes the circle of fRadius metres at lWhere for
// dangerous ground for fSeconds: it paths round it and won't step in. fRadius 0 forgets all. Tabletop rules.
// For someone it mistakes for a friend use SetIsTemporaryFriend; for a false sound have it walk there.
void OW_BelieveHazard(object oCreature, location lWhere, float fRadius, float fSeconds)
{
    if (OW_Supports("BelieveHazard") != OW_YES) return;
    NWNXPushObject(oCreature);
    NWNXPushVector(GetPositionFromLocation(lWhere));
    NWNXPushFloat(fRadius);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "BelieveHazard");
}

// Request 735 item 6. A fire of the scene (a placeable, trigger or non-spell area with local int OW_FIRE).
int OW_SceneFire_(object oFire, int nAct, float fSeconds)
{
    if (OW_Supports("SceneFire") != OW_YES) return FALSE;
    NWNXPushObject(oFire);
    NWNXPushInt(nAct);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "SceneFire");
    float fLeft = NWNXPopFloat();
    return NWNXPopInt();
}
// Lights it with fSeconds of fuel (0.0: until put out); called again it feeds it anew. It goes out in water, under a water spell
// or out of fuel (event OW_ON_FIRE_OUT, event data CAUSE). Set local int OW_FIRE_TEMP to have it destroyed then.
void OW_LightFire(object oFire, float fSeconds = 0.0) { OW_SceneFire_(oFire, 1, fSeconds); }
void OW_PutOutFire(object oFire) { OW_SceneFire_(oFire, 0, 0.0); }
int OW_IsFireBurning(object oFire) { return OW_SceneFire_(oFire, -1, 0.0); }

// Request 734 item 3. The strongest OW_CONNECTION_* to oTarget among what oViewer carries and wears.
int OW_ScryConnection(object oViewer, object oTarget)
{
    if (OW_Supports("ScryConnection") != OW_YES) return OW_CONNECTION_NONE;
    NWNXPushObject(oViewer);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "ScryConnection");
    return NWNXPopInt();
}
int OW_ItemConnection_(object oItem, object oOf, int nSet)
{
    if (OW_Supports("ItemConnection") != OW_YES) return OW_CONNECTION_NONE;
    NWNXPushObject(oItem);
    NWNXPushObject(oOf);
    NWNXPushInt(nSet);
    NWNXCall("NWNX_OpenWinter", "ItemConnection");
    return NWNXPopInt();
}
// What oItem is to oOf. A thing oOf wore or parted with is a possession.
int OW_ItemConnection(object oItem, object oOf) { return OW_ItemConnection_(oItem, oOf, -1); }
// Makes oItem a likeness, possession or body part of oOf (OW_CONNECTION_NONE takes that back).
void OW_SetItemConnection(object oItem, object oOf, int nConnection) { OW_ItemConnection_(oItem, oOf, nConnection); }

// Request 734 item 2 (nightmare). For nHours game hours resting gives oCreature back no arcane spells; 0 lifts it.
void OW_BlockArcaneRest(object oCreature, int nHours)
{
    if (OW_Supports("BlockArcaneRest") != OW_YES) return;
    NWNXPushObject(oCreature);
    NWNXPushInt(nHours);
    NWNXCall("NWNX_OpenWinter", "BlockArcaneRest");
    NWNXPopInt();
}
// Game hours until oCreature can regain arcane spells again (0: not blocked).
int OW_ArcaneRestBlocked(object oCreature)
{
    if (OW_Supports("BlockArcaneRest") != OW_YES) return 0;
    NWNXPushObject(oCreature);
    NWNXPushInt(-1);
    NWNXCall("NWNX_OpenWinter", "BlockArcaneRest");
    return NWNXPopInt();
}

const int OW_TELEPORT_ON_TARGET = 0;
const int OW_TELEPORT_OFF_TARGET = 1;
const int OW_TELEPORT_SIMILAR = 2;
const int OW_FAMILIAR_FALSE = 4;     // a place that is not there (1d20+80)

// 接口 117. Rolls PHB Teleport's table for a place known as nFamiliarity (0 to 3 as above, 4 a false destination). A mishap
// hurts every traveller 1d10 and is rolled again as a false destination; that is done here: it returns the last outcome
// (OW_TELEPORT_ON_TARGET, _OFF_TARGET or _SIMILAR) and puts the number of mishaps and the damage EACH traveller takes in
// OW_TELEPORT_MISHAPS and OW_TELEPORT_DAMAGE on the module (the script applies the damage). Classic rules: always on
// target. An old engine: on target.
int OW_TeleportRoll(int nFamiliarity)
{
    if (OW_Supports("TeleportRoll") != OW_YES) return OW_TELEPORT_ON_TARGET;
    NWNXPushInt(nFamiliarity);
    NWNXCall("NWNX_OpenWinter", "TeleportRoll");
    if (NWNXPopInt() != OW_YES) return OW_TELEPORT_ON_TARGET;
    int nOutcome = NWNXPopInt();
    SetLocalInt(GetModule(), "OW_TELEPORT_MISHAPS", NWNXPopInt());
    SetLocalInt(GetModule(), "OW_TELEPORT_DAMAGE", NWNXPopInt());
    return nOutcome;
}

// 接口 117. An off-target landing: the step in metres to add to the place aimed at (2d10 multiplied, as a percent of the
// trip, in one of eight directions). fTripMiles is how far the trip is. The percent is left in OW_TELEPORT_PERCENT on the module.
vector OW_TeleportOffset(float fTripMiles)
{
    if (OW_Supports("TeleportOffset") != OW_YES) return Vector();
    NWNXPushFloat(fTripMiles);
    NWNXCall("NWNX_OpenWinter", "TeleportOffset");
    if (NWNXPopInt() != OW_YES) return Vector();
    vector vStep = NWNXPopVector();
    SetLocalInt(GetModule(), "OW_TELEPORT_PERCENT", NWNXPopInt());
    return vStep;
}

// 接口 117. How many miles from where it was aimed a Plane Shift lands (five percentile dice, 5 to 500). Classic rules and
// an old engine: 0.
int OW_PlaneShiftMiles()
{
    if (OW_Supports("PlaneShiftMiles") != OW_YES) return 0;
    NWNXCall("NWNX_OpenWinter", "PlaneShiftMiles");
    if (NWNXPopInt() != OW_YES) return 0;
    return NWNXPopInt();
}

// 接口 167. A walkable edge (OW_SetAreaBounds) that grows with the game calendar by itself: starts at fStart metres round
// vCentre, grows fPerDay metres a day to fCap, then fSlowPerDay a day after that (Genesis: 1 ft a day to 180 ft, then 1 ft a
// week). Saved with the area. It stops at the nearest side of the area, and then the integer OW_GROW_EDGE on the area is 1.
// fStart of 0 or less takes it away. OW_YES, OW_NO not an area, OW_OLD_ENGINE.
int OW_AreaGrowth(object oArea, vector vCentre, float fStart, float fPerDay, float fCap, float fSlowPerDay = 0.0)
{
    if (OW_Supports("AreaGrowth") != OW_YES) return OW_OLD_ENGINE;
    NWNXPushObject(oArea);
    NWNXPushFloat(vCentre.x);
    NWNXPushFloat(vCentre.y);
    NWNXPushFloat(fStart);
    NWNXPushFloat(fPerDay);
    NWNXPushFloat(fCap);
    NWNXPushFloat(fSlowPerDay);
    NWNXCall("NWNX_OpenWinter", "AreaGrowth");
    return NWNXPopInt() == 1 ? OW_YES : OW_NO;
}

// 接口 167. Raises the radius an area's growth grows to by fMetres (casting Genesis again): what has grown is kept, the fast
// rate goes on. OW_YES; OW_NO when the area has no growth or is not an area; OW_OLD_ENGINE.
int OW_AreaGrowthExtend(object oArea, float fMetres)
{
    if (OW_Supports("AreaGrowthExtend") != OW_YES) return OW_OLD_ENGINE;
    NWNXPushObject(oArea);
    NWNXPushFloat(fMetres);
    NWNXCall("NWNX_OpenWinter", "AreaGrowthExtend");
    return NWNXPopInt() == 1 ? OW_YES : OW_NO;
}

// 接口 430. Zones: a round piece inside an area (Genesis "in place"), made while the game runs. It has an edge nobody crosses (walking, flying,
// pathfinding all go round), a radius that can be set or grow by the calendar, and its own variables that the rules read inside it as they
// read a trigger's (OW_NO_AIR, OW_COLD, OW_HEAT, OW_DIFFICULT, OW_SHELTER, OW_TERRAIN ...). Saved with the area. Zone numbers are 1 and up.
// The radius is at least 1 m, and no more than reaches the nearest side of the area. Returns the zone's number; 0 when none was made or the
// engine is old; -1 when oArea is not an area.
int OW_ZoneCreate(object oArea, vector vCentre, float fRadius, string sTag = "")
{
    if (OW_Supports("ZoneCreate") != OW_YES) return 0;
    NWNXPushObject(oArea);
    NWNXPushFloat(vCentre.x);
    NWNXPushFloat(vCentre.y);
    NWNXPushFloat(fRadius);
    NWNXPushString(sTag);
    NWNXCall("NWNX_OpenWinter", "ZoneCreate");
    return NWNXPopInt();
}

// 接口 430. Takes a zone away with its variables and its water. OW_YES; OW_NO no such zone; OW_OLD_ENGINE.
int OW_ZoneRemove(object oArea, int nZone)
{
    if (OW_Supports("ZoneRemove") != OW_YES) return OW_OLD_ENGINE;
    NWNXPushObject(oArea);
    NWNXPushInt(nZone);
    NWNXCall("NWNX_OpenWinter", "ZoneRemove");
    return NWNXPopInt() == 1 ? OW_YES : OW_NO;
}

// 接口 430. Sets the radius (metres) for good: any growth stops. OW_YES; OW_NO no such zone; OW_OLD_ENGINE.
int OW_ZoneSetRadius(object oArea, int nZone, float fRadius)
{
    if (OW_Supports("ZoneRadius") != OW_YES) return OW_OLD_ENGINE;
    NWNXPushObject(oArea);
    NWNXPushInt(nZone);
    NWNXPushFloat(fRadius);
    NWNXCall("NWNX_OpenWinter", "ZoneRadius");
    return NWNXPopInt() == 1 ? OW_YES : OW_NO;
}

// 接口 430. As OW_AreaGrowth, for a zone: starts at fStart metres now, grows fPerDay metres a day to fCap, then fSlowPerDay a day (Genesis: 1 ft a
// day to 180 ft, then 1 ft a week). Stops at the nearest side of the area. fStart of 0 or less ends the growth and keeps the radius.
// OW_YES; OW_NO no such zone; OW_OLD_ENGINE.
int OW_ZoneGrowth(object oArea, int nZone, float fStart, float fPerDay, float fCap, float fSlowPerDay = 0.0)
{
    if (OW_Supports("ZoneGrowth") != OW_YES) return OW_OLD_ENGINE;
    NWNXPushObject(oArea);
    NWNXPushInt(nZone);
    NWNXPushFloat(fStart);
    NWNXPushFloat(fPerDay);
    NWNXPushFloat(fCap);
    NWNXPushFloat(fSlowPerDay);
    NWNXCall("NWNX_OpenWinter", "ZoneGrowth");
    return NWNXPopInt() == 1 ? OW_YES : OW_NO;
}

// 接口 430. Raises the radius a zone's growth grows to by fMetres (casting again): what has grown is kept. OW_YES; OW_NO no such zone or it doesn't grow;
// OW_OLD_ENGINE.
int OW_ZoneGrowthExtend(object oArea, int nZone, float fMetres)
{
    if (OW_Supports("ZoneGrowthExtend") != OW_YES) return OW_OLD_ENGINE;
    NWNXPushObject(oArea);
    NWNXPushInt(nZone);
    NWNXPushFloat(fMetres);
    NWNXCall("NWNX_OpenWinter", "ZoneGrowthExtend");
    return NWNXPopInt() == 1 ? OW_YES : OW_NO;
}

// 接口 430. Opens (TRUE) or closes (FALSE) the zone's edge: while it is open anybody crosses. A script lets its owner and friends in by opening
// it, then closing it again; who is across is not moved. OW_YES; OW_NO no such zone; OW_OLD_ENGINE.
int OW_ZoneOpen(object oArea, int nZone, int bOpen)
{
    if (OW_Supports("ZoneOpen") != OW_YES) return OW_OLD_ENGINE;
    NWNXPushObject(oArea);
    NWNXPushInt(nZone);
    NWNXPushInt(bOpen);
    NWNXCall("NWNX_OpenWinter", "ZoneOpen");
    return NWNXPopInt() == 1 ? OW_YES : OW_NO;
}

// 接口 430. The number of the zone an object stands in, 0 when in none (the smallest when zones lie inside each other). For furniture and the like.
int OW_ZoneOf(object oObject)
{
    if (OW_Supports("ZoneOf") != OW_YES) return 0;
    NWNXPushObject(oObject);
    NWNXCall("NWNX_OpenWinter", "ZoneOf");
    return NWNXPopInt();
}

// 接口 430. The number of the zone at a place of the area (vAt's x and y), 0 for none.
int OW_ZoneAt(object oArea, vector vAt)
{
    if (OW_Supports("ZoneAt") != OW_YES) return 0;
    NWNXPushObject(oArea);
    NWNXPushFloat(vAt.x);
    NWNXPushFloat(vAt.y);
    NWNXCall("NWNX_OpenWinter", "ZoneAt");
    return NWNXPopInt();
}

// 接口 430. The number of the nIndex-th zone (from 0) with the tag, 0 for none; an empty tag means any.
int OW_ZoneFind(object oArea, string sTag = "", int nIndex = 0)
{
    if (OW_Supports("ZoneFind") != OW_YES) return 0;
    NWNXPushObject(oArea);
    NWNXPushString(sTag);
    NWNXPushInt(nIndex);
    NWNXCall("NWNX_OpenWinter", "ZoneFind");
    return NWNXPopInt();
}

// 接口 430. A float about a zone: "radius" (metres, now), "x", "y" (the centre), "cap" (what it grows to), "rate" (metres a day it grows by now),
// "open" (1 or 0), "growing" (1 or 0); "count" is how many zones the area has (nZone ignored). -1 for no such zone or thing, and on an old engine.
float OW_ZoneInfo(object oArea, int nZone, string sWhat)
{
    if (OW_Supports("ZoneInfo") != OW_YES) return -1.0;
    NWNXPushObject(oArea);
    NWNXPushInt(nZone);
    NWNXPushString(sWhat);
    NWNXCall("NWNX_OpenWinter", "ZoneInfo");
    return NWNXPopFloat();
}

// 接口 430. A zone's own variables. The rules read these names inside the zone as they read a trigger's (or the area's): OW_NO_AIR (1; -1 air in
// a zone of a no-air area), OW_COLD, OW_HEAT, OW_DUST, OW_DIFFICULT (1, 2; -1 a path), OW_SHELTER, OW_SHADE, OW_TERRAIN (string)...
// Zone only: OW_ZONE_WATER (float feet the water stands higher inside, negative lower; kept on the zone's circle as it grows),
// OW_ZONE_SUN_FOG, OW_ZONE_MOON_FOG (0 to 255), OW_ZONE_SKYBOX, OW_ZONE_WEATHER (0 clear, 1 rain, 2 snow), OW_ZONE_MUSIC_DAY, OW_ZONE_MUSIC_NIGHT,
// OW_ZONE_MUSIC_BATTLE (ambientmusic.2da rows): a player inside is sent these for himself, and the area's own on leaving. Giving 0 (or "") takes
// a variable away. OW_YES; OW_NO no such zone; OW_OLD_ENGINE.
int OW_ZoneSetInt(object oArea, int nZone, string sName, int nValue)
{
    if (OW_Supports("ZoneSetInt") != OW_YES) return OW_OLD_ENGINE;
    NWNXPushObject(oArea);
    NWNXPushInt(nZone);
    NWNXPushString(sName);
    NWNXPushInt(nValue);
    NWNXCall("NWNX_OpenWinter", "ZoneSetInt");
    return NWNXPopInt() == 1 ? OW_YES : OW_NO;
}

int OW_ZoneSetFloat(object oArea, int nZone, string sName, float fValue)
{
    if (OW_Supports("ZoneSetFloat") != OW_YES) return OW_OLD_ENGINE;
    NWNXPushObject(oArea);
    NWNXPushInt(nZone);
    NWNXPushString(sName);
    NWNXPushFloat(fValue);
    NWNXCall("NWNX_OpenWinter", "ZoneSetFloat");
    return NWNXPopInt() == 1 ? OW_YES : OW_NO;
}

int OW_ZoneSetString(object oArea, int nZone, string sName, string sValue)
{
    if (OW_Supports("ZoneSetString") != OW_YES) return OW_OLD_ENGINE;
    NWNXPushObject(oArea);
    NWNXPushInt(nZone);
    NWNXPushString(sName);
    NWNXPushString(sValue);
    NWNXCall("NWNX_OpenWinter", "ZoneSetString");
    return NWNXPopInt() == 1 ? OW_YES : OW_NO;
}

int OW_ZoneGetInt(object oArea, int nZone, string sName)
{
    if (OW_Supports("ZoneGetInt") != OW_YES) return 0;
    NWNXPushObject(oArea);
    NWNXPushInt(nZone);
    NWNXPushString(sName);
    NWNXCall("NWNX_OpenWinter", "ZoneGetInt");
    return NWNXPopInt();
}

float OW_ZoneGetFloat(object oArea, int nZone, string sName)
{
    if (OW_Supports("ZoneGetFloat") != OW_YES) return 0.0;
    NWNXPushObject(oArea);
    NWNXPushInt(nZone);
    NWNXPushString(sName);
    NWNXCall("NWNX_OpenWinter", "ZoneGetFloat");
    return NWNXPopFloat();
}

string OW_ZoneGetString(object oArea, int nZone, string sName)
{
    if (OW_Supports("ZoneGetString") != OW_YES) return "";
    NWNXPushObject(oArea);
    NWNXPushInt(nZone);
    NWNXPushString(sName);
    NWNXCall("NWNX_OpenWinter", "ZoneGetString");
    return NWNXPopString();
}

// 接口 DS-01. oCreature (Trap Breaker) attacks the found trap oTrap in melee to disarm it. Returns 1 disarmed, 2 missed (the trap went off
// on it), 0 cannot, -1 no standard action, -5 classic rules.
int OW_TrapBreak(object oCreature, object oTrap)
{
    NWNXPushObject(oCreature);
    NWNXPushObject(oTrap);
    NWNXCall("NWNX_OpenWinter", "TrapBreak");
    return NWNXPopInt();
}

// 接口 DS-06. The bonus oCreature (Dungeon Crasher) has against traps: to saves (the engine adds it) and to armour class against a trap's attack.
int OW_TrapGuard(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "TrapGuard");
    return NWNXPopInt();
}

// 接口 DS-06. The bonus to oCreature's Strength check to break a door, a wall or the like.
int OW_BreakBonus(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "BreakBonus");
    return NWNXPopInt();
}

// 接口 251/440. The trap oTrap's attack roll against oVictim (d20 + its OW_TRAP_ATTACK or traps.2da ForkAttack, against armour class with trap sense and trap
// guard). Returns 1 hit, 0 miss, -1 the trap makes no attack roll or the rules are classic. The engine rolls it itself when such a trap goes off.
int OW_TrapAttack(object oTrap, object oVictim)
{
    NWNXPushObject(oTrap);
    NWNXPushObject(oVictim);
    NWNXCall("NWNX_OpenWinter", "TrapAttack");
    return NWNXPopInt();
}

// 接口 440. oCreature bursts the locked door or container oTarget open with a Strength check (standard action; DC OW_BREAK_DC or by hardness).
// Returns 1 it gave way, 0 held, -1 no standard action, -2 cannot be tried, -5 classic rules.
int OW_ForceOpen(object oCreature, object oTarget)
{
    NWNXPushObject(oCreature);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "ForceOpen");
    return NWNXPopInt();
}

// 接口 438. Gives the phylactery golem oGolem the spell-like abilities its string OW_GRISGOL_SPELLS names (one use a day each, caster level 20,
// save DC 10 + half the spell level). Returns how many were added. Call it after setting the string on a golem that already exists.
int OW_Grisgol(object oGolem)
{
    NWNXPushObject(oGolem);
    NWNXCall("NWNX_OpenWinter", "Grisgol");
    return NWNXPopInt();
}

// 接口 440. The rope golem oGolem falls into a heap (bHeap = TRUE; once a day, it can't move or fight, heals 10 a round) or gets up (FALSE).
// Returns 1 done, 0 cannot, -1 already used today, -5 classic rules.
int OW_Disassemble(object oGolem, int bHeap = TRUE)
{
    NWNXPushObject(oGolem);
    NWNXPushInt(bHeap);
    NWNXCall("NWNX_OpenWinter", "Disassemble");
    return NWNXPopInt();
}

// The divine class (classes.2da row) the transformed dragon's caster levels go to (fork_castshift feat; request 445), or -1 (no creature, no divine
// transformation, no divine class).
int OW_GetCastShiftClass(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "CastShiftClass");
    return NWNXPopInt();
}

// Chooses that class (a divine spellcasting class the creature has levels in); -1 goes back to the first. 1 done, 0 not such a class.
int OW_ChooseCastShiftClass(object oCreature, int nClass)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nClass);
    NWNXCall("NWNX_OpenWinter", "ChooseCastShiftClass");
    return NWNXPopInt();
}

// Request 457: the Message spell's whisper link (3.5 PHB p.253). Links oCaster and oTarget for fSeconds: while it lasts a line
// either whispers goes to those linked to it and to nobody else. nMax is the most oCaster may have linked (its caster level).
// Returns 1 linked, 4 it was linked already (time starts over), 2 oCaster has nMax linked, 3 a bad argument, 5 classic rules
// (the spell then does nothing). ApiLevel 68.
int OW_MessageLink(object oCaster, object oTarget, float fSeconds, int nMax)
{
    NWNXPushObject(oCaster);
    NWNXPushObject(oTarget);
    NWNXPushFloat(fSeconds);
    NWNXPushInt(nMax);
    NWNXCall("NWNX_OpenWinter", "MessageLink");
    return NWNXPopInt();
}

// How many creatures oCaster is linked to by Message now (links that ran out are let go). ApiLevel 68.
int OW_MessageLinked(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "MessageLinked");
    return NWNXPopInt();
}

// Request 456 item 28: the save DC of the spell cast that made oEffect (an effect read with GetFirstEffect or made in the spell's
// own script), or -1 when it did not come from a cast or the cast is not known. A script that wants to let the creature save again
// (a fear it shakes off, Song of Hope) saves against this with WillSave(...SAVING_THROW_TYPE_FEAR) and removes the effect.
// ApiLevel 92.
int OW_EffectSaveDC(effect eEffect)
{
    NWNXPushEffect(eEffect);
    NWNXCall("NWNX_OpenWinter", "EffectSaveDC");
    return NWNXPopInt();
}

// Request 456 item 20: a dying oCreature stops bleeding and stays stable until it is up: the hit point changes it has while dying
// end without their last tick, and none that takes hit points lands (the usual way of stopping a bleed brings it back). 1 done,
// 0 it is not dying. OW_IsStable: 1 while it is dying and held stable. ApiLevel 97.
int OW_Stabilize(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "Stabilize");
    return NWNXPopInt();
}

int OW_IsStable(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "IsStable");
    return NWNXPopInt();
}

// Request 456 item 30: sends oCreature back to the plane it is native to (a player to where it left the Material Plane). Returns
// what OW_PlaneTravel returns, and -5 when it is not extraplanar where it is. nFlags as OW_PlaneTravel's (4: an anchor doesn't hold).
// ApiLevel 97.
int OW_SendHome(object oCreature, int nFlags = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nFlags);
    NWNXCall("NWNX_OpenWinter", "SendHome");
    return NWNXPopInt();
}

// Request 457: the picks a race leaves to the player (fork_race_choice.2da). OW_RacePick picks nFeat in sGroup for oCreature
// (-1 finishes the group with what is picked): 1 done, 2 no such group or option, 3 already finished, 4 as many picked as allowed,
// 5 classic rules (every option is given), 6 too few to finish. OW_RacePicked: what it picked there ("feat,feat"; "" nothing).
// OW_RacePickFinished: TRUE once the group is finished. ApiLevel 105.
int OW_RacePick(object oCreature, string sGroup, int nFeat)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sGroup);
    NWNXPushInt(nFeat);
    NWNXCall("NWNX_OpenWinter", "RacePick");
    return NWNXPopInt();
}

string OW_RacePicked(object oCreature, string sGroup)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sGroup);
    NWNXCall("NWNX_OpenWinter", "RacePicked");
    return NWNXPopString();
}

int OW_RacePickFinished(object oCreature, string sGroup)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sGroup);
    NWNXCall("NWNX_OpenWinter", "RacePickFinished");
    return NWNXPopInt();
}

// 接口 488. Narration for the players: a banner on the client and the text in the chat log. oTarget a player's creature: that player;
// an area: the players in it; GetModule() or OBJECT_INVALID: every player. nStyle 0 plain, 1 scene title, 2 the DM's whisper.
// Returns how many players got it (0 on an old engine, which shows nothing: use SendMessageToPC there).
int OW_Narrate(object oTarget, string sText, int nStyle = 0)
{
    NWNXPushObject(oTarget);
    NWNXPushString(sText);
    NWNXPushInt(nStyle);
    NWNXCall("NWNX_OpenWinter", "Narrate");
    return NWNXPopInt();
}

// 接口 490. Quests made at run time, not in module.jrl. oPC (and with bParty the players of their party) gets the journal entry
// sId (any text, at most 48 characters): sTitle, sText, nState 0 going / 1 done / 2 failed, sSource who gave it. Written again with
// the same sId it is changed. Kept with the character. Returns how many players got it (0 on an old engine).
int OW_JournalSetDynamic(object oPC, string sId, string sTitle, string sText, int nState = 0, string sSource = "", int bParty = FALSE)
{
    NWNXPushObject(oPC);
    NWNXPushString(sId);
    NWNXPushString(sTitle);
    NWNXPushString(sText);
    NWNXPushInt(nState);
    NWNXPushString(sSource);
    NWNXPushInt(bParty);
    NWNXCall("NWNX_OpenWinter", "JournalSetDynamic");
    return NWNXPopInt();
}

// Takes the dynamic quest sId out of the journal (of the party too with bParty). Returns how many players had it.
int OW_JournalRemoveDynamic(object oPC, string sId, int bParty = FALSE)
{
    NWNXPushObject(oPC);
    NWNXPushString(sId);
    NWNXPushInt(bParty);
    NWNXCall("NWNX_OpenWinter", "JournalRemoveDynamic");
    return NWNXPopInt();
}

// The state of oPC's dynamic quest sId: 0 going, 1 done, 2 failed, -1 none (and on an old engine).
int OW_JournalDynamicState(object oPC, string sId)
{
    NWNXPushObject(oPC);
    NWNXPushString(sId);
    NWNXPushInt(0);
    NWNXCall("NWNX_OpenWinter", "JournalDynamic");
    return NWNXPopInt();
}

// How many dynamic quests oPC has.
int OW_JournalDynamicCount(object oPC)
{
    NWNXPushObject(oPC);
    NWNXPushString("");
    NWNXPushInt(1);
    NWNXCall("NWNX_OpenWinter", "JournalDynamic");
    return NWNXPopInt();
}

// Of the nth (from 0, oldest first) dynamic quest of oPC: nWhat 2 its id, 3 its title, 4 its text, 5 who gave it. Empty when there is none.
string OW_JournalDynamicInfo(object oPC, int nIndex, int nWhat = 2)
{
    NWNXPushObject(oPC);
    NWNXPushString(IntToString(nIndex));
    NWNXPushInt(nWhat);
    NWNXCall("NWNX_OpenWinter", "JournalDynamic");
    return NWNXPopString();
}

// Request 568. oItem's relic state for whoever carries it: 0 off, 1 the base effect only, 2 tier 1 powers, 3 tier 2 powers.
int OW_GetRelicState(object oItem)
{
    NWNXPushObject(oItem);
    NWNXCall("NWNX_OpenWinter", "RelicState");
    return NWNXPopInt();
}

// Request 568. Opens the divine connection of oItem's relic at nTier (1 or 2) for its carrier: gives up one divine spell slot of the tier's level in the
// class at position nClassIndex (kept until the next rest), or nothing for a True Believer of enough level. TRUE when the connection is open.
int OW_OpenRelicConnection(object oItem, int nTier, int nClassIndex)
{
    NWNXPushObject(oItem);
    NWNXPushInt(nTier);
    NWNXPushInt(nClassIndex);
    NWNXCall("NWNX_OpenWinter", "RelicOpen");
    return NWNXPopInt();
}

// Request 568. Ends the carrier's connection with oItem; the kept slot comes back unused. TRUE when there was one.
int OW_CloseRelicConnection(object oItem)
{
    NWNXPushObject(oItem);
    NWNXCall("NWNX_OpenWinter", "RelicClose");
    return NWNXPopInt();
}

// Request 584: a dragoncrafter harvests the parts of a dead dragon (fork_dragonpart.2da) onto oHarvester.
// Returns the number of items made, -1 not a dead dragon, -2 harvested already, -3 classic rules or no table.
int OW_HarvestDragon(object oDragon, object oHarvester)
{
    NWNXPushObject(oDragon);
    NWNXPushObject(oHarvester);
    NWNXCall("NWNX_OpenWinter", "HarvestDragon");
    return NWNXPopInt();
}

// Request 582: binds the elemental of property sLabel (fork_elembound.2da) into oItem at caster level nCasterLevel.
// Returns 1 bound, 0 no item, -1 no such property, -2 not that kind of item (weapon or armour), -3 caster level too low, -4 already bound, -5 classic rules.
int OW_BindElemental(object oItem, string sLabel, int nCasterLevel)
{
    NWNXPushObject(oItem);
    NWNXPushString(sLabel);
    NWNXPushInt(nCasterLevel);
    NWNXCall("NWNX_OpenWinter", "BindElemental");
    return NWNXPopInt();
}

// Request 589: whether oCreature has met the need sName (fork_template_cond.2da, Kind need) since it last came due: TRUE fed. A script
// calls it when the creature eats, rests and the like; the clock starts again. ApiLevel 305.
int OW_TemplateFed(object oCreature, string sName)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sName);
    NWNXCall("NWNX_OpenWinter", "TemplateFed");
    int nStatus = NWNXPopInt();
    int nFed = NWNXPopInt();
    return nStatus == 1 && nFed;
}

// Request 591: the picks a template leaves to the player (fork_race_choice.2da rows with a Template). OW_TemplatePick picks sOption
// (a Row label or a feat number; "" finishes the group with what is picked) in sGroup for oCreature: 1 done, 2 no such group or
// option, 3 already finished, 4 as many picked as allowed, 5 classic rules, 6 too few to finish. A creature that is not a player's
// and picks nothing takes the first options by itself. OW_TemplatePicked: what it picked there ("option,option"; "" nothing). ApiLevel 307.
int OW_TemplatePick(object oCreature, string sGroup, string sOption)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sGroup);
    NWNXPushString(sOption);
    NWNXCall("NWNX_OpenWinter", "TemplatePick");
    return NWNXPopInt();
}

string OW_TemplatePicked(object oCreature, string sGroup)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sGroup);
    NWNXCall("NWNX_OpenWinter", "TemplatePicked");
    return NWNXPopString();
}

// Request 594: a creature of a template with CommandLimit (words) is told something of nWords words. TRUE it understands it (always, up to
// the limit); FALSE it does not (10 in 100 for each word over, at most 90; it is confused for a round). ApiLevel 308.
int OW_TemplateCommand(object oCreature, int nWords)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nWords);
    NWNXCall("NWNX_OpenWinter", "TemplateCommand");
    return NWNXPopInt();
}

// Request 582: the command of burning elemental armour: while it flares, melee strikers without reach burn. Returns the uses left today, -1 if it can't.
int OW_ElemFlare(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ElemFlare");
    return NWNXPopInt();
}

// Request 693: the level oCreature's features of class nClass go by (GetLevelByClass plus what a Legacy Champion gave it).
int OW_GetEffectiveClassLevel(object oCreature, int nClass)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nClass);
    NWNXCall("NWNX_OpenWinter", "EffectiveClassLevel");
    return NWNXPopInt();
}

// Request 699: how many times oCreature has nFeat: 0 without it, more than 1 when a class variant let it be picked again.
int OW_GetFeatTimes(object oCreature, int nFeat)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nFeat);
    NWNXCall("NWNX_OpenWinter", "FeatTimes");
    return NWNXPopInt();
}

// Request 691: whirlwind armour: oCreature becomes a whirlwind (again while it lasts: ends it). Uses left today, -1 can't.
int OW_ElemWhirl(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ElemWhirl");
    return NWNXPopInt();
}

// Request 563 item 2: TRUE if oCreature can be teleported to lTo: it isn't anchored (a dimensional anchor, PRC_DISABLE_CREATURE_TELEPORT or
// PRC_DimAnch) and no area bars it (PRC_DISABLE_TELEPORTATION_IN_AREA: bit 1 out of the area, bit 2 into it). Old engine: TRUE.
int OW_CanTeleport(object oCreature, location lTo)
{
    NWNXPushObject(oCreature);
    NWNXPushLocation(lTo);
    NWNXCall("NWNX_OpenWinter", "CanTeleport");
    if (NWNXPopInt() != OW_YES) return TRUE;
    return NWNXPopInt();
}

// Request 596: door states beyond locked (OW_DOOR_STATE; tabletop rules). Bits: 1 stuck, 2 barred, 4 secret; a door with any bit set will
// not open (it opens itself still). OW_DoorState gets them, OW_SetDoorState sets them (0 clears all; returns 1 done), OW_ClearDoorState
// takes the bits of nMask away and returns the bits that were taken (psionic knock, a search that finds the secret door). ApiLevel 309.
int OW_DoorState(object oDoor)
{
    NWNXPushObject(oDoor);
    NWNXCall("NWNX_OpenWinter", "DoorState");
    return NWNXPopInt();
}

int OW_SetDoorState(object oDoor, int nBits)
{
    NWNXPushObject(oDoor);
    NWNXPushInt(nBits);
    NWNXCall("NWNX_OpenWinter", "PutDoorState");
    return NWNXPopInt();
}

int OW_ClearDoorState(object oDoor, int nMask = 7)
{
    NWNXPushObject(oDoor);
    NWNXPushInt(nMask);
    NWNXCall("NWNX_OpenWinter", "ClearDoorState");
    return NWNXPopInt();
}

// Request 596: oCreature's weight in pounds (the integer OW_WEIGHT, else appearance.2da ForkWeight, else the PHB average of its size). ApiLevel 309.
int OW_CreatureWeight(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "CreatureWeight");
    return NWNXPopInt();
}

// Request 596 item 3: the slope of the ground ahead of oCreature (where it faces, 1.5 m on) in percent, positive going up; 0 level, no ground or classic rules. About 35 or more is a slope the Mountain Warrior speaks of. ApiLevel 323.
int OW_GroundSlope(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "GroundSlope");
    return NWNXPopInt();
}

// Request 597 item 11: oCreature comes down slowly for nRounds rounds (feather fall, 60 feet a round, no fall damage); call it when a flight ends.
// Returns 1 done. ApiLevel 312.
int OW_SlowFall(object oCreature, int nRounds)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nRounds);
    NWNXCall("NWNX_OpenWinter", "SlowFall");
    return NWNXPopInt();
}

// Request 597 items 14-16: starts a detection cone for oCaster (kept up by concentration). sKind: "Magic", "Psionic", "Hostile", "Life" (or one a system
// registered); nSpell the spell for the concentration; nRounds how long; fRange metres; fCone degrees (90 is a quarter circle); nFlags 1 only the important auras,
// 2 merge a group, 4 pass over creatures with hidden life signs (OW_HIDE_LIFE). Spells that ended linger as dim auras. Round 1 tells if there is an aura, round 2 how many and the strongest, round 3 on each one's place and strength (and kind, on a Spellcraft check);
// an overwhelming aura dazzles (Will or stunned a round). Returns 1 begun. ApiLevel 326.
int OW_DetectConeBegin(object oCaster, string sKind, int nSpell, int nRounds, float fRange, float fCone = 90.0, int nFlags = 0)
{
    NWNXPushObject(oCaster);
    NWNXPushString(sKind);
    NWNXPushInt(nSpell);
    NWNXPushInt(nRounds);
    NWNXPushFloat(fRange);
    NWNXPushFloat(fCone);
    NWNXPushInt(nFlags);
    NWNXCall("NWNX_OpenWinter", "DetectConeBegin");
    return NWNXPopInt();
}

// Request 597: oCaster turns the cone to fFacing degrees; the rounds start again. Returns 1 if a detection was going.
int OW_DetectConeTurn(object oCaster, float fFacing)
{
    NWNXPushObject(oCaster);
    NWNXPushFloat(fFacing);
    NWNXCall("NWNX_OpenWinter", "DetectConeTurn");
    return NWNXPopInt();
}

// Request 597: oCaster stops the detection.
void OW_DetectConeEnd(object oCaster)
{
    NWNXPushObject(oCaster);
    NWNXCall("NWNX_OpenWinter", "DetectConeEnd");
    NWNXPopInt();
}

// Request 597 item 10 (psionic resonance, tabletop rules): oMember joins oLeader's group. The group moves at 10 feet; experience given to one of them is shared evenly.
// Returns 1 joined. ApiLevel 327.
int OW_ResonanceJoin(object oLeader, object oMember)
{
    NWNXPushObject(oLeader);
    NWNXPushObject(oMember);
    NWNXCall("NWNX_OpenWinter", "ResonanceJoin");
    return NWNXPopInt();
}

// A member leaves of its own will (the leader leaving ends the group). Returns 1 if it was in a group.
int OW_ResonanceLeave(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ResonanceLeave");
    return NWNXPopInt();
}

// The leader of oCreature's group, OBJECT_INVALID when it is in none (a leader is its own leader).
object OW_ResonanceLeader(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ResonanceLeader");
    return NWNXPopObject();
}

// The leader moves up to nPoints of nAbility's damage (ABILITY_*) from oFrom to oTo, both in the group. Returns how many moved.
int OW_ResonanceAssign(object oLeader, object oFrom, object oTo, int nAbility, int nPoints)
{
    NWNXPushObject(oLeader);
    NWNXPushObject(oFrom);
    NWNXPushObject(oTo);
    NWNXPushInt(nAbility);
    NWNXPushInt(nPoints);
    NWNXCall("NWNX_OpenWinter", "ResonanceAssign");
    return NWNXPopInt();
}

// Request 597 item 12 (DMG lava, tabletop rules with the Environment rule): oCreature is in lava this round, nLevel 1 contact (2d6 fire a round) or 2 immersed
// (20d6 and no air); the harm goes on 1d3 rounds at half after. A trigger, zone or area with the integer OW_LAVA (1, 2) does it without a script. ApiLevel 328.
void OW_LavaTouch(object oCreature, int nLevel)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nLevel);
    NWNXCall("NWNX_OpenWinter", "LavaTouch");
    NWNXPopInt();
}

// Request 610: oCreature starts performing the song sLabel (fork_song.2da: the feat and the ranks it asks for; kept up by concentration, ends with it or after its Rounds).
// While it does, the fork_auraeffect rows with that label in their Song column are the aura it spreads. Returns 1 begun. ApiLevel 329.
int OW_SongBegin(object oCreature, string sLabel)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sLabel);
    NWNXCall("NWNX_OpenWinter", "SongBegin");
    return NWNXPopInt();
}

// oCreature stops its song. Returns 1 if it was performing.
int OW_SongEnd(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "SongEnd");
    return NWNXPopInt();
}

// Request 603 (tabletop rules): calls oMaster's special mount from row nRow of fork_mount (the class and level it needs, the variant) with the steps of fork_companion_mod
// (Assoc Mount, Class, MinLevel) put on it. Returns the mount, OBJECT_INVALID when it can't. ApiLevel 330.
object OW_MountCall(object oMaster, int nRow)
{
    NWNXPushObject(oMaster);
    NWNXPushInt(nRow);
    NWNXCall("NWNX_OpenWinter", "MountCall");
    return NWNXPopObject();
}

// Calls oMaster's cohort from row nRow of fork_cohort (DMG Leadership: its level less LevelAdj within OW_CohortLimit). Returns the cohort, OBJECT_INVALID when it can't.
object OW_CohortCall(object oMaster, int nRow)
{
    NWNXPushObject(oMaster);
    NWNXPushInt(nRow);
    NWNXCall("NWNX_OpenWinter", "CohortCall");
    return NWNXPopObject();
}

// The highest cohort level oMaster's Leadership allows (levels + Charisma modifier + its integer OW_LEADER_MOD, the DMG table, at most two under its own level).
int OW_CohortLimit(object oMaster)
{
    NWNXPushObject(oMaster);
    NWNXCall("NWNX_OpenWinter", "CohortLimit");
    return NWNXPopInt();
}

// A spirit companion keeps spell energy of nSpellLevel (room set by fork_companion_mod Stat Store). Returns 1 kept. OW_SpiritSpend takes it back out, 1 if it held it.
int OW_SpiritKeep(object oCompanion, int nSpellLevel)
{
    NWNXPushObject(oCompanion);
    NWNXPushInt(nSpellLevel);
    NWNXCall("NWNX_OpenWinter", "SpiritKeep");
    return NWNXPopInt();
}

int OW_SpiritSpend(object oCompanion, int nSpellLevel)
{
    NWNXPushObject(oCompanion);
    NWNXPushInt(nSpellLevel);
    NWNXCall("NWNX_OpenWinter", "SpiritSpend");
    return NWNXPopInt();
}

// A dragon familiar (fork_companion_mod Stat Breath) breathes a 9 m cone towards oTarget; Reflex for half; not again for 1d4 rounds. Returns how many it hurt, -1 when it can't.
int OW_BreathBlow(object oCreature, object oTarget)
{
    NWNXPushObject(oCreature);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "BreathBlow");
    return NWNXPopInt();
}

// Request 628 (tabletop rules): oCreature picks the spell-like ability nSpell for its feat nFeat (a row of fork_slameta: Empower, Maximize, Quicken or Heighten Spell-Like Ability). Returns 1 chosen. ApiLevel 331.
int OW_SlaMetaChoose(object oCreature, int nFeat, int nSpell)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nFeat);
    NWNXPushInt(nSpell);
    NWNXCall("NWNX_OpenWinter", "SlaMetaChoose");
    return NWNXPopInt();
}

// Casts the ability chosen for nFeat in the feat's metamagic form at oTarget, at nCasterLevel, the ability being of nSpellLevel (it must be at most half the caster level less
// the row's LevelCut). It spends the feat's own uses (PerDay, 3), not the ability's. Returns 1 cast.
int OW_SlaMetaCast(object oCreature, int nFeat, object oTarget, int nCasterLevel, int nSpellLevel)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nFeat);
    NWNXPushObject(oTarget);
    NWNXPushInt(nCasterLevel);
    NWNXPushInt(nSpellLevel);
    NWNXCall("NWNX_OpenWinter", "SlaMetaCast");
    return NWNXPopInt();
}

// The uses of the feat nFeat's metamagic form left today.
int OW_SlaMetaLeft(object oCreature, int nFeat)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nFeat);
    NWNXCall("NWNX_OpenWinter", "SlaMetaLeft");
    return NWNXPopInt();
}

// Request 634: a feat taken several times has a slot for each time, each with its own ability and its own uses. How many slots oCreature has for nFeat (0 without it). ApiLevel 342.
// Request 672: oPresenter strongly presents "holy" (symbol), "garlic" or "mirror"; 1 when oTarget is weak to it and recoils for a round.
int OW_WardOff(object oPresenter, object oTarget, string sKind)
{
    NWNXPushObject(oPresenter);
    NWNXPushObject(oTarget);
    NWNXPushString(sKind);
    NWNXCall("NWNX_OpenWinter", "WardOff");
    return NWNXPopInt();
}

// Request 677: nPoints of temporary essentia for fSeconds; gains stack.
void OW_TempEssentia(object oCreature, int nPoints, float fSeconds)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nPoints);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "TempEssentia");
}

// Request 677: lays a command on oTarget ("suggestion", "lessergeas" or "geas") for nHours game hours (a geas: days x 24).
// Roll the save and spell resistance first. nToll 1: the geas also deals 1d4 Strength damage a day. 1 when laid.
// The creature carries OW_COMMAND (the sentence), OW_COMMAND_KIND and OW_COMMAND_BY while it lasts.
int OW_Command(object oBy, object oTarget, string sInstruction, string sKind, int nHours, int nToll=0)
{
    NWNXPushObject(oBy);
    NWNXPushObject(oTarget);
    NWNXPushString(sInstruction);
    NWNXPushString(sKind);
    NWNXPushInt(nHours);
    NWNXPushInt(nToll);
    NWNXCall("NWNX_OpenWinter", "Command");
    return NWNXPopInt();
}

// The task is done, or the command is lifted (sKind "" for all).
int OW_CommandEnd(object oTarget, string sKind="")
{
    NWNXPushObject(oTarget);
    NWNXPushString(sKind);
    NWNXCall("NWNX_OpenWinter", "CommandEnd");
    return NWNXPopInt();
}

// The creature did not try to obey: a geas takes its toll at the day's end.
int OW_CommandDefied(object oTarget)
{
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "CommandDefied");
    return NWNXPopInt();
}

// Request 604: asks the player to set up a sun-and-moon slot; 1 when the window was shown.
int OW_SunMoonAsk(object oPC)
{
    NWNXPushObject(oPC);
    NWNXCall("NWNX_OpenWinter", "SunMoonAsk");
    return NWNXPopInt();
}

// Request 604: sets it without asking (both spells from the book, of that spell level); 1 when set.
int OW_SunMoonSet(object oCreature, int nClass, int nLevel, int nSlot, int nSun, int nMoon)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nClass);
    NWNXPushInt(nLevel);
    NWNXPushInt(nSlot);
    NWNXPushInt(nSun);
    NWNXPushInt(nMoon);
    NWNXCall("NWNX_OpenWinter", "SunMoonSet");
    return NWNXPopInt();
}

// Request 604: the transmutable memory windows (call it from the feat's spell, so its uses give once a day); 1 when shown.
int OW_TransmuteMemory(object oPC)
{
    NWNXPushObject(oPC);
    NWNXCall("NWNX_OpenWinter", "TransmuteMemoryAsk");
    return NWNXPopInt();
}

int OW_SlaMetaSlots(object oCreature, int nFeat)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nFeat);
    NWNXCall("NWNX_OpenWinter", "SlaMetaSlots");
    return NWNXPopInt();
}

// Sets the ability of slot nSlot (from 1). Returns 1 chosen; 0 also when another slot holds nSpell. OW_SlaMetaChoose takes the first empty slot (the last when all are full).
int OW_SlaMetaChooseSlot(object oCreature, int nFeat, int nSlot, int nSpell)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nFeat);
    NWNXPushInt(nSlot);
    NWNXPushInt(nSpell);
    NWNXCall("NWNX_OpenWinter", "SlaMetaChooseSlot");
    return NWNXPopInt();
}

// The spell chosen in slot nSlot, -1 for none.
int OW_SlaMetaChosen(object oCreature, int nFeat, int nSlot)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nFeat);
    NWNXPushInt(nSlot);
    NWNXCall("NWNX_OpenWinter", "SlaMetaChosen");
    return NWNXPopInt();
}

// As OW_SlaMetaCast with the ability and uses of slot nSlot (OW_SlaMetaCast casts slot 1).
int OW_SlaMetaCastSlot(object oCreature, int nFeat, int nSlot, object oTarget, int nCasterLevel, int nSpellLevel)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nFeat);
    NWNXPushInt(nSlot);
    NWNXPushObject(oTarget);
    NWNXPushInt(nCasterLevel);
    NWNXPushInt(nSpellLevel);
    NWNXCall("NWNX_OpenWinter", "SlaMetaCastSlot");
    return NWNXPopInt();
}

// The uses slot nSlot of nFeat has left today (OW_SlaMetaLeft is slot 1).
int OW_SlaMetaLeftSlot(object oCreature, int nFeat, int nSlot)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nFeat);
    NWNXPushInt(nSlot);
    NWNXCall("NWNX_OpenWinter", "SlaMetaLeftSlot");
    return NWNXPopInt();
}

// Request 613: oCreature leaps fMetresEast / fMetresNorth (nKind 0: a leap of at most its OW_LEAP_FEET, landing on ground at most OW_LEAP_RISE_FEET higher;
// 1: a run along a wall of at most OW_WALLRUN_FEET). Returns the metres it went, 0 for none. The feet come from fork_feat_move (Kind Leap, Rise, WallRun). ApiLevel 325.
float OW_Leap(object oCreature, float fMetresEast, float fMetresNorth, int nKind = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushFloat(fMetresEast);
    NWNXPushFloat(fMetresNorth);
    NWNXPushInt(nKind);
    NWNXCall("NWNX_OpenWinter", "Leap");
    return NWNXPopFloat();
}

// Request 597 item 20: pushes oThing (a creature, a loose item, an unfixed placeable) fMetresEast and fMetresNorth along the ground, as far as it will
// go; returns the metres it went. ApiLevel 312.
float OW_MoveBody(object oThing, float fMetresEast, float fMetresNorth, float fMetresUp = 0.0)
{
    NWNXPushObject(oThing);
    NWNXPushFloat(fMetresEast);
    NWNXPushFloat(fMetresNorth);
    if (fMetresUp != 0.0)
    {
        NWNXPushFloat(fMetresUp);
        NWNXCall("NWNX_OpenWinter", "MoveBodyUp");
    }
    else NWNXCall("NWNX_OpenWinter", "MoveBody");
    return NWNXPopFloat();
}

int OW_ForceGround(object oCreature, float fSeconds)
{
    NWNXPushObject(oCreature);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "ForceGround");
    return NWNXPopInt();
}

int OW_GroundHeld(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "GroundHeld");
    return NWNXPopInt();
}

int OW_OutOfTime(object oObject, float fSeconds, int nMaxPounds = 300)
{
    NWNXPushObject(oObject);
    NWNXPushFloat(fSeconds);
    NWNXPushInt(nMaxPounds);
    NWNXCall("NWNX_OpenWinter", "OutOfTime");
    return NWNXPopInt();
}

int OW_BackInTime(object oObject)
{
    NWNXPushObject(oObject);
    NWNXCall("NWNX_OpenWinter", "BackInTime");
    return NWNXPopInt();
}

float OW_OutOfTimeLeft(object oObject)
{
    NWNXPushObject(oObject);
    NWNXCall("NWNX_OpenWinter", "OutOfTimeLeft");
    return NWNXPopFloat();
}

int OW_AreaOfEffectMove(object oAoE, location lTo)
{
    NWNXPushObject(oAoE);
    NWNXPushLocation(lTo);
    NWNXCall("NWNX_OpenWinter", "AreaOfEffectMove");
    return NWNXPopInt();
}

int OW_AreaOfEffectResize(object oAoE, float fRadiusMeters, float fLength = 0.0, float fWidth = 0.0)
{
    NWNXPushObject(oAoE);
    NWNXPushFloat(fRadiusMeters);
    NWNXPushFloat(fLength);
    NWNXPushFloat(fWidth);
    NWNXCall("NWNX_OpenWinter", "AreaOfEffectResize");
    return NWNXPopInt();
}

int OW_IncorporealFor(object oCreature, float fSeconds)
{
    NWNXPushObject(oCreature);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "IncorporealFor");
    return NWNXPopInt();
}

float OW_IncorporealLeft(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "IncorporealLeft");
    return NWNXPopFloat();
}

int OW_WalkedSeconds(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "WalkedSeconds");
    return NWNXPopInt();
}

int OW_NotifyVisibleChange(object oActor, location lAt, int nSpell = -1)
{
    NWNXPushObject(oActor);
    NWNXPushLocation(lAt);
    NWNXPushInt(nSpell);
    NWNXCall("NWNX_OpenWinter", "NotifyVisibleChange");
    return NWNXPopInt();
}

int OW_ObjectVolume(object oObject)
{
    NWNXPushObject(oObject);
    NWNXCall("NWNX_OpenWinter", "ObjectVolume");
    return NWNXPopInt();
}

int OW_PickFromList(object oPlayer, string sTitle, string sRows, string sCallback)
{
    NWNXPushObject(oPlayer);
    NWNXPushString(sTitle);
    NWNXPushString(sRows);
    NWNXPushString(sCallback);
    NWNXCall("NWNX_OpenWinter", "PickFromList");
    return NWNXPopInt();
}

string OW_GetPickedKey(object oPlayer)
{
    NWNXPushObject(oPlayer);
    NWNXCall("NWNX_OpenWinter", "PickedKey");
    return NWNXPopString();
}

int OW_GetPickedIndex(object oPlayer)
{
    NWNXPushObject(oPlayer);
    NWNXCall("NWNX_OpenWinter", "PickedIndex");
    return NWNXPopInt();
}

int OW_SkillMasteryAsk(object oPlayer)
{
    NWNXPushObject(oPlayer);
    NWNXCall("NWNX_OpenWinter", "SkillMasteryAsk");
    return NWNXPopInt();
}

int OW_SkillMasteryOwed(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "SkillMasteryOwed");
    return NWNXPopInt();
}

int OW_HealPoolLeft(object oCreature, int nFeat)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nFeat);
    NWNXCall("NWNX_OpenWinter", "HealPoolLeft");
    return NWNXPopInt();
}

int OW_HealPoolHeal(object oHealer, int nFeat, object oTarget, int nPoints)
{
    NWNXPushObject(oHealer);
    NWNXPushInt(nFeat);
    NWNXPushObject(oTarget);
    NWNXPushInt(nPoints);
    NWNXCall("NWNX_OpenWinter", "HealPoolHeal");
    return NWNXPopInt();
}

effect OW_EffectSaveVersus(int nSave, int nBonus, string sKinds)
{
    NWNXPushInt(nSave);
    NWNXPushInt(nBonus);
    NWNXPushString(sKinds);
    NWNXCall("NWNX_OpenWinter", "EffectSaveVersus");
    if (NWNXPopInt() != OW_YES) return EffectVisualEffect(VFX_NONE);
    return NWNXPopEffect();
}

int OW_ItemPsionicLevel(object oItem)
{
    NWNXPushObject(oItem);
    NWNXCall("NWNX_OpenWinter", "ItemPsionicLevel");
    return NWNXPopInt();
}

int OW_EnergyDiceArm(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "EnergyDiceArm");
    return NWNXPopInt();
}

int OW_DeathRaiseOnly(object oCreature, int nOn = -1)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nOn);
    NWNXCall("NWNX_OpenWinter", "DeathRaiseOnly");
    return NWNXPopInt();
}

int OW_SpellRaises(int nSpell)
{
    NWNXPushInt(nSpell);
    NWNXCall("NWNX_OpenWinter", "SpellRaises");
    return NWNXPopInt();
}

int OW_CreatureKind(object oCreature, string sKind)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sKind);
    NWNXCall("NWNX_OpenWinter", "CreatureKind");
    return NWNXPopInt();
}

void OW_CreatureKindSet(object oCreature, string sKind, int nOn)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sKind);
    NWNXPushInt(nOn);
    NWNXCall("NWNX_OpenWinter", "CreatureKindSet");
}

int OW_DispelDarkness(location lAt, float fRadius, int nLevel)
{
    NWNXPushLocation(lAt);
    NWNXPushFloat(fRadius);
    NWNXPushInt(nLevel);
    NWNXCall("NWNX_OpenWinter", "DispelDarkness");
    return NWNXPopInt();
}

int OW_SpellInhaled(int nSpell)
{
    NWNXPushInt(nSpell);
    NWNXCall("NWNX_OpenWinter", "SpellInhaled");
    return NWNXPopInt();
}

int OW_Stability(object oCreature, int bOverrun = FALSE)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(bOverrun);
    NWNXCall("NWNX_OpenWinter", "Stability");
    return NWNXPopInt();
}

effect OW_EffectForbidActions(int nMask)
{
    NWNXPushInt(nMask);
    NWNXCall("NWNX_OpenWinter", "EffectForbidActions");
    if (NWNXPopInt() != OW_YES) return EffectVisualEffect(VFX_NONE);
    return NWNXPopEffect();
}

int OW_ForbiddenActions(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ForbiddenActions");
    return NWNXPopInt();
}

object OW_CreateCreation(object oMaker, string sResRef, float fDuration, int nMaxCuft, int nStuff, object oRaw = OBJECT_INVALID, int bMasterwork = FALSE)
{
    NWNXPushObject(oMaker);
    NWNXPushString(sResRef);
    NWNXPushFloat(fDuration);
    NWNXPushInt(nMaxCuft);
    NWNXPushInt(nStuff);
    NWNXPushObject(oRaw);
    NWNXPushInt(bMasterwork);
    NWNXCall("NWNX_OpenWinter", "CreateCreation");
    if (NWNXPopInt() != OW_YES) return OBJECT_INVALID;
    object oItem = NWNXPopObject();
    SetLocalInt(oMaker, "OW_CREATION_CODE", NWNXPopInt());
    return oItem;
}

int OW_CreationCode(object oMaker)
{
    return GetLocalInt(oMaker, "OW_CREATION_CODE");
}

int OW_PolymorphKeepsPowers(object oCreature, int nOn = -1)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nOn);
    NWNXCall("NWNX_OpenWinter", "PolymorphKeepsPowers");
    return NWNXPopInt();
}

int OW_BreathStealDice(object oCreature, int nDice = -1)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nDice);
    NWNXCall("NWNX_OpenWinter", "BreathStealDice");
    return NWNXPopInt();
}

int OW_PoisonMishap(object oUser, int nPoison, int nWhen)
{
    NWNXPushObject(oUser);
    NWNXPushInt(nPoison);
    NWNXPushInt(nWhen);
    NWNXCall("NWNX_OpenWinter", "PoisonMishap");
    return NWNXPopInt();
}

int OW_HellfireInfuse(object oWarlock, int nKind)
{
    NWNXPushObject(oWarlock);
    NWNXPushInt(nKind);
    NWNXCall("NWNX_OpenWinter", "HellfireInfuse");
    return NWNXPopInt();
}

effect OW_EffectDimensionalAnchor()
{
    NWNXCall("NWNX_OpenWinter", "EffectDimensionalAnchor");
    if (NWNXPopInt() != OW_YES) return EffectVisualEffect(VFX_NONE);
    return NWNXPopEffect();
}

int OW_DimensionallyAnchored(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "DimensionallyAnchored");
    return NWNXPopInt();
}

int OW_DivineGift(object oDisciple, int nGift, object oTarget)
{
    NWNXPushObject(oDisciple);
    NWNXPushInt(nGift);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "DivineGift");
    return NWNXPopInt();
}

int OW_EldritchArm(object oCaster, int nMode)
{
    NWNXPushObject(oCaster);
    NWNXPushInt(nMode);
    NWNXCall("NWNX_OpenWinter", "EldritchArm");
    return NWNXPopInt();
}


// Request 563 item 3: the points of ABILITY_* nAbility that oCreature has lost to lasting damage (nKind 0), to drain (EffectAbilityDecrease tagged OW_DRAIN, 1)
// or both (2). Old engine: 0.
int OW_AbilityPoints(object oCreature, int nAbility, int nKind = 0)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nAbility);
    NWNXPushInt(nKind);
    NWNXCall("NWNX_OpenWinter", "AbilityPoints");
    if (NWNXPopInt() != OW_YES) return 0;
    return NWNXPopInt();
}

// Takes up to nPoints of ability damage off nAbility (ABILITY_*, or -1 for each of the six), the oldest first; drain stays. Returns the points healed.
int OW_HealAbilityDamage(object oCreature, int nAbility, int nPoints)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nAbility);
    NWNXPushInt(nPoints);
    NWNXCall("NWNX_OpenWinter", "HealAbilityDamage");
    if (NWNXPopInt() != OW_YES) return 0;
    return NWNXPopInt();
}

string OW_RuneCircleUse(object oCreature, string sAbility, object oTarget = OBJECT_INVALID, string sMessage = "")
{
    NWNXPushObject(oCreature);
    NWNXPushString(sAbility);
    NWNXPushObject(oTarget);
    NWNXPushString(sMessage);
    NWNXCall("NWNX_OpenWinter", "RuneCircleUse");
    return NWNXPopString();
}

int OW_WishEnchant(object oPC, int nCasterLevel = 0, int bBasePaid = FALSE)
{
    NWNXPushObject(oPC);
    NWNXPushInt(nCasterLevel);
    if (bBasePaid) NWNXCall("NWNX_OpenWinter", "WishEnchantPaid");
    else NWNXCall("NWNX_OpenWinter", "WishEnchant");
    return NWNXPopInt();
}

int OW_ShiftTo(object oCreature, string sResRef, string sProfile, float fSeconds = 0.0, int nKeepGear = FALSE)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sResRef);
    NWNXPushString(sProfile);
    NWNXPushFloat(fSeconds);
    NWNXPushInt(nKeepGear);
    NWNXCall("NWNX_OpenWinter", "ShiftTo");
    return NWNXPopInt();
}

string OW_ShiftUse(object oCreature, string sResRef, string sProfile, int nKeepGear = FALSE)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sResRef);
    NWNXPushString(sProfile);
    NWNXPushInt(nKeepGear);
    NWNXCall("NWNX_OpenWinter", "ShiftUse");
    return NWNXPopString();
}

string OW_ShiftLearn(object oCreature, object oTarget, string sProfile)
{
    NWNXPushObject(oCreature);
    NWNXPushObject(oTarget);
    NWNXPushString(sProfile);
    NWNXCall("NWNX_OpenWinter", "ShiftLearn");
    return NWNXPopString();
}

int OW_ShiftBack(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ShiftBack");
    return NWNXPopInt();
}

string OW_ShiftCurrent(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ShiftCurrent");
    return NWNXPopString();
}

int OW_PolymorphAs(object oCreature, string sResRef, int nMaxHD = 15, float fSeconds = 0.0)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sResRef);
    NWNXPushInt(nMaxHD);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "PolymorphAs");
    return NWNXPopInt();
}

int OW_SilverCordHit(object oAttacker, object oTraveler, int nDamage)
{
    NWNXPushObject(oAttacker);
    NWNXPushObject(oTraveler);
    NWNXPushInt(nDamage);
    NWNXCall("NWNX_OpenWinter", "SilverCordHit");
    return NWNXPopInt();
}

effect OW_EffectMuteSounds()
{
    NWNXCall("NWNX_OpenWinter", "EffectMuteSounds");
    if (NWNXPopInt() != OW_YES) return EffectVisualEffect(VFX_NONE);
    return NWNXPopEffect();
}

int OW_PsiPoolSource(object oCreature, object oCrystal)
{
    NWNXPushObject(oCreature);
    NWNXPushObject(oCrystal);
    NWNXCall("NWNX_OpenWinter", "PsiPoolSource");
    return NWNXPopInt();
}

int OW_PsiPoolCharge(object oCreature, object oItem, int nPoints)
{
    NWNXPushObject(oCreature);
    NWNXPushObject(oItem);
    NWNXPushInt(nPoints);
    NWNXCall("NWNX_OpenWinter", "PsiPoolCharge");
    return NWNXPopInt();
}

int OW_ChoiceOpen(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ChoiceOpen");
    return NWNXPopInt();
}

int OW_DispelPsionics(object oSource, float fRadius, int nBonus)
{
    NWNXPushObject(oSource);
    NWNXPushFloat(fRadius);
    NWNXPushInt(nBonus);
    NWNXCall("NWNX_OpenWinter", "DispelPsionics");
    return NWNXPopInt();
}

int OW_Veil(object oTarget, object oCaster, int nAppearance, string sName, int nDC, int nCasterLevel, int nDice, float fSeconds, int nSpell = -1)
{
    NWNXPushObject(oTarget);
    NWNXPushObject(oCaster);
    NWNXPushInt(nAppearance);
    NWNXPushString(sName);
    NWNXPushInt(nDC);
    NWNXPushInt(nCasterLevel);
    NWNXPushInt(nDice);
    NWNXPushFloat(fSeconds);
    NWNXPushInt(nSpell);
    NWNXCall("NWNX_OpenWinter", "Veil");
    return NWNXPopInt();
}

int OW_Unveil(object oTarget)
{
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "Unveil");
    return NWNXPopInt();
}

int OW_SawThrough(object oViewer, object oTarget)
{
    NWNXPushObject(oViewer);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "SawThrough");
    return NWNXPopInt();
}

object OW_SeverPart(object oOwner, int nKind, int nCasterLevel, int nAppearance = -1)
{
    NWNXPushObject(oOwner);
    NWNXPushInt(nKind);
    NWNXPushInt(nCasterLevel);
    NWNXPushInt(nAppearance);
    NWNXCall("NWNX_OpenWinter", "SeverPart");
    return NWNXPopObject();
}

string OW_ChoicePicked(object oCreature, string sLabel)
{
    NWNXPushObject(oCreature);
    NWNXPushString(sLabel);
    NWNXCall("NWNX_OpenWinter", "ChoicePicked");
    return NWNXPopString();
}

int OW_Reincarnate(object oCreature, int nRace, int nStr, int nDex, int nCon)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nRace);
    NWNXPushInt(nStr);
    NWNXPushInt(nDex);
    NWNXPushInt(nCon);
    NWNXCall("NWNX_OpenWinter", "Reincarnate");
    return NWNXPopInt();
}

int OW_ReincarnateUndo(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "ReincarnateUndo");
    return NWNXPopInt();
}

int OW_DiedOfDeathEffect(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "DiedOfDeathEffect");
    return NWNXPopInt();
}

// Request 707: TRUE when oAttacker's last blow that hit was a critical hit (for the scripts run on a hit). ApiLevel 369.
int OW_GetLastHitWasCritical(object oAttacker = OBJECT_SELF)
{
    NWNXPushObject(oAttacker);
    NWNXCall("NWNX_OpenWinter", "LastHitWasCritical");
    return NWNXPopInt();
}

// Request 705 (tabletop rules): bought mounts. Results: 1 done, 0 classic rules, -1 no such row, -2 not for sale, -3 not enough gold,
// -4 no such mount, -5 not now, -6 three young of that kind already, -7 no Handle Animal ranks, -8 too many tricks, -9 not suited. ApiLevel 570.
// Buys row nRow of fork_mountshop.2da for oPC at nPrice gold (-1: the table's price); the new mount's id, or a result of 0 or less.
int OW_MountBuy(object oPC, int nRow, int nPrice = -1)
{
    NWNXPushObject(oPC);
    NWNXPushInt(nRow);
    NWNXPushInt(nPrice);
    NWNXCall("NWNX_OpenWinter", "MountBuy");
    return NWNXPopInt();
}

int OW_MountStable(object oPC, int nId)
{
    NWNXPushObject(oPC);
    NWNXPushInt(nId);
    NWNXCall("NWNX_OpenWinter", "MountStable");
    return NWNXPopInt();
}

// Fetches a stabled mount to follow oPC, taking the stable fee.
int OW_MountRetrieve(object oPC, int nId)
{
    NWNXPushObject(oPC);
    NWNXPushInt(nId);
    NWNXCall("NWNX_OpenWinter", "MountRetrieve");
    return NWNXPopInt();
}

// nKind 0 a trick (fork_animaltrick row), 1 a general purpose (fork_animaltask row), 2 raising a young beast.
int OW_MountTrain(object oPC, int nId, int nKind, int nRow)
{
    NWNXPushObject(oPC);
    NWNXPushInt(nId);
    NWNXPushInt(nKind);
    NWNXPushInt(nRow);
    NWNXCall("NWNX_OpenWinter", "MountTrain");
    return NWNXPopInt();
}

int OW_MountTrainCancel(object oPC, int nId)
{
    NWNXPushObject(oPC);
    NWNXPushInt(nId);
    NWNXCall("NWNX_OpenWinter", "MountTrainCancel");
    return NWNXPopInt();
}

int OW_GetMountCount(object oPC)
{
    NWNXPushObject(oPC);
    NWNXCall("NWNX_OpenWinter", "MountCount");
    return NWNXPopInt();
}

// The id of oPC's nIndex-th mount (from 0); 0 past the end.
int OW_GetMountId(object oPC, int nIndex)
{
    NWNXPushObject(oPC);
    NWNXPushInt(nIndex);
    NWNXCall("NWNX_OpenWinter", "MountIdAt");
    return NWNXPopInt();
}

object OW_CreateSimulacrum(object oOriginal, location lAt, object oMaster, int nCasterLevel = 0)
{
    if (nCasterLevel <= 0) nCasterLevel = GetCasterLevel(oMaster);
    NWNXPushObject(oOriginal);
    NWNXPushLocation(lAt);
    NWNXPushObject(oMaster);
    NWNXPushInt(nCasterLevel);
    NWNXCall("NWNX_OpenWinter", "CreateSimulacrum");
    return NWNXPopObject();
}

int OW_SimulacrumHD(object oOriginal)
{
    NWNXPushObject(oOriginal);
    NWNXCall("NWNX_OpenWinter", "SimulacrumHD");
    return NWNXPopInt();
}

// Request 719 (mist creature): the next area or effect spell oCaster casts comes alive as a living spell that obeys
// it (ECS). The ability's daily use is the feat's. OW_YES, or OW_NO when it can't be (classic rules, old engine).
int OW_LivingSpellReady(object oCaster)
{
    NWNXPushObject(oCaster);
    NWNXCall("NWNX_OpenWinter", "LivingSpellReady");
    return NWNXPopInt() == OW_YES ? OW_YES : OW_NO;
}

// Request 719 (dream-born): the ability modifier oCreature's special ability DCs use for nAbility (ABILITY_*):
// Intelligence's instead of Wisdom's or Charisma's when its template allows and it is better.
int OW_AbilityDcModifier(object oCreature, int nAbility)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nAbility);
    NWNXCall("NWNX_OpenWinter", "AbilityDcModifier");
    return NWNXPopInt();
}

// A Chosen of Deneir's advanced turning (request 719): one turn undead use against oTarget alone, nBonus on the check and damage.
// 1 done, 0 no use left, -1 cannot be turned, -2 has yet to choose turn or rebuke, -5 classic rules.
int OW_TurnOne(object oTurner, object oTarget, int nBonus = 4)
{
    NWNXPushInt(nBonus);
    NWNXPushObject(oTarget);
    NWNXPushObject(oTurner);
    NWNXCall("NWNX_OpenWinter", "TurnOne");
    return NWNXPopInt();
}

// Request 720: oItem takes in oMaker's own spells cast at it as uses a day, nCapacity gold pieces' worth. The script takes the gold and XP.
int OW_MakeSpellVessel(object oItem, object oMaker, int nCapacity)
{
    NWNXPushInt(nCapacity);
    NWNXPushObject(oMaker);
    NWNXPushObject(oItem);
    NWNXCall("NWNX_OpenWinter", "MakeSpellVessel");
    return NWNXPopInt();
}

int OW_SpendPrepared(object oCreature, int nClass = -1, int nMin = 0, int nMax = -1)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(nClass);
    NWNXPushInt(nMin);
    NWNXPushInt(nMax);
    NWNXCall("NWNX_OpenWinter", "SpendPrepared");
    return NWNXPopInt();
}

int OW_SpendPreparedAsk(object oPlayer, string sTitle, string sCallback, int nClass = -1, int nMin = 0, int nMax = -1)
{
    NWNXPushObject(oPlayer);
    NWNXPushInt(nClass);
    NWNXPushInt(nMin);
    NWNXPushInt(nMax);
    NWNXPushString(sTitle);
    NWNXPushString(sCallback);
    NWNXCall("NWNX_OpenWinter", "SpendPreparedAsk");
    return NWNXPopInt();
}

int OW_DeclareBonusOnce(object oCreature, int bOn = TRUE)
{
    NWNXPushObject(oCreature);
    NWNXPushInt(bOn);
    NWNXCall("NWNX_OpenWinter", "DeclareBonusOnce");
    return NWNXPopInt();
}

int OW_QuenchItem(object oItem, float fSeconds)
{
    NWNXPushObject(oItem);
    NWNXPushFloat(fSeconds);
    NWNXCall("NWNX_OpenWinter", "QuenchItem");
    return NWNXPopInt();
}

// Request 766: the wind where the object stands, in miles an hour.
int OW_WindAt(object oWhere)
{
    NWNXPushObject(oWhere);
    NWNXCall("NWNX_OpenWinter", "WindAt");
    return NWNXPopInt();
}

// Request 734: whether oCreature is flat-footed, as attacks against it have it.
int OW_IsFlatFooted(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_Creature", "GetFlatFooted");
    return NWNXPopInt();
}

// Request 734 (simulacrum): gives nHitPoints back to a creature with OW_NO_HEAL, the paid repair. Returns nothing.
void OW_Repair(object oCreature, int nHitPoints)
{
    int nWas = GetLocalInt(oCreature, "OW_NO_HEAL");
    DeleteLocalInt(oCreature, "OW_NO_HEAL");
    ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectHeal(nHitPoints), oCreature);
    if (nWas) SetLocalInt(oCreature, "OW_NO_HEAL", nWas);
}

// Request 767: magic that takes template sLabel off oCreature (fork_template RemoveDC) with a caster level check; a RemoveKills row
// also kills it. 1 taken off, 0 check failed, -1 it hasn't the template, -2 magic can't. Remove curse spells do this by themselves.
int OW_TemplateRemoveByMagic(object oCreature, string sLabel, int nCasterLevel)
{
    NWNXPushInt(nCasterLevel);
    NWNXPushString(sLabel);
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "TemplateRemoveByMagic");
    return NWNXPopInt();
}

// Request 764: 1 when the AI Dungeon Master can be asked for a ruling now (switched on, not paused, tokens left today,
// narration allowed, and not set to wait for a human's approval).
int OW_AiDmReady()
{
    NWNXCall("NWNX_OpenWinter", "AiDmReady");
    return NWNXPopInt();
}

// Request 764: puts oPlayer's words to the AI Dungeon Master (sKind: the spell or power, nCasterLevel its level). The player
// is told the AI is ruling on it, or that no ruling can be had. Later sScript (may be "") runs on oPlayer with the locals
// OW_RULING_KIND, int OW_RULING_VERDICT (1 granted, 2 in part, 3 refused, 0 no ruling could be had: give back what was
// spent) and string OW_RULING_ANSWER. Returns 1 taken, 0 unavailable, 2 one waiting already, 3 not a player or no words.
// Take XP and components only when it returns 1.
int OW_AiDmAsk(object oPlayer, string sKind, string sWords, int nCasterLevel, string sScript)
{
    NWNXPushObject(oPlayer);
    NWNXPushString(sKind);
    NWNXPushString(sWords);
    NWNXPushInt(nCasterLevel);
    NWNXPushString(sScript);
    NWNXCall("NWNX_OpenWinter", "AiDmAsk");
    return NWNXPopInt();
}

// Request 766 item 3: oWorker sets to a job of fSeconds (rules time, as a casting time: 10 minutes = 600.0). Another order,
// moving, a fight, death, or oTarget going away or getting beyond fReach metres (0: any distance) breaks it off. Either way
// sScript then runs on oWorker with the locals int OW_WORK_RESULT (1 done, 0 broken off), int OW_WORK_LEFT (seconds not
// worked), string OW_WORK_NAME and object OW_WORK_TARGET. bSkip: the player may pass the time at once where one could rest.
// sName is what the player is shown. Returns 1 started, 0 bad, 2 working already, 3 not now (dead, fighting), 4 too far.
int OW_WorkBegin(object oWorker, string sName, float fSeconds, string sScript, object oTarget = OBJECT_INVALID, float fReach = 3.0, int bSkip = TRUE)
{
    NWNXPushObject(oWorker);
    NWNXPushString(sName);
    NWNXPushFloat(fSeconds);
    NWNXPushString(sScript);
    NWNXPushObject(oTarget);
    NWNXPushFloat(fReach);
    NWNXPushInt(bSkip);
    NWNXCall("NWNX_OpenWinter", "WorkBegin");
    return NWNXPopInt();
}

// The seconds of work oWorker has left, 0 without a job.
int OW_WorkLeft(object oWorker)
{
    NWNXPushObject(oWorker);
    NWNXCall("NWNX_OpenWinter", "WorkLeft");
    return NWNXPopInt();
}

// Gives the job up (the script runs with OW_WORK_RESULT 0). 1 when there was one.
int OW_WorkStop(object oWorker)
{
    NWNXPushObject(oWorker);
    NWNXCall("NWNX_OpenWinter", "WorkStop");
    return NWNXPopInt();
}

// Passes the rest of the job at once: the clock moves on. bForce: whatever the place and the players. 1 done, 2 refused.
int OW_WorkSkip(object oWorker, int bForce = FALSE)
{
    NWNXPushObject(oWorker);
    NWNXPushInt(bForce);
    NWNXCall("NWNX_OpenWinter", "WorkSkip");
    return NWNXPopInt();
}

// Request 766: the wind wall (OW_WIND_ZONE_BLOCKS) between two spots of one area, OBJECT_INVALID when none: a cloud or gas
// script asks before it drifts or affects someone on the far side.
object OW_WindWallBetween(location lFrom, location lTo)
{
    vector a = GetPositionFromLocation(lFrom);
    vector b = GetPositionFromLocation(lTo);
    NWNXPushObject(GetAreaFromLocation(lFrom));
    NWNXPushFloat(a.x);
    NWNXPushFloat(a.y);
    NWNXPushFloat(b.x);
    NWNXPushFloat(b.y);
    NWNXCall("NWNX_OpenWinter", "WindWallBetween");
    return NWNXPopObject();
}

// Request 768 (4): a fork_spont row with Total (UA Spontaneous Dispelling) is paid with prepared spells of level 1 and up
// adding to at least that much; cast it from the spontaneous list as any conversion (and it counterspells). Without a choice
// the lowest ones go. This asks oPlayer to choose them beforehand for the next cast of nSpell: nothing is spent now, and
// sScript then runs on the player with the int OW_SPONT_PICKED (1 chosen, 0 cancelled). 1 asked, 0 not.
int OW_SpontPickAsk(object oPlayer, int nSpell, string sTitle, string sScript = "")
{
    NWNXPushObject(oPlayer);
    NWNXPushInt(nSpell);
    NWNXPushString(sTitle);
    NWNXPushString(sScript);
    NWNXCall("NWNX_OpenWinter", "SpontPickAsk");
    return NWNXPopInt();
}

// Request 771: gaze attacks (Monster Manual 3.5 glossary, tabletop rules). A creature with a gaze script makes everyone within
// nFeet who looks at it save at the start of their own turn: sScript runs on the gazer, which reads the local object
// "OW_GAZE_TARGET" and does the save and what follows. "" takes the gaze away (veiled eyes). The engine handles the blind,
// the unseen, the gazer's own kind (the same script), its allies' averted eyes and the opponents' choice.
void OW_SetGaze(object oGazer, string sScript, int nFeet = 30)
{
    SetLocalString(oGazer, "OW_GAZE_SCRIPT", sScript);
    SetLocalInt(oGazer, "OW_GAZE_FEET", nFeet);
}
// How a creature guards its eyes (players choose their own): 0 looks, 1 averts, 2 shuts them.
void OW_SetGazeGuard(object oCreature, int nMode) { SetLocalInt(oCreature, "OW_GAZE_GUARD", nMode); }
// For the gazer's own action of gazing at one creature: 1 when oTarget must save now (rolls the averted eyes' half chance).
int OW_GazeReaches(object oGazer, object oTarget)
{
    NWNXPushObject(oGazer);
    NWNXPushObject(oTarget);
    NWNXCall("NWNX_OpenWinter", "GazeReaches");
    return NWNXPopInt();
}

// ---- 需求 780：灵光压制、守护对象、休息不掉的效果（只桌面规则）----
// 按住（bOff＝TRUE）或放开 fork_auraeffect 里 Suppress＝1、Label 为 sLabel 的灵光（脚本直接设，不收动作；昏迷时照样生效）。
void OW_SuppressAura(object oCreature, string sLabel, int bOff) { SetLocalInt(oCreature, "OW_AURA_OFF_" + GetStringUpperCase(sLabel), bOff); }
// 守望者随时知道守护对象的状况与所在区域，变化时收到消息；OBJECT_INVALID 解除。
void OW_SetWatched(object oWatcher, object oWard) { SetLocalObject(oWatcher, "OW_WATCHED", oWard); }
// 可以解除、但休息不掉的效果：施加前用它包一层标签（sMore 接在后面，用来认自己的效果）。
effect OW_KeepThroughRest(effect eEffect, string sMore = "") { return TagEffect(eEffect, "OW_KEEP_REST" + sMore); }
// 接口 598：给持用者手上的圣物武器备毒；回传今天还剩几次，-1 没备成。
int OW_RelicArm(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "RelicArm");
    return NWNXPopInt();
}

int OW_PullStuck(object oCreature)
{
    NWNXPushObject(oCreature);
    NWNXCall("NWNX_OpenWinter", "PullStuck");
    return NWNXPopInt();
}
