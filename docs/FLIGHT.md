# Flight (fork addition)

The original engine has no flight; this fork adds a minimal one, used first by the Rainbow Servant's wings.

- **State**: the creature local `OW_FLY` is the height in decimetres (`20` = 2 m); `0`/unset = on the ground. A script sets and clears it. A dead creature does not fly.
- **Movement**: a flier uses `Walkmesh.Flying`, a view of the ground where water, lava and bottomless pits count as ground (surfacemat `IsWater`, `Lava`, `BottomlessPit`) and where placeable footprints do not block. Walls, Nonwalk faces and closed doors still do. It crosses ledges up to `CreatureRules.FlyStep` (4 m) in one step. Pathfinding has a matching flier's finder (`Area.PathfinderFor(..., fly: true)`).
- **Height**: `Position` keeps the ground's height, so pathing, reach, line checks and everything else that reads it are unchanged. `Creature.FlightAltitude` eases toward the flight height at 2 m/s; the clients are sent `Position` plus it (spawn and update messages, `GameServer.Shown`), and `Surface` is 0 while airborne (no footsteps).
- **Combat** (tabletop rules; `OW_RULES_CLASSIC=1` keeps it flat): reach counts the height gap between two creatures (`ForkClassRules.VerticalGap`, folded into `CombatSystem.Distance2`), so a walker's melee does not reach a flier overhead and a flier cannot melee a walker below; two fliers at the same height meet normally. Ranged attacks (40 m reach) and spells are unaffected. A walker whose target is out of reach upwards stops closing in. The wings are 3 m up (about 10 ft).
- **Not done**: no wing or hover animation; a flier has no way to "dive" to melee; the client has not been checked with the camera and click-to-move while the player flies; the pathfinder's own step limit (0.9 m) is the walker's.
- Tests: `FlightTests`.

## Flying under one's own power (`Rules/ForkFlight.cs`, tabletop rules only)

`OW_FLY` is only a height. For winged races and dragons `ForkFlight` decides whether, how high and how fast they fly and when they come down, from creature locals a script sets (listed in the class comment): fly speed, maneuverability, hit dice needed, tireless hit dice, glide speed, cruising height, the wish to fly, exertion and the target of a dive. Medium loads, fatigue, grapples and helplessness forbid it; fliers of average maneuverability or worse land when they move less than half their speed in a round; tiring wings glide between flights; helpless fliers fall; a melee fighter goes down to its foe; a dive doubles its first hit. Areas have no ceiling heights, so fliers stay at 2 m indoors. Turning circles and climb angles are not kept. Tests: `ForkFlightTests`.
