# Held pose across an area reload (original client)

Does the original client show a creature's script-held looping pose again when a player leaves the area and
comes back? Drogan in the prologue is laid down with `PlayAnimation(ANIMATION_LOOPING_DEAD_BACK, 1.0, 9999.0)`
once, in `q1a_cut1start` (written as `PlayAnimation` from `CutPlayAnimation`). OpenWinter used to rebuild the
creature's view on arrival and stand it up again; the engine now re-sends the pose with the spawn
(`GameServer.SendHeldPose`). This scene measures what the original does in the same situation.

`vis_main.nss` runs on a generated open floor (tileset tde01, 6x6 — no walls to hide the creature) and spawns a
neutral bandit tagged `probe_holder` 2.2 m east of the player with all its event scripts stripped, lays it down
with `PlayAnimation(ANIMATION_LOOPING_DEAD_BACK, 1.0, 9999.0)`, makes it uncommandable like Drogan (so no AI takes
over), takes a shot of it lying, then jumps the player to a second generated area (`HPR_HALLS`) and back twice
through a waypoint created at the starting spot (`HPR_HOME`). Shots:

- `lying_a`: the holder lying down, before any travel.
- `back1`: after one round trip — is the holder still lying flat, or standing up?
- `back2`: after the second round trip.

Readings in `notes.txt`: each player's area, the holder's area, hit points, `GetCurrentAction` and `GetCommandable`
at each step.

Run:

```bash
python tools/visual/visual.py run heldpose_reload --only nwn --silent
python tools/visual/visual.py run heldpose_reload --only openwinter --silent
```

Measured (NWN:EE and OpenWinter, `out/visual/shots/vis_heldpose_reload/{nwn,openwinter}/`,
pairs in `out/visual/compare/vis_heldpose_reload__*.png`):

- Both engines: the holder lies flat on its back in `lying_a`, and **is lying flat again in `back1` and `back2`**
  after the area reload — the original keeps the script-held pose across a leave-and-return, so re-sending it
  with the spawn matches what the player sees in the original.
- Notes on both: `pcArea` is `HPR_HALLS` while away and `VISUAL_AREA` after each return; the holder keeps
  `hp=12`, `action=65535` (`ACTION_INVALID`), `cmd=0` and its position `22.2,16.0` throughout.
- The counter-proof is the engine test: with `SendHeldPose` disabled OpenWinter stands the holder up after the
  reload (`tests/OpenWinter.Tests/HeldPoseTests.cs` fails before the fix).

## Which side keeps the pose (wire recording)

The shots only show the result; the wire shows which side keeps it. The scene's module was run on the original
Linux `nwserver` with NWNX:EE + NWNX_WSNetLayer in WSL (`/opt/openwinter-nwnws`), driven by
`openwinter-tools nwn-bridge ws://localhost:5601 fighter --player MPA --record out/nwncap/heldpose.jsonl.gz`
(recording kept beside this note's run). `nwn-dump` of the recording, `GameObjUpdateObjList` entries for the
holder (object id 9):

- t=5284 ms, in the main area: `PlayAnimation deadbck 1000000` (the script's one `PlayAnimation`).
- t=6576 ms: the player leaves; `Despawn 9`, `LoadArea` of `hpr_halls`.
- t=10613 ms, back in the main area: `GameObjUpdateObjListAddCreature object_id=9 … "anim":8` and
  `UpdateCreature … anim_type_data.anim_type = 8` — 8 is `ANIMATION_LOOPING_DEAD_BACK` (`NwnAnimations.DeadBack`).
- t=19616/23619 ms, the second round trip: `Despawn`, then `AddCreature … "anim":8` again.

So **the original server re-sends the held pose with the creature's re-added object** (an add carrying the
animation code, not a plain standing code the client remembers over). OpenWinter has to do the same because its
client holds no pose state: `GameServer.SendHeldPose` sends a `PlayAnimation deadbck` right after the spawn,
which the client bridge (`NwnPresentation`: a non-Pause/Ready add anim plays that clip) and the OpenWinter
client play the same way.
