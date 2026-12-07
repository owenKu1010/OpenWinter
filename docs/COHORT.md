# Cohort window (fork)

System `COHORT` (ForkSystems; tabletop rules only, on by default; the client window is zh-modern's). With it on, a player who
talks to its own cohort (a henchman whose OnConversation is `prc_ai_coh_conv`) gets the notify `cohort` and PRC8's
conversation `prc_cohort_convo` does not open. Voice commands and shouts still run the script.

## Notify
- `cohort` (subject: the cohort) `{ target, name, level, stealth (0 none, 1 always, 2 until the next fight), defend (bool),
  unidentified (count on the master), identified (names, after cohort-identify), error (English key or "") }`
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
- Recruiting is still PRC8's (the handbook, `prc_switchesc`).
