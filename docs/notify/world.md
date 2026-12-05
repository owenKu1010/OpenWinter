# Notify kinds: world package

Doors, placeables, traps, transitions, encounters, sound, music, weather, area
settings, tiles and object visual overrides. Sent with
`IWorldOutput.Notify(kind, subject, data, player)`. Unless "to player" is noted,
the message goes to everyone in the subject's area (everyone, when the subject is
null or the module). Vectors are `[x, y, z]` arrays.

Door and placeable animations are not notify kinds: they go through
`IWorldOutput.PlayAnimation` with `ANIMATION_DOOR_OPEN1/OPEN2/CLOSE` (205/206/204)
and `ANIMATION_PLACEABLE_OPEN/CLOSE` (202/203); the open and locked states reach
clients in the object's update flags (`ObjectFlags.Open`, `ObjectFlags.Locked`).
Sitting uses `PlayAnimation(ANIMATION_LOOPING_SIT_CHAIR)`.

When a player enters an area, `AreaStateSync` re-sends the current state of the
area-wide kinds below (audio, weather, fog, skybox, wind, light directions set by
script, grass, the player's explored tiles) and of object overrides
(visual transforms, texture/animation replacements, disabled map pins, traps the player
has detected) to that player.

On the client, `client/Views/WorldFx/WorldFxPlayer.cs` shows these kinds (and `beam`,
`fog-color`, `area-light-color`, `tile-light`, `hilite-color` from the other packages);
`--capture-fx <dir>` screenshots each of them using `tests/scripts/fx_*.nss`.

| kind | subject | data fields | meaning |
| --- | --- | --- | --- |
| `object-use` | the creature using a container | `target` (object id), `animation` (model clip name, currently `getmid`) | One short reach after a successful container click. Scripted use and `/loot` do not emit this. The lid uses its open-state transition independently. |
| `play-sound` | the object playing it | `resref`, `position`, `strref` (-1 unless PlaySoundByStrRef) | One-shot mono sound at the object (PlaySound, PlaySoundByStrRef). |
| `sound-object` | sound object | `action` (`play`/`stop`/`volume`/`position`), `active`, `volume` (0-127), `position`, `sounds` (resrefs) | A placed sound object changed. |
| `area-audio` | area | `musicDay`, `musicNight`, `musicBattle` (ambientmusic.2da rows), `musicDelay` (ms), `musicPlaying`, `battlePlaying`, `ambientDay`, `ambientNight` (ambientsound.2da rows), `ambientDayVolume`, `ambientNightVolume` (the area's 0-127 scale; the setters allow 0-100), `ambientPlaying` | Background/battle music or ambient sound changed (Music*/AmbientSound*). |
| `battle-music` | the player | `on` | This player's battle music starts (a creature attacked her while she is not plot) or ends (a while after the fight). See [AUDIO.md](../AUDIO.md). |
| `weather` | area | `weather` (WEATHER_CLEAR 0, RAIN 1, SNOW 2), `lightning` (the area's ChanceLightning, percent) | The area's weather changed (SetWeather, or the periodic roll from ChanceRain/ChanceSnow). |
| `area-fog` | area | `sun`, `moon` (0-100) | Fog amounts changed (SetFogAmount). |
| `area-skybox` | area | `skybox` (skyboxes.2da row) | SetSkyBox. |
| `area-light-direction` | area | `type` (AREA_LIGHT_DIRECTION_MOON 0 / SUN 1), `direction`, `fade` (seconds) | SetAreaLightDirection. |
| `area-wind` | area | `direction`, `magnitude`, `yaw`, `pitch` | SetAreaWind. |
| `area-recompute-lighting` | area | `placeables`: `[{id, on}]` illumination of every placeable | RecomputeStaticLighting (applies buffered SetPlaceableIllumination changes). |
| `ground-heights` | area | `patches`: `[{id, round, x0, y0, x1, y1, rise}]` (OW_HEIGHTS; a circle is centre x0,y0 and radius x1; metres), `triggers`: `[{id, rise, points: [[x,y,z],...]}]` (trigger local OW_HEIGHT), `ground`: `[{id, round, x0, y0, x1, y1, rise}]` (OW_GROUND_HEIGHT, heights that already move the walkmesh and creatures' z) | Raised and lowered ground (requests 146, 399): to a player on entering an area that has any, and to everyone in the area when a patch is laid or removed or a height local changes. Later patches override earlier ones, patches override triggers; `ground` adds up. Nothing is sent under classic rules. |
| `water-level` | area | `patches`: `[{id, round, x0, y0, x1, y1, feet}]` (OW_WATER; a circle is centre x0,y0 and radius x1, metres; `feet` positive is higher water, negative lower), `depth`: feet (OW_WATER_DEPTH, 10 when unset). Sent to everyone in the area when a `WaterLevel` change is made or taken away, and to a player on arrival (only when the area has changes). The server has already made the deep water and the dry ground swimmable or walkable; the client draws the water plane that much higher or lower over the circles and rectangles (request 421). |
| `zones` | area | `zones`: `[{id, tag, x, y, radius, open, rate, cap, ints, floats, strings}]` (request 430; metres; a zone is a circle centre x,y inside the area; `open` true = its edge lets anybody through; `rate` the metres a day the radius grows by now, 0 when fixed, `cap` what it grows to; `ints`, `floats`, `strings`: the zone's own variables named OW_* by their names, e.g. OW_NO_AIR, OW_COLD, OW_ZONE_WATER, OW_ZONE_SUN_FOG) | The zones of an area, the full list each time (empty list = none left): to everyone in the area when a zone is made, removed, resized, opened or closed, grows by 0.05 m or more, or one of its variables is set; and to a player on arrival (only when the area has zones). **The client draws the edge**: a fog or void wall in the same style as the area bounds (`OW_BOUNDS_R`) along each zone's circle when it is not `open`, and animates the radius by `rate` per game day between messages (a game day is 24 game hours, see the clock). The server already stops walking, flying and paths at that circle (a ring 0.6 m thick, centred on the radius), so drawing the wall a little inside or on the circle is right. A player inside a zone that sets its own fog, sky, weather or music is also sent area-fog, area-skybox, weather, area-audio for himself alone (with the zone's values on entering, the area's again on leaving), so those need no client work. The client may soften light, fog and sky at the circle's edge, but the protocol has no ambient-light colour message, so local lighting needs a new client feature. |
| `area-tiles` | area | `tileset`, `flags` (SETTILE_FLAG_*), `tiles`: `[{index, id, orientation, height, animLoop1, animLoop2, animLoop3}]` | Tiles changed (SetTile, SetTileJson, SetTileAnimationLoops). The server walkmesh is rebuilt. Also sent to ONE player (the notify names him) when a terrain illusion (`TerrainIllusion`, request 421) is made over the area, or he sees through it or it ends: then the tiles are what that player is to see and the server walkmesh is not changed. The LoadArea tiles a player gets on arrival are likewise his own view. |
| `area-reload` | area | `what` (`grass` / `border`) | ReloadAreaGrass / ReloadAreaBorder. |
| `area-grass` | area | either `material`, `texture`, `density`, `height`, `ambient`, `diffuse`; or `material`, `removed: true`; or `defaultDisabled` | Grass overrides (SetAreaGrassOverride, RemoveAreaGrassOverride, SetAreaDefaultGrassDisabled). |
| `map-pin` | waypoint | `enabled`, `note`, `position` | SetMapPinEnabled. |
| `map-explored` | area | `area` (id), `explored` | ExploreAreaForPlayer, to player. |
| `tile-explored` | area | `area` (id), `x`, `y`, `explored` | SetTileExplored, to player. |
| `area-transition-bmp` | the player | `predefined` (AREA_TRANSITION_*), `custom` (bitmap resref) | SetAreaTransitionBMP, to player. |
| `day-night` | the player | `night` (bool), `transition` (seconds) | DayToNight / NightToDay, to player. |
| `camera-lock` | the player | `which` (`pitch`/`distance`/`direction`), `locked` | LockCamera*, to player. |
| `trap-triggered` | trapped object | `victim` (object id), `type` (TRAP_BASE_TYPE_*) | A trap went off. |
| `trap-detected` | trapped object | `detected`, `type`, `flagged`, `geometry` (trap triggers: their polygon `[[x, y, z], ...]`, since clients don't get triggers; else null) | The player detected (or lost) a trap, to player. |
| `trap-disarmed` | trapped object | `by` (object id or OBJECT_INVALID) | A trap was disarmed or disabled. |
| `visual-transform` | creature/placeable/item/door | `transform` (OBJECT_VISUAL_TRANSFORM_*), `scope`, `from`, `value`, `lerp` (LERP_*), `duration`, `pauseWithGame`, `behavior`, `repeats`; when re-sent on area entry also `elapsed` (seconds the lerp has run) | SetObjectVisualTransform: animate from `from` to `value`. OpenWinter adds per-axis scale channels 11 (X), 12 (Y), 13 (Z), default 1, multiplied with the uniform scale 10; a placeable also gets its scope-0 channels from the area file (GIT fields OwScale, OwRotateX ...; see FORK_API.md). Also sent when a placeable with transforms comes into a running area. |
| `visual-transform-clear` | object | `scope` (-1 = all) | ClearObjectVisualTransform. |
| `object-texture` | object | `old`, `new` ("" restores) | ReplaceObjectTexture. |
| `object-animation` | object | `old`, `new` ("" restores) | ReplaceObjectAnimation. |
| `texture-override` | the player, or none (all players) | `old`, `new` ("" clears) | SetTextureOverride. |
| `material-uniform` | object | `material`, `param`, `type` (`int`/`vec4`), `value` (array) | SetMaterialShaderUniformInt/Vec4. |
| `material-uniform-reset` | object | `material`, `param` ("" = all) | ResetMaterialShaderUniforms. |
| `shader-uniform` | the player | `shader` (SHADER_UNIFORM_*), `type` (`float`/`int`/`vec4`), `value` (array) | SetShaderUniform*, to player. |

## Event data keys

Set by this package (read with the usual getters): `OpenedBy`, `ClosedBy`, `LockedBy`,
`UnlockedBy`, `UsedBy`, `Clicking` (door/trigger OnClick, OnFailToOpen, placeable OnClick),
`Entering`/`Exiting` (encounters; trap scripts get `Entering` = the victim),
`BlockingDoor` (creature OnBlocked), `Disarmer` (OnDisarm).

Ground `tile-action` requests raise the module's `Mod_OnPlrTileAct` event with
`TileActionId` (int), `TileActionPosition` (Vector3), `TileActionPlayer` (object id),
and `EventScriptType`3020. The corresponding `tile-actions` query returns the
module's surface-defined names/icons/IDs to the requesting player only. Both
requests validate current area and ground position; activation rechecks the
configured action.
