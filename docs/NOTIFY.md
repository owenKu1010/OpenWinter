# Notify kinds

Server-to-client engine events sent with `IWorldOutput.Notify(kind, subject, data, player)`.
Each entry: kind, subject, and the JSON fields. Kinds are listed by the package that sends them:

- [combat](notify/combat.md): attacks, impacts and combat feedback
- [creature](notify/creature.md): experience, alignment, highlight, fog and light colours
- [dm](notify/dm.md): the Dungeon Master client
- [effects](notify/effects.md): visual effects, hit points, death and spell presentation timing
- [items](notify/items.md): inventory, equipment and stores
- [player](notify/player.md): messages, journal, NUI, parties and the player list
- [progression](notify/progression.md): character creation and level-up
- [savegame](notify/savegame.md): save, load and the Save/Load window
- [skills](notify/skills.md): action modes, stealth and skill use
- [society](notify/society.md): party membership
- [spells](notify/spells.md): casting, targeting and spell visuals
- [world](notify/world.md): doors, placeables, sound, music, weather and area settings

New kinds go in the file of the package that sends them. Kinds that belong to no package:

| kind | subject | data |
| --- | --- | --- |
| `object-portrait` | object | `portrait`: the portrait's texture base name (add the size letter), "" for none. Sent by the NWN bridge when an object's portrait changes after it spawned. |
| `creature-bump` | displaced creature | `from`, `to`: three-number world positions (Z-up); `facing`: retained radians. Server position changes immediately; the client presents a directional step across one clip cycle. |
| `inventory-denied` | current controlled familiar | `strref`:68708. Closes an attempted inventory window while possessed; the server separately sends the localized feedback message. Does not restrict the character sheet. |
| `quickbar` | current controlled creature | `present`: whether a character/creature layout exists; `slots`: 36 nullable quickbar entries (or null when absent); `authoritative`: saved server character state wins over legacy client layouts; `localCache`: whether the client may read/write its named character cache. A possessed familiar returns `localCache=false`, `authoritative=true`, and an empty present layout when it has no QBList. |
| `status` | the player's creature | Sent to that player only, after the client has sent a `status` request, whenever the rows change. `now`: the game time; `rows`: the player's own rows; `shared`: rows everyone concerned sees alike (an initiative order). Each row: `id`, `group`, `groupName` (a row with a group belongs to that panel, the others to the status strip), `kind` (0 text, 1 bar `current`/`max`, 2 countdown to `until` on the same clock as `now`, 3 toggle `on`, 4 button, 5 list `lines`), `icon` (a code the client maps to its own picture set, text when it has none), `severity` (0 normal, 1 warning, 2 danger: the frame), `title`, `value`, `detail` (lines for the pointer), `feat`/`sub`/`arg`/`target` (pressed: send `use-feat` {feat, sub, arg, target or pos}; `target` 0 none, 1 a creature, 2 a place; `feat` -1: none), `act` (pressed: send `status-act` {act, id, arg} instead), `disabled` (a reason key; empty: can be pressed). Request 247: `titleArgs`, `valueArgs` (strings that fill `{0}`, `{1}`... of `title` and `value` after the key is translated; never keys themselves), `objects` (ids, one for each of `lines`, 0 none: a click on the line picks it), `targetId` (not 0: pressed, send `use-feat` with this `target` without asking the player to pick), `at` (`[x, y, z]` or null: pressed, send it as `use-feat`'s `pos`; `targetId` wins). All texts are English keys. |
| `graft-offers` | the player's creature | The answer to a `graft-offers` request {bearer} (request 234), to that player only. Whether to offer a way in at all: the `hud` notify's `self.canGraft` (request 334: the creature knows a kind of graft, or holds a spare). `bearer`: the body asked about (the player's own when none, or when the one named is not within 10 m in the same area); `gold`, `pool` (XP in the graft pool), `fast`; `job` (the graft the maker is at work on, -1 none) and `removal`; `offers`: what the maker can make, each `graft` (the fork_graft row), `label`, `name` (a key), `kind`, `slot`, `hp` (hit points given up), `gold`, `xp`, `fromPool`, `hours` (of work), `code` (1: it can start now; else why not, the codes of FORK_API), `missingSpell` (a spells.2da row, -1 none), `spare` (hours a spare at hand still lives, 0 none), `suits` (false: the body is not one it is meant for); `worn`: what the body wears, each `graft`, `label`, `name`, `slot`, `hp`, `witherLeft` (hours until it drops off, 0: it stays). |
| `graft-result` | the player's creature | To that player only, after `graft-begin` {bearer, graft}, `graft-remove` {bearer, graft} or a press of the work's buttons: `op` (`begin`, `remove`, `resume`, `skip`, `cancel`), `graft`, `code` (1: done; else the refusal). |
| `game-time` | the player's creature | 游戏日期、时间与月相，给客户端 HUD（需求 364）。只给该玩家；玩家登入、进区域时送一次，之后日、小时、月相、满月日或距下个满月日变了才送（分钟不触发，但载荷带送出那刻的分钟）。`day`: 战役天数（自 0 年起，一月 28 天）；`year`、`month`、`dayOfMonth`、`hour`、`minute`、`minutesPerHour`；`moonPhase`: 0 新月、1 娥眉月渐盈、2 上弦、3 盈凸、4 满月、5 亏凸、6 下弦、7 残月；`fullMoon`: 今天是满月日；`daysToFullMoon`: 距下个满月日第一天还有几天（满月日当天 0，月亮从不满回 -1）；`moonDay`、`moonCycle`: 周期里的第几天与周期天数。PnP 与经典都送；没有输出的世界（编辑器）不送。 |
| `panel-reply` | the player's creature | 面板桥的答覆（需求 346）：玩家送 `panel-call` {panel, op, args} 后，模组脚本（模组字串 OW_PANEL_SCRIPT）把答案 JSON 放进 OW_PANEL_REPLY，或脚本调 OW_PanelNotify 主动推。`panel`、`op`（主动推时为空）、`data`（答案的 JSON；不是 JSON 就是原文字串）。只给该玩家。 |
| `incarnum-panel` | the player's creature | Pressing the class panel's "Open the soulmelds" row (status-act `incarnum-open`) opens the soulmeld window on that client; an `incarnum-state` follows. To that player only. |
| `incarnum-state` | the player's creature | The answer to an `incarnum-state` request (and sent after every `incarnum-shape` / `incarnum-invest`), to that player only. `enabled` (false: the engine's incarnum is off, nothing else follows); `canShape` (once a day, after rest), `pool`, `free`, `damage` (essentia damage), `invested`, `totalMelds` (soulmelds it can shape), `rapidLeft`, `rebindLeft` (uses of those two abilities left today), `deadMagic`; `classes`: each `cls`, `level`, `meldshaper`, `maxMelds`, `links`, `chakras` (names it may link), `capacity`, `totemCapacity`; `shaped`: each `meld` (a fork_meld row), `label`, `name` (a key), `cls`, `chakra`, `links`, `essentia`, `capacity`, `dc`, `save`; `available`: each `meld`, `label`, `name`, `cls`, `chakras`, `align`, `fits` (its alignment suits the shaper), `totem` (may link to the totem chakra); `others`: the incarnum feats as receptacles, each `name` (the key `incarnum-invest` uses), `label` (a text key), `essentia`, `capacity`. |
| `incarnum-result` | the player's creature | To that player only, after `incarnum-rapid` {index, meld, chakra} (Rapid Meldshaping), `incarnum-rebind` {from, to} (Rebind Totem Soulmeld) or `incarnum-shape` {melds: [{meld, class, chakra, links}]} or `incarnum-invest` {essentia: [..], others: {name: amount}}: `op` ("shape" or "invest"), `code` (0 done; else the number of the refusal: `ForkIncarnum.ShapeError` for shape, `InvestError` for invest), `index` (which entry was refused, -1 none). |
| `graft-panel` | the player's creature | A script (`OW_GraftPanel`) asks the client to open the graft panel on `bearer`. |
| `aoe-light` | the area | Request 262: the area of effect `id` now has light `percent` inside (0 pitch dark, 100 unchanged, 200 twice as bright; -1 the change is gone). Sent when a script changes a live area (`OW_AreaLight`); only players who know a hidden area get it. The client does not draw it yet. |
| `class-panel` | the player's creature | Sent to that player only, at once after the client sends a `class-panel` request and then whenever the groups change (checked about once a second; `ClassPanelFeed`). `time`: the world time (`World.Time`) the timers' `until` count on; `groups`: `[{ id, title, rows }]`, each row `kind` (`text`, `bar`, `timer`, `toggle`, `action`, `list`), `label`, `value`, `args` (fill `{0}`…), `current`/`max`, `until`, `on`, `feat`/`sub`, `target` (an object id: use the feat on it), `at` ([x,y,z]: use it there), `disabled`, `items`, `objects` (an object per list item, 0 none), `arg` (a number the button's use-feat carries: `OW_UI_ARG`), `severity` (`good`, `warning`, `bad`). Texts are English keys. Moves to `status` once its rows can carry arguments (接口需求 247). |
| `rules-info` | the player's creature | 需求 414：这场游戏实际用的规则，只给该玩家。登入、进区域、收到 `rules-info` 或 `prc-options` 请求、内容有变（每秒查一次）时送。`classic`（经典规则）、`systems`：每个替换系统 `{code, name, desc, on（ForkSystems.On）, locked（选择已锁或模组钉死）, record（角色的 OW_SYSVER_ 纪录：true 新、false PRC8、null 没有）}`，`templates`：角色身上的 fork 模板 `{label, name, la}`，`la`：`{total（种族加模板的等级调整）, pnp（种族的数字来自 ForkPnpLA）}`。文字是英文键，客户端用 cn.tsv 译成简中，同职业面板。 |
| `speech-at` | the area | 需求 415：`SpeakFrom` 说话前先发，`{speaker, x, y, z, text, volume}`；客户端可把这句话的气泡放在 (x,y,z) 而不是说话者头上。普通聊天行照常另发。 |
| `viewpoint` | the player's creature | 需求 417 第 12 项（窥视之眼）：只给该玩家。玩家局部物件 `OW_SEES_WITH` 指着一个生物（同一区域）时，每 0.5 秒查一次，设上、眼睛移动超过 0.25 米或转向超过 5 度时发 `{eye, x, y, z, facing}`（眼睛的物件号、位置含飞行高度、朝向度数）；不再有眼睛发 `{eye: 0}`。客户端请求 `viewpoint` 取回现状。客户端还不画。 |
| `illusion` | the area | 需求 417 第 13 项：`OpenWinter.Illusion` 造了一个影像或声音，`{id, caster, kind, x, y, z, text, radius, seconds}`（kind `image`：`text` 是要画的蓝图或外观；`sound`：音效资源或所听到的话；`seconds` 0＝到结束为止）。客户端请求 `illusions`（进区域时）会把仍在进行的逐个再发给该玩家。客户端还不画。 |
| `illusion-end` | the area | 需求 417 第 13 项：`{id}`，影像或声音结束（`OpenWinter.IllusionEnd` 或时间到）。 |

## Quickbar requests and control changes

`quickbar` reads the current controlled creature. `quickbar-set` accepts
`{creature, index, slot}`: `creature` is the controlled object ID used when the edit
was made, `index` is 0-35, and `slot` is an action or null (a deliberate clear).
The server rejects a supplied `creature` that no longer matches control. A client
may omit the field; item ownership validation still applies.

`ControlObject` changes the client session's controlled ID and synchronously
raises `ControlledChanged(uint)`. The quickbar clears its displayed slots and
ability/item/target caches immediately, then requests `quickbar`, `abilities`,
and `spellbook` for the new creature once its object view is available. Replies
for the previous creature cannot alter the new bar. Character disk cache access
waits for the `quickbar.localCache` decision. The quickbar itself is described in
[QUICKBAR_RADIAL.md](QUICKBAR_RADIAL.md).
