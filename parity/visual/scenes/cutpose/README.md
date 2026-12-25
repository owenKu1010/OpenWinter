# Cutscene pose vs. hit reaction (original client)

Does the original client play a hit reaction (`damages` / `dodges` / `dodgelr`) on a creature that a
script holds in a long pose — the prologue's Drogan, laid down with
`PlayAnimation(ANIMATION_LOOPING_DEAD_BACK, 9999)` in `q1a_cut1start`? The prologue's cutscene has
kobolds attacking the fallen Drogan; OpenWinter used to replace the pose with a reaction and leave him
standing afterwards.

`vis_main.nss` spawns two neutral bandits: a holder at (pc+2.2,0) and a hostile attacker at (pc+4.0,0)
with `EffectAttackIncrease(20)` on itself and `EffectACDecrease(20)` on the holder, so every blow lands.
The holder's reaction clips (`damages, dodges, dodgelr, cdamages, cdodges, cdodgelr, damagel, damager,
damageb, cdamagel, cdamager, cdamages`) are replaced through the public `ReplaceObjectAnimation` with
`castuplp` (both arms straight overhead — an unmistakable frame change). Phases:

- `held`: holder laid down with `PlayAnimation(ANIMATION_LOOPING_DEAD_BACK, 1.0, 9999.0)`, then made
  uncommandable with its event scripts cleared (Drogan's state), then attacked from t=4.5 s. Shots at
  4.0 s (pose) and every 0.5–2 s while the blows land.
- `plain`: control, same fight, no pose — shows whether the original plays a reaction clip at all (the
  weaponstance measurement never saw one in ordinary defence).

Run:

```bash
python tools/visual/visual.py run cutpose --only nwn --silent
```

Measured (NWN:EE, `out/visual/shots/vis_cutpose/nwn/`):

- `plain_195` / `plain_200` (0.5–1 s after the first blow): the holder stands with both arms raised
  overhead — the original does play `damages` / `dodges` / `dodgelr` on a standing defender.
- `held_055` … `held_140`, the whole fight (notes show hit points 12 → 9 → 2): the holder stays lying
  flat, limbs splayed, no frame shows raised arms and it never stands up. The script's long
  `PlayAnimation` pose is not replaced by a hit reaction.
- `GetCurrentAction(holder)` is `ACTION_INVALID` (65535) throughout the held phase: the long looping
  pose does not occupy the action queue.

OpenWinter's client fix matches this: `CreatureAnimator.ActionHoldsFor(seconds)` and
`EffectPlayer.Attack` skip the reaction while the target is still due in a held pose
(`ActionHoldsFor(2.0)`), so a fallen cutscene creature keeps its pose.
