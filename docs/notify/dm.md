# Notify kinds: Dungeon Master package

Sent only to DM clients (except `login-refused`). Requests are in
`src/OpenWinter.Game/DungeonMaster/DMRequests.cs`.

| kind | to | subject | data fields | meaning |
| --- | --- | --- | --- | --- |
| `dm-state` | player | controlled creature | `dm`, `avatar`, `possessed` (id or OBJECT_INVALID), `possessedName`, `hidden` | The DM's avatar, possession and appear/disappear state (on login and every change) |
| `dm-palette` | player | the DM | `kind`, `title`, `tree`: categories `{n, c:[...]}` and blueprints `{n, r, cr, f}` | Answer to `dm-palette` {kind}: the module's custom palette then the standard one |
| `dm-examine` | player | the object | `target`, `kind`, `name`, `lines` (text), `items` [{`id`, `name`, `stack`, `icon`}], `quiet`, `plot`, `immortal`, `aiOff` | Full DM examine (also sent with `quiet` after a DM action changes the object) |
| `dm-limbo` | player | the DM | `creatures` [{`id`, `name`}] | Creatures in limbo |
| `dm-players` | player | the DM | `players` [{`id`, `name`, `player`, `area`, `dm`, `muted`}] | Connected players |
| `login-refused` | (raw notify before login) | none | `reason` | DM login with a wrong password; the connection is closed |

Client requests (refused for non-DMs): `dm-palette` {kind}, `dm-spawn` {kind, resref, pos, facing, into?},
`dm-action` {action, target?, amount?, value?, minute?, pos?, item?, resref?, reason?, count?, name?, type?, text?, scale?, color?, day?, night?, volume?, play?} with actions
`heal kill invulnerable immortal ai rest limbo from-limbo lock destroy goto summon jump-point jump-all
give-xp give-level give-gold give-item take-item vfx possess unpossess appear disappear mute unmute boot
set-time set-weather jump-to copy set-faction set-reputation set-appearance set-tag set-local set-time-scale set-ambient set-fog set-sound reload-area say emote move-to follow stop attack`, `dm-examine` {target}, `dm-limbo`, `dm-players`.

Chat: `ChatChannel.Dm` is TALKVOLUME_SILENT_SHOUT in OnPlayerChat and reaches every DM plus the sender.

Requests 387–389 (verbs added to `dm-action`; each raises `NWNX_ON_DM_<VERB>_BEFORE/AFTER`, a skip cancels it, and a changed target is answered with a quiet `dm-examine`):
- `give-item` `count` (1–99, default 1): that many copies; stackables stack. `jump-to` {target (a creature, not a DM), pos}: that one creature jumps to the point in the DM's area (event `JUMP_TARGET_TO_POINT`). `copy` {target, pos}: copies the object with its local variables to the point (not a player, DM, area or module; event `COPY`).
- `set-faction` {target (not a player), value 0–3 standard faction}; `set-reputation` {target (a player), value standard faction, amount 0–100}; `set-appearance` {target (creature or placeable), value (appearance row, -1 leave), scale (above 0: overall scale through visual transform 10)}; `set-tag` {target, name} (cleaned like SetTag, 63 at most); `set-local` {target, name, type int|float|string|delete, text (the value)}.
- `set-time-scale` {value}: real minutes per game hour, 1 or more; 0 stops the calendar (`GameClock.Paused`; SetTime and scripts still move it; clients get the new scale and time, and a `clock-paused` notify {paused} to stop or restart their own clock). `set-ambient` {type 0 moon ambient, 1 moon diffuse, 2 sun ambient, 3 sun diffuse, color 0xRRGGBB}. `set-fog` {type 0 both/1 day/2 night, amount 0–100 (-1 leave), color (-1 leave)}. `set-sound` {day, night (ambientsound rows, -1 leave), volume 0–100, play 0/1}. `reload-area`: sends the area's script-made state to every player in it again and an `area-reload` notify {what: "all"}.

Request 487: `say` {target (a living non-player creature that is not a DM avatar, a placeable or a door), text (1000 characters at most), volume 0 talk/1 whisper/2 shout} makes that object speak without possession, by the road of `World.Speak` (chat script, languages, eavesdropping, listeners' OnConversation). Event `SAY` (`NUM_TARGETS`, `TARGET_1`, `TEXT`, `VOLUME`); a skip says nothing. C#: `DMActions.Say(world, session, target, text, volume)`.

Request 487, the rest: `emote` {target, value (ANIMATION_*), amount (seconds for a looping one)}, `move-to` {target, pos, value 1 = run}, `follow` {target, item (the leader; keeps 2 m until told otherwise)}, `attack` {target, item (a creature, door or placeable of the same area)}, `stop` {target}. The target is a living non-player creature that is not a DM avatar and takes orders; the order replaces what it was doing. Events `EMOTE`, `MOVE_TO`, `FOLLOW`, `ATTACK`, `STOP` (BEFORE/AFTER, a skip cancels). C#: `DMActions.Emote/MoveTo/Follow/Attack/Stop`, `DMActions.CanCommand`.

Request 488: `narrate` {text, target? (a player's creature or an area; omitted: the DM's own area), value (style 0/1/2), name (shown as the source)}; event `NARRATE` (`TEXT`, `STYLE`, `FROM`; `NUM_TARGETS`, `TARGET_1` when aimed). Request 491: `check` {target, type skill|save|ability, value (skill row, save 1–3, ability 0–5), amount (DC), text (reason)}; event `CHECK` (`TYPE`, `ID`, `DC`, `REASON`); the DM's connection gets the numbers as a message and the player a `check-result` notify.
