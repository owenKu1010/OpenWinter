# Ability AI (fork)

Module integer `OW_ABILITY_AI` (off until tried in the game). `Rules/ForkAbilityAi`: for any creature a player's side owns
(henchman, cohort, companion, familiar, summons, through any chain of masters) that no player is driving, in combat, once
a round. It covers only what the base game's talent system does not know; spells, feats and attacking stay the stock
scripts'.

- **Maneuvers** (Tome of Battle): with none on, the highest known stance; else the highest usable strike (at the nearest
  enemy) or boost; a warblade with every readied one spent recovers. A creature with no readied list gets its highest
  strikes and boosts readied. Counters are not used.
- **Powers** (psionics): a power of `spells.2da` Category 4 or 5 on itself or its master below half hit points; else the
  highest hostile one it can pay for (2 × level − 1 points) at the nearest enemy in range. No augmenting, no powers that
  ask for a choice, no buffs. The categories of some mind-mantle powers are copied from a template and may be wrong.
