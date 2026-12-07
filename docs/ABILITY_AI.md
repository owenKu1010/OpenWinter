# Ability AI (fork)

Module integer `OW_ABILITY_AI` (off until tried in the game). `Rules/ForkAbilityAi`: for any creature a player's side owns
(henchman, cohort, companion, familiar, summons, through any chain of masters) that no player is driving, in combat, once
a round. It covers only what the base game's talent system does not know; spells, feats and attacking stay the stock
scripts'.

- **Maneuvers** (Tome of Battle), the first that applies: with none on, the highest known stance; a counter, when below
  half hit points with an enemy within 3 m; the highest usable strike (at the nearest enemy) or boost; a counter, with an
  enemy within 3 m; with every readied strike and boost spent, recovery (a warblade all of them, a swordsage the highest
  one by a full-round meditation, as the player's own recovery does; a crusader is granted by the rules). A creature with
  no readied list gets its highest strikes and boosts readied, one place kept for a counter.
- **Powers** (psionics), of those it can manifest and pay for: a healing one (`spells.2da` Category 4 or 5) on itself or
  its master below half hit points; else, at most once a minute, an enhancement or protection (Category 8-10, 12-14)
  neither has yet; else the highest hostile one at the nearest enemy in range. It augments with all it has left (the
  manifester level limits it); an augmentation the player set on the creature stays (`OW_ABILITY_AI_AUGMENT` marks the
  AI's own). A power with choices uses the one picked for the creature, else the first.
- Not done: maneuvers that need a charge or a particular weapon are not told apart; the second kind of augmentation and
  metapsionic feats are not chosen. The categories of some mind-mantle powers are copied from a template and may be wrong.
- Not tried in the game: whether the stock henchman scripts' clearing of actions interrupts a meditation.
