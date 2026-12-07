# Cohort window (fork)

System `COHORT` (ForkSystems; tabletop rules only, on by default; the client window is zh-modern's). With it on, a player who
talks to its own cohort (a henchman tagged `prc_cohort`, as PRC8 tags them) gets the notify `cohort` and PRC8's
conversation `prc_cohort_convo` does not open. Voice commands and shouts still run the script.

## Notify
- `cohort` (subject: the cohort) `{ target, name, level, stealth (0 none, 1 always, 2 until the next fight), defend (bool),
  unidentified (count on the master), items [{ id, resref, name, baseItem, stack, identified }], identified (names, after
  cohort-identify), error (English key or "") }`
  - `items`: the master's unidentified items (an unidentified one is named by its base item). The answer to
    `cohort-identify` lists everything that was tried, with `identified` true on what it now knows.
- `cohort-gone` `{ target }`: it left; close the window.

## Requests (only the player's own cohort, alive, system on)
- `cohort` `{ target }`
- `cohort-identify` `{ target }`: its Lore on the master's unidentified items.
- `cohort-tactics` `{ target, stealth?, defend? }`
- `cohort-dismiss` `{ target }`: items go to the master, then it leaves. Refused in combat or without room (`error`).
  The window should ask "are you sure" first.

## Not repeated here
- Casting, feats, items: the radial menu on the cohort, `hench-do`, `hench-feat`, or party control.
- Follow distance, lock help: `hench-state` (1/2/4 = 2/4/6 m, 0x200 retry locks). Equipment: `associate-command` -19.

## Recruiting (handbook cards 6, 7 and 56)
The window sends `cohort-recruit-data` {} and gets the notify `cohort-recruit`. No answer: the system is off, keep PRC8's cards.

- `{ max, cohorts [{ id, name, level }], score, level (of one recruited now), why (English key, "" when one may be),
  canCustom, races [{ id, name, classes [{ id, genders [0 male, 1 female] }] }] (empty without canCustom),
  classes [{ id, name, alignments [0-8] }], canStored,
  stored [{ id, name, race, classes [names], order, moral, canJoin }], canRegister, hathran (-1 no such feat, else 0 or 1),
  native (bool), done ("", "recruit", "delete", "register", "hathran"), error }`
- Alignments 0-8: LG, NG, CG, LN, N, CN, LE, NE, CE.
- `cohort-recruit-custom` `{ race, gender, class, alignment }`
- `cohort-recruit-stored` `{ id }`
- `cohort-stored-delete` `{ id }` (ask "are you sure" first)
- `cohort-register` `{}` (card 6): say first what happens. With `native` false the character is taken to level 40,
  stored when every level has been taken, and then gets its experience back; with `native` true it is stored as it is now.
- `cohort-hathran` `{ type }`: 0 barbarian, 1 the other (card 56).

Each is answered with a fresh `cohort-recruit`. The new cohort arrives a moment after the answer: ask again after a second.
Card 7 is custom, stored and delete; parting with a follower is `cohort-dismiss`.

## The engine's own making (`OW_COHORT_NATIVE`, off until tried in the game)
With the module integer on, `Rules/ForkCohortNative` makes, names, restyles, equips, stores and forgets cohorts and shares
the master's experience with them; no PRC8 script is run for it. As PRC8 does, except:
- registering stores the character as it is (no climb to level 40); a recruit is brought down or up to the Leadership level;
- starting gear is a fixed kit per base class (armour, weapon, shield, arrows) with +1 for each four levels past the first,
  five at most, in place of PRC8's random treasure;
- AI as PRC8's: the base game's henchman scripts (they cast and use feats through the talent system), through PRC8's
  `prc_ai_mob_*` wrappers where PRC8 is loaded (its upkeep of NPCs: PRC abilities, epic spells, tending the dying). Neither
  side uses powers or maneuvers that are not talents (psionics, the Tome of Battle);
- a cohort whose master is gone stays (PRC8 destroys it).
Cohorts made before keep PRC8's scripts.

The rules of who may be recruited are worked out by the engine (PRC8's, `ForkCohortRecruit`); the creature itself is
made (while the switch above is off) by the last step of PRC8's handbook script (gear, appearance, its event scripts and shared experience), run
without a conversation. Differences from PRC8's menu: the two "disable custom / standard cohorts" switches each hide what
they name (PRC8's menu has them crossed). Kept as PRC8 does it: a first custom cohort with no free-cohort switch is
levelled to the master's own level before its experience is set to the Leadership level.
