# Native crafting in place of PRC8's conversations (fork)

System `CRAFTING` (ForkSystems; tabletop rules only, on by default). With it on, PRC8's crafting power
(ImpactScript `prc_craft`, spell 2255) no longer opens a conversation:

| Used on | What happens |
|---|---|
| yourself (or a place) | notify `mcraft-show` `{}` (subject: the caster); the client opens `MundaneCraftWindow`, which asks `mcraft-open` |
| an item you carry | notify `enchant-item` (same as the `enchant-open` request); the enchanting window opens on it |
| an item you don't carry | a message, nothing else |

With it off, and under the classic rules, PRC8's `prc_craft` runs as before.

The other crafting conversations need nothing: `forge_conv` and `prc_crft_poison` are not in PRC8's released scripts, and
nothing in it starts `prc_alcpm_convo` (poisons and alchemical items are pages of the craftsman's window).

For the client line (C): nothing to draw. `PrcRites` keeps the `prc_craft`/`forge_conv` cards for the old version.

**Crafting token** (PRC8's): a creature no player runs, or a placeable, holding an item tagged `PRC_CRAFT_TOKEN` within 10 m waives the item creation feat for enchanting, potions, scrolls and wands (`ForkCraftToken`). Not for staffs, rods, constructs or the other makings.

**PRC8's switches** the native crafting honors (`ForkCraftSwitches`): `PRC_DISABLE_CRAFT`, area `PRC_AREA_DISABLE_CRAFTING` with `PRC_AREA_DISABLE_CRAFTING_INVERT` (making, copying, the crafting power; not repair), `PRC_CRAFTING_MUNDANE_COST_SCALE` (raw materials' gold).

## A race's own crafts (request 709)

The craftsman's window lists the rows of `fork_boats` in a group of its own, "Race abilities" (key `race:<Label>`), under the tabletop
rules. Everybody sees them; one without the row's `Feat` reads its `Need` and can't start. The raw materials are a third of `PriceGp`
(rounded down). Nothing goes into the pack: the finished work sets `Bit` in the maker's int `Local`. `Instant` = 1 is one check at
`DC` (a miss by 5 or more loses half the materials). Columns: Label, Name, DC, PriceGp, Skill, Feat, Need, Local, Bit, Instant,
Preview (a model name); a table may carry more for its scripts (SpeedFeet, Seats, Vfx).

## Suits of armor

All suits share one base item, so the plain list offered only one. `MundaneCraft.ArmorOptions` adds the stock suits (`nw_aarcl001`-`012`) with keys `armor:<resref>`; `MundaneCraft.Plain` makes the right plain item for an option.
