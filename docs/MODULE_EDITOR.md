# Module editor

OpenWinter's built-in module editor. It is being built in stages; this page says what each
finished stage does and how to run it. The storage layer under it is described in
[MODULE_EDITOR_STORAGE.md](MODULE_EDITOR_STORAGE.md).

## Where the code is

| Part | Place | Depends on |
|---|---|---|
| Editing core: storage, text encodings, undo history, module index | `src/OpenWinter.Editor` | nothing (no Godot, no engine code) |
| Command-line tool: round-trip acceptance, `set-text`, `tiles-check` | `src/OpenWinter.Editor.Tool` | core, `OpenWinter.Aurora` (resource type names only) |
| The editor screen | `client/Editor` | core, the client's views and UI kit |
| Tests | `tests/OpenWinter.Editor.Tests` | core |

The screen never changes module data itself. Every change is an `IEditCommand` on the
`CommandStack`, which is what makes undo and redo possible.

## Stage 1: open and look (read-only)

Start the client with a module:

```
tools/godot.sh -- --editor "My Module"          # a name in the user's modules folder
tools/godot.sh -- --editor C:/path/to/file.mod  # or a path
```

Closing the editor returns to the main menu. (The main-menu entry came with stage 2.)

The screen:

- **Top bar**: module name and file, then what the editor found: text encoding (marked
  *uncertain* when the module's non-ASCII strings do not agree nine in ten), numbers of areas,
  resources and hak packs, and how many resources could not be read. Undo and redo are there
  and wired to the history; nothing fills it in this stage.
- **Left**: areas in module order (areas in the archive that `module.ifo` does not list
  follow), then every resource by type. The filter matches area names and resource names.
  A heading shows at most 400 rows; the filter brings the rest into reach.
- **Middle**: the chosen area as the game draws it, all of it revealed. Right drag turns the
  camera, middle drag or W A S D moves it, the wheel zooms, F shows the whole area. The
  *work light* (on by default) adds a plain light from the camera and removes fog, so a cellar
  at night can be read; off shows the area's own lighting. Placeables and doors are drawn
  as models; everything else placed in the area is marked (stage 2).
- **Right**: the fields of the chosen resource (the area's `.are` when an area is chosen):
  label, type, value, with structs and lists opening in place. Text is decoded as what its own
  bytes say it is; bytes valid as both GBK and Big5 follow the module's encoding.

## Stage 2: change fields, save, objects in the view

**Main menu.** *Module editor* lists the modules as the play screen does, under its own
heading; *Edit* opens one. The game's own modules open read-only.

**Changing a field.** Choose a row on the right; *Edit field* below the list takes the new
value. Numbers, resource names, text and one language of a localized text can be changed
(a localized text also takes a talk-table entry number); structs, lists and binary data are
shown only. Under the box the editor says how the value will be stored (characters and bytes
in the module's encoding) or why it cannot be. Enter applies a one-line value, Ctrl+Enter
always; *Revert* puts the stored value back in the box. `FieldEdit` in the core does the
checking and the conversion, and every change is a `SetFieldCommand`, so Ctrl+Z and Ctrl+Y
(or the buttons) walk the history. The history survives a save.

**Encoding question.** Asked once per module, before the first non-ASCII text is written into
a module whose encoding is *uncertain*, and again whenever a text cannot be written in the
encoding in use: UTF-8, GBK, Big5 or cancel, the encoding in use first (it is the answer
Enter gives). The encoding chip in the top bar opens the same
question at any time. Text already in the module is never converted.

**Saving.** *Save* or Ctrl+S. The view lets go of the module file, `ModuleFile.Save` writes a
temporary file, reads it back, keeps the previous file under `<module>.bak/` and puts the new
one in its place; then the view opens the file again on the same area with the camera where
it was. The status line says how many resources changed and where the backup is. When a save
fails the module file is as it was, the changes stay in the editor, and a message says why
and where anything written was left. A module that could only be opened read-only shows
*Read only* and has no save.

**Leaving.** Closing the editor or the window with unsaved changes asks: save, discard, or
stay. Enter gives the first answer, Esc the last.

**Objects in the view.** Creatures, items, waypoints, stores, sounds and the other things
placed in the area stand as coloured pins, one colour per kind; triggers and encounters are
drawn as their outlines. *Markers* above the view turns kinds on and off. A left click
without dragging picks the nearest pin within 22 pixels; the same objects are listed under
the area list on the left, grouped by kind. A picked object is drawn white, and its struct
from the area's `.git` opens on the right, where its fields are edited like any others.
Moving a pin's position fields moves the pin at once.

Limits of this stage:

- (Lifted in stage 3: models follow the data; objects are added, removed and dragged;
  lists gain and lose entries.)
- The reason given by a failed save is in English when it carries file names or numbers.
- One resource manager serves the whole session, so changing area no longer reads the hak
  packs again; a save opens it again.

## Stage 3: add, remove, move and turn objects; list entries

Core, `src/OpenWinter.Editor/Commands/ObjectEdit.cs` (no Godot, tested in
`tests/OpenWinter.Editor.Tests/ObjectEditTests.cs`):

- `InsertStructCommand` / `RemoveStructCommand` put a struct into a list field or take it
  out, at a given index; inserting into a list the owner does not have adds the field, and
  undo takes it away again. `GffStruct.Clone()` is the deep copy both rely on.
- `ObjectEdit.Move` writes a position into the three fields the kind keeps it in (the labels
  come from `AreaObject`); the outline of a trigger or an encounter is stored relative
  to that position and so comes along.
- `ObjectEdit.Facing` / `Face` read and write the direction in whichever form the kind
  keeps it: `Bearing`, or the `XOrientation`/`YOrientation` pair. Kinds with neither cannot
  be turned.
- `ObjectEdit.Delete`, `Duplicate` (a deep copy, one metre east, next in the same list),
  `NewWaypoint` (a waypoint with the fields the game's own files carry, and a tag not yet
  used in the area, from `FreeTag`).
- `ObjectEdit.Place` makes an area instance from a blueprint of the module: a copy of the
  blueprint's fields without `Comment` and `PaletteID`, with `TemplateResRef`, the position
  and the direction added. `PlacedKind` says which blueprint types this covers: `utp`,
  `utd`, `uti`, `uts`, `utw`.

Every one is a command on the same history as field edits: undo and redo cover them, and
nothing is written until Save.

Screen (`client/Editor/EditorScreen.Objects.cs`):

- Under the object list: **Add waypoint**, **Place blueprint** (the blueprint last opened
  under Resources), **Duplicate** (Ctrl+D), **Delete** (Delete, only while the view or the
  object list has the keyboard), **Turn left** / **Turn right** (Q / E, 15 degrees).
  New objects go where the middle of the view meets the ground.
- Dragging a marker with the left button moves the object over the walkable ground; where
  the ray meets none, over the level plane at the object's height. The object is drawn at
  the new place while dragged and its data changes once, on release (one history entry);
  Esc gives the drag up.
- Under the field list: **Duplicate entry** / **Remove entry** act on the selected entry of
  any list of what is shown (an item of a creature's `ItemList`, a class, a variable). The
  field list is built again when entries or fields come or go, keeping open rows open.

View (`client/Editor/EditorStage.cs`): the models of placeables and doors are now made
from the editor's data, not from the file: moved, turned, added and removed with their
object, and built again when `Appearance`, `GenericType` or `AnimationState` changes.
`Ground(screen, fallbackZ)` is the ray against `AreaView.WalkTriangles` that dragging and
placing use.

Limits of this stage (the first two were lifted in stage 4):

- Creatures, stores, triggers and encounters cannot be placed from a blueprint (they can be
  duplicated, moved and deleted); only the module's own blueprints are offered, not the
  game's stock ones, and there is no palette: a blueprint is chosen by opening it under
  Resources.
- A trigger's or encounter's outline cannot be drawn or reshaped.
- Turning is in steps of 15 degrees; a free angle goes in through the field.
- A dragged object keeps its height above the ground it was taken from; it is not snapped
  to a grid and other objects do not block it.
- Creatures and items have no model in the view, only their marker.
- Not checked by hand: a person dragging with a real mouse; the original toolset and
  NWN:EE opening an area with objects added by the editor.

## Stage 4: blueprint palette, outlines, layers

Core (no Godot):

- `src/OpenWinter.Editor/Browse/BlueprintPalette.cs` reads a palette file (`.itp`, type 2030:
  `creaturepalstd`, `doorpalstd`, `encounterpalstd`, `itempalstd`, `placeablepalstd`,
  `soundpalstd`, `storepalstd`, `triggerpalstd`, `waypointpalstd`) into a tree of categories
  and blueprints. Category names come from `STRREF` through the talk table, or from `NAME`.
  Categories left empty, and entries whose blueprint is not among the resources, are dropped.
- `src/OpenWinter.Editor/Commands/OutlineEdit.cs` (tested in `OutlineEditTests.cs`) changes
  the outline of a trigger or an encounter: `MovePoint`, `InsertPoint`, `RemovePoint` (never
  below three corners) and `Replace` (a whole new outline; the object's position moves to its
  first corner, because the stored points are relative to the position).
- `ObjectEdit.Place` now also covers creatures (`utc`), stores (`utm`), triggers (`utt`) and
  encounters (`ute`). A placed trigger or encounter gets a square outline of
  `NewOutlineSide` (4 m) to start from; an encounter also gets an empty `SpawnPointList`.

Screen:

- `client/Editor/EditorScreen.Blueprints.cs`: the browser on the left has a **Blueprints**
  group above Resources, one branch per kind. Under each: *In this module (n)*, *Game (n)*
  (the game's palette, in its categories) and *Game, not in its palette (n)* (the game's
  other blueprints of the kind, by name). The game's lists are read when the branch is first
  opened. With a filter the matches show as a flat list. Clicking a blueprint shows its
  fields (the game's ones read-only: they are not in the module file); a double click or
  Enter places it in the middle of the view, dragging it into the view places it where it is
  dropped, and **Place blueprint** places the chosen one. The module's own blueprint of a
  name wins over the game's, as it does in the game.
- `client/Editor/EditorScreen.Outline.cs`: with a trigger or an encounter selected its corners
  show as handles. Dragging one moves it over the ground (one history entry, Esc gives it
  up); clicking one chooses it. **Add corner** puts one halfway to the next corner,
  **Remove corner** takes the chosen one out. **Draw outline** starts a new outline: each
  click on the ground is a corner, Enter or a double click finishes, Backspace takes the last
  corner back, Esc leaves the outline as it was.
- The view's menu is now **Layers**: a hidden kind loses its markers, outlines and models,
  and cannot be picked.

Limits of this stage:

- A new outline's corners lie on the walkable ground under the clicks (or on the level
  plane at the object's height); corners are not snapped and an outline that crosses itself
  is not refused.
- An encounter's spawn points and creature list are edited as fields and list entries; there
  is nothing to place a spawn point in the view.
- The game's blueprints cannot be changed or copied into the module as blueprints; only
  placed. Creatures and items still have no model in the view.
- A module's own blueprints are listed by name, not by the categories of the module's
  custom palette.
- Not checked by hand: dragging from the tree with a real mouse (the drop itself was run),
  the double click, that a hidden layer's models vanish (the code hides them; the capture
  only shows the markers gone), the original toolset, NWN:EE and the OpenWinter game opening
  an area with objects placed and outlines drawn here.

## Stage 5: painting the ground

The user never chooses tiles. A brush says what the ground is to be, and the tiles that show
it are found.

How an area's tiles are read (measured, not assumed: `tiles-check` below):

- `Tile_List` runs row by row from the bottom (south) row up; cell (x, y) is entry
  `x + y * Width` and covers 10 m by 10 m from (10x, 10y).
- A tileset's `.set` file gives every tile a terrain and a height at each corner (top left,
  top right, bottom right, bottom left) and what crosses each edge (top, right, bottom, left).
  A tile with `Tile_Orientation` n shows at corner c what the file has at corner (c + n) mod 4.
- So an area is a grid of corners, each with one terrain and one level, and of edges, each
  with one crosser or none. On 578 areas of three modules (29,691 cells) no tile was unknown
  to its tileset and 18 cells disagreed with a neighbour.

Core (no Godot), `src/OpenWinter.Editor/Tiles`, tested in `TileTests.cs`:

- `Tileset.Parse` reads a `.set` file: terrains, crossers, tiles, groups, `Default`,
  `Transition` (metres per level), `HasHeightTransition`. It is the editor's own small reader,
  kept until the engine has a typed tileset model (interface request 5), which then replaces it.
- `TileMap` is an area as corners and edges; `Fits(x, y)` says whether a cell's tile shows
  what the grids say.
- `TileSolver` lists the tiles that show given corners, levels and edges exactly. `Pick`
  takes plain ground before tiles that belong to a group, the same tile each time for a cell.
- `TileStroke` is one change worked out on a copy: `SetTerrain` and `Raise` at a corner,
  `SetEdge` on an edge, `SetTile` and `PlaceGroup` on cells are held; `Solve` then gives every
  cell around a tile. Where no tile shows exactly what is asked, the nearest one is taken and
  the corners and edges it differs in change with it, outwards, never what was asked for.
  `Solve` is false when the tileset cannot show it; nothing is then changed. `Command` is the
  stroke as one history entry over `Tile_ID`, `Tile_Orientation` and `Tile_Height`.

Screen (`client/Editor/EditorScreen.Tiles.cs`, `EditorStage.Ground.cs`):

- **Ground** at the top right of the view turns ground painting on. The object list on the
  left gives way to **Ground brushes**: the tileset's terrains; *Raise ground* and *Lower
  ground* where the tileset has height; what can run along edges (roads, walls, streams:
  whatever the tileset calls its crossers) and *Remove from edge*; *Another tile for the same
  ground*; and the tileset's features (its groups, named from the talk table).
- The pointer shows where the brush would act: a corner, an edge, or the cells of a feature.
  Terrain and edge brushes paint along a drag; the others act once a click. The view shows the
  stroke as it grows; releasing keeps it as one history entry, Esc gives it up. Q and E (or
  **Turn feature**) turn the feature to be placed.
- A stroke the tileset has no tiles for is refused with a sentence in the status bar and
  changes nothing. In a module opened read-only the brushes mark but do not change.
- While ground painting is on, clicks do not pick objects. The camera works as before.
- The view draws the whole area again from the editor's tiles after every change
  (`EditorStage.Retile`), also after undo and redo, and when an area with unsaved tile
  changes is shown again.

`tiles-check`:

```
dotnet openwinter-editor-tool.dll tiles-check <game-root> <user-root> <module>... [--strokes <n per area>]
```

reads every area of the modules as corners and edges, counts the cells that disagree with a
neighbour, and tries random strokes. Nothing is written. On Honor Among Thieves CN, Doom of
Icewind Dale and the game's Chapter 1, 20 strokes of each kind per area: terrain 7337 of 7357
solved (4.4 cells changed on average), raise 634 of 677 (19.7), lower 630 of 646 (17.6),
crosser 2754 of 2760 (3.5). No solved stroke left a cell disagreeing with a neighbour.

Limits of this stage:

- No new area, no resizing an area, no changing an area's tileset.
- Objects keep their height when the ground under them is raised or lowered; walkmesh-bound
  things (doors in doorways of a replaced tile, objects on a removed bridge) are not moved or
  warned about.
- A tile's lights and animation loops are kept as they were when its tile changes; there is
  nothing to set them with.
- Raising a corner changes about twenty cells in the game's tilesets: cliffs need room.
  About one raise in fifteen is refused where the tileset has no way to close the slope.
- Brush names are the tileset's own words (English in the game's files); features are named
  from the talk table.
Run on a copy of Doom of Icewind Dale through the window's own mouse input
(`--editor-ground`, below), Chinese interface:

- Frosted Pits (8 by 8, a tileset with height): a raise changed 4 tiles, a second raise at
  the same corner 49, a lower 4, a dragged pit 21, the castle gate feature 15. At Death's Door
  (16 by 15): dragged floor 7, wall 6, a bridge along three edges 16, a feature 9, a bridge
  taken off an edge 2. No cell disagreed with a neighbour after any stroke. A stroke took
  230 to 910 ms from the press to the release, waits of the script included.
- Undoing every stroke gave the tiles the area was opened with; redoing gave the painted ones.
- Saved, the module differs from the original in the two `.are` resources only, and opened
  again Frosted Pits shows the painted tiles.
- *Another tile for the same ground* changed one tile a click in an interior area and was
  refused where the tileset has one tile only.

Not tried: a person's hand on the mouse; the painted areas in the game, in OpenWinter's own
play, or in the original toolset.

## After stage 5: spawn points, creature and item models, blueprints copied into the module

**Spawn points of an encounter.** A selected encounter shows each entry of its
`SpawnPointList` as a cone standing on its tip, joined to the encounter by a line. The
points are kept in area coordinates (not relative to the encounter). *Add spawn point* puts
one in the middle of the view, facing as the last one does; a cone is dragged along the
ground with the mouse; a click on a cone chooses it and *Remove spawn point* takes that one
out. Where a cone and a corner of the outline are both under the mouse the nearer one is
taken, the cone on a tie. Moving the encounter moves its spawn points by the same amount,
and a duplicated encounter gets its own points beside the original's. Each of these is one
undoable change (`Commands/SpawnPointEdit.cs`, `EditorScreen.Spawns.cs`,
`EditorStage.Spawns.cs`).

**Creature and item models.** Creatures placed in the area show as the game draws them:
body, colours, wings and tail, and what they wear and hold (an entry of `Equip_ItemList` is
either a whole item or the name of an item blueprint, which is read once and remembered).
Items show as they lie on the ground. The views are the game's own (`CreatureView`,
`StaticObjectView`) built from the editor's data; each stands in a holder the editor moves
and turns, so dragging never builds a model again, and a model is rebuilt only when a field
that it is made of changes. At most 12 ms of a frame go into building them, the rest on
later frames. What has a model keeps a small marker; a model that cannot be built leaves
the full marker and a line in the log. Hiding the layer hides the models
(`EditorStage.Models.cs`).

**Copy to module.** With a blueprint of the game chosen in the browser, *Copy to module*
adds it to the module as a resource of its own: the name is the original's (cut to 13
characters) and the first free three-digit number, `TemplateResRef` is set to that name,
everything else is as the game has it. The copy appears under *In this module*, can be
changed like any module blueprint and placed. Undo takes the resource out again, also after
a save (`Commands/ResourceEdit.cs`, `ModuleFile.AddResource` / `RemoveResource`).

### What was run

On a copy of Honor Among Thieves CN, area `area003` (5 creatures, 66 items, 2 encounters),
with the window's own mouse events, once with the Chinese and once with the English
interface (`--editor-small`):

- Models: creatures 5 of 5, items 66 of 66 (placeables 29 of 29, doors 7 of 7 as before),
  all there when the area was first shown. A creature dragged with the mouse moved.
- Spawn points of `NW_GiantEvil`: one added, dragged from 22.93, 37.23 to 22.32, 32.26, a
  second added and removed, the removal undone and redone; the encounter dragged by
  0.25, 3.44 and both points moved by the same.
- `nw_battdevour` copied as `nw_battdevour001`: the module's creature blueprints went from
  110 to 111, the copy was placed and showed its model; undo twice gave 110 again, redo
  twice 111.
- Saved, the module differs from the original in `area003.git` and the new
  `nw_battdevour001.utc` only.

The first run showed a fault that was then fixed: a new spawn point stood where the
encounter's outline had a corner, and the corner was taken instead of the cone. The drag of
a spawn point was therefore checked in the second (English) run only.

Not tried: a person's hand on the mouse; the saved module in the game, in OpenWinter's own
play, or in the original toolset; an area with hundreds of creatures (how long the models
take); kinds other than creature copied into the module (the code path is the same).

Known limits: a spawn point's facing is only a field (no handle in the view); a copied
blueprint is not added to a custom palette of the module.

## Stage 6: new areas, and areas made larger or smaller

Two buttons under the list of areas (`EditorScreen.Areas.cs`, the form is `EditorForm.cs`,
the changes are `Commands/AreaEdit.cs`).

**New area…** asks for a name, a file name (made from the name when left empty: lower case
letters, digits and the underscore, 16 at most, a three-digit number added when the name is
taken), a tileset (every `.set` the game and the module's hak files have, by the name the
tileset shows) and a width and height of 1 to 32 tiles. The area is added as its three
files, `.are`, `.git` and `.gic`, and as an entry of `Mod_Area_list` in `module.ifo`; all of
it is one undoable change. Its ground is one terrain all over: the tileset's default
terrain (for an indoor tileset that is usually solid wall, which shows black: rooms are
then painted with the ground brushes), or the first terrain plain tiles can be found for.
Its light and its kind of place (`Flags`, the sun and moon colours, fog, day and night) are
those of another area of the module with the same tileset where there is one, of an area of
the same kind (indoors or not) otherwise, and plain defaults with neither. The fields
written are those of the published ARE, GIT and GIC layouts; compared with an area the
original toolset made, the new files have the same labels with the same types.

**Resize area…** asks how many tiles to add at the west, east, south and north sides; a
number below zero takes tiles away. The tiles that stay are the same list entries as
before. New cells get tiles that join the ground at that side: each corner no tile touches
takes the terrain and level of the nearest corner that is known, and the cells are then
solved as a ground stroke is, first with the old ground held as it is and, should the
tileset have no tiles for that, with the old tiles at the seam free to change (the status
line says how many did). A new cell is lit as the nearest old cell. With tiles added at the
west or south every object of the area moves by as many tiles, so that it stands on the same
ground as before; the camera moves with it. Objects left outside a smaller area are kept
where they are and counted in the status line. Width, height, tile list and the moved
objects are one undoable change.

**How the view shows what is not saved.** The view builds an area from the module's
resources, and a new or resized area is not in the file yet. The stage therefore keeps a
small source of its own in front of the module's (`EditorStage.Unsaved.cs`), which the
screen fills with the area's `.are` and `.git` as they are now each time an area is shown.
After a change of size, an undo or a redo the area is built again with the camera kept; the
list of areas is read again so that it shows the new size.

### What was run

`tests/OpenWinter.Editor.Tests/AreaEditTests.cs` (8 tests; 92 in all pass): growing with
ground like what was there, joining a shore, objects moving with the ground, objects left
outside, sizes refused, names, a new area with undo, redo, save and reopen.

On copies of Honor Among Thieves CN with `--editor-areas`, through the screen's own forms,
once with the Chinese interface on the indoor `area003` (4 x 4, `tic01`, 122 objects) and
once with the English one on the outdoor `valleyof4corners` (12 x 18, `ttr01`, 75 objects):

- East +2 and north +1, then west +1 and south +1: 4 x 4 became 6 x 5 and 7 x 6, 12 x 18
  became 14 x 19 and 15 x 20; no old tile had to change; after the second every object was
  10 metres further east and north (the first creature from 82.87, 44.73 to 92.87, 54.73).
  Undo and redo gave the sizes and positions back and forth, and the view showed each.
- East +31 was refused in the form ("An area is at most 32 tiles along a side."); east -1
  made the area a tile narrower.
- A new area "新磨坊 Old Mill", file `old_mill`, 6 x 5, of the shown area's tileset: shown
  at once (grass with rocks and trees for `ttr01`, black wall for `tic01`), a waypoint
  added in it, then made 8 x 7 (the waypoint moved from 30, 25 to 40, 25). Three undos took
  the area out of the module and showed another; three redos brought it back.
- Saved, each module differs from the original in the resized area's `.are` and `.git`,
  `module.ifo`, and the three new `old_mill` files only.

Two faults the first run showed were fixed before the second: an area resized by a redo
while another was shown kept its old size in the list, and the status line was left at
"Building…" after an undo. A third, the same status line after the undo that takes a new
area out, was fixed after the second run and not run again.

Not tried: a person's hands on the forms; the saved module in the game, in OpenWinter's own
play, or in the original toolset; a tileset where the old tiles at the seam must change
(the unit test for a shore covers the code, no real area did); very large areas.

Known limits: an area cannot be deleted or copied; a new area has no map notes, scripts or
sound, which are fields to fill in afterwards; the new area is not made the module's start
area; objects outside a smaller area are not removed.

## Stage 7: scripts

A script of the module is opened from the list at the left (a heading *Scripts* under the
blueprints; the filter narrows it) or made with **New script…** under the list of areas. It
shows in place of the view (`EditorScreen.Scripts.cs`; the text and the commands are
`Commands/ScriptEdit.cs`); *Back to the area*, or choosing an area or an object, shows the
view again.

- **The text.** Line numbers, colours for keywords, types, strings, comments, numbers and
  the engine's functions and constants (read from the game's `nwscript.nss`). Typing two
  letters offers words: keywords, engine functions and constants, and names the file itself
  uses. Inside the brackets of an engine function's call the line under the text shows that
  function's parameters.
- **Check** (F7) compiles what is typed with the engine's own compiler
  (`OpenWinter.Game`'s `NssCompiler`) and stores nothing. What the compiler says is listed
  under the text; a click on it goes to the line, and to the other file when the fault is in
  an include. The compiler stops at the first fault, so there is one line at a time; its
  messages are the compiler's own English.
- **Store in module** (Ctrl+Enter) puts the source in the module as the `.nss` and its
  compiled form as the `.ncs`, and compiles anew every script of the module that includes
  the file, straight or through other includes (200 at most; beyond that it says so and
  leaves them). All of it is one undoable change. A file with neither `main()` nor
  `StartingConditional()` is a file of functions for others: it is stored without a compiled
  file. Source that does not compile is stored all the same, with the old compiled file left
  as it was, and the status line says so.
- **Text typed and not stored** is kept per script while the editor is open, counts as
  unsaved, and is stored when the module is saved (the save stops where a script's text
  cannot be written in the file's or the module's encoding).
- **New script…** asks for a file name (lower case letters, digits, underscore, 16 at most,
  not one a script already has) and a kind: run by an event (`void main()`), a
  conversation's condition (`int StartingConditional()`), or functions for other scripts.
- **Bytes.** A script file keeps its line ends (CR LF or LF) and its encoding: text is read
  in the encoding its bytes are valid as (the module's where they fit both Chinese code
  pages) and written back the same; characters a plain ASCII file did not have go in the
  module's encoding; where neither holds the text the store is refused. The compiler is
  given the bytes as the engine gives them, so a string in a script reaches the game as the
  bytes typed.

### What was run

`tests/OpenWinter.Editor.Tests/ScriptEditTests.cs` (8 tests): the compiler's message read
into file, line and message; includes found and followed through other includes, a circle
ending; line ends and encodings kept; names refused; a store that writes only what differs
and undoes as one; a new script saved and its store undone after the save.

On a copy of Honor Among Thieves CN with `--editor-scripts`, Chinese interface: of the
module's 1248 sources, 1241 compile, 5 are files of functions, and 2 do not compile
(`nw_c2_default2`, `pcu_commoner`: MISMATCHED TYPES; whether the original compiler takes
them was not looked into, and the editor leaves their compiled files alone). 246 compile to
the very bytes of the module's own `.ncs`; the others differ, as two compilers' output
does, and were not compared further. A script was opened, checked, a line broken and the
fault shown at its line, the hint and the words offered seen, a comment in Chinese stored,
undone and redone; two names refused; a file of functions and an event script that includes
it made; the include broken (the event script's check named the include's line, and the
click went there) and mended (the event script was compiled anew); text typed and not
stored kept through six undos and redos and stored by the save. The saved module differs
from the original in `at_1000gold.nss` and `.ncs` and the three new files only. The same
run with the English interface gave the same counts and the same saved difference.

Not tried: a person typing; the stored scripts running in the game, in OpenWinter's own
play or in the original toolset; a module with more than 200 scripts on one include.

Known limits: one fault per check; an include is read as the module holds it, not as
another script's unstored text has it; no button on an event field opens its script; a
script cannot be renamed or deleted here; no search and replace.

## After stage 7: areas copied and deleted, objects that follow the ground

**Copy area…** (under the list of areas) asks for a name and a file name and adds a second
area like the shown one as it is now, unsaved changes and all: its `.are`, `.git` and
`.gic`, with a new `Name`, `ResRef` and a `Tag` that is the file name, and an entry in
`Mod_Area_list`. The objects in it keep their tags.

**Delete area** takes the shown area out of the module: its three files and its entry in
`Mod_Area_list`, as one change that Undo takes back (changes to the area that were not
saved come back with it). The area the module starts in (`Mod_Entry_Area`) and the only
area of a module are refused. Nothing else is looked at: a door or a script that leads to
the area still names it.

**Objects follow the ground.** A ground stroke that raises or lowers ground moves the
objects standing on it up or down by as much, in the same undoable change
(`TileStroke.LiftObjects`). The height under an object is taken between the four corners of
its tile, so an object on a slope moves by part of a level; at the foot of a cliff that is
not quite what the tile's shape gives, and the height may want a touch by hand.

A fault of stage 6 was mended on the way: after the shown area was taken out of the module
(a delete, or the undo of a new area) the status line could stay at "Building…".

### What was run

`AreaEditTests.cs` (two more: a copy with its tiles and objects, saved; a delete undone,
redone, saved, undone after the save, and refused for the start area and the only area) and
`TileTests.cs` (one more: objects on, beside and away from a raised corner). 103 tests in
all pass.

On a copy of Honor Among Thieves CN with `--editor-areas`, Chinese interface: `area003`
(6 x 6 after the resizes, 122 objects) copied as `area003001` and shown; the copy deleted
and brought back by Undo with its 122 objects; the new area `old_mill` deleted; the delete
of the start area refused. Saved, the module differs from the original in `area003.are`,
`area003.git`, `module.ifo` and the three new `area003001` files only. With the English
interface on the outdoor `valleyof4corners` (75 objects) the same steps gave the same, and
the status line named the deleted area each time (the mended fault).

With `--editor-ground "raise@8,4;raise@8,5;raise@9,4"` on `valleyof4corners`: each stroke
changed 4 to 6 tiles and moved 2 objects with the ground; undone and redone the ground was
as before; saved, the module differs in that area's `.are` and `.git` only. The heights the
objects got were not compared by eye with the ground in the view.

## After stage 7: a script opened from its field, find and replace, a script deleted

**A script opened from the field that names it.** When the field chosen in the property
panel is a resource name and what it holds is the name of a script whose source is in the
module (an area's OnEnter, a door's OnOpen, a creature's heartbeat), an "Open script"
button shows beside Revert and Apply and opens that script in the script editor. It goes
by what the field holds now, not by what is typed and not yet applied. A script that is
only in the game's own files has no button: the editor changes the module's scripts only.

**Find and replace.** Ctrl+F in the script editor (or the Find button) shows a bar over
the text with what to find, how often it is found, and Next; Ctrl+H puts the caret in the
"Replace with" box. Every place found is marked in the text. F3 or Enter goes to the next
one, from the top again after the last; Esc or Close puts the bar away. Capitals and small
letters are told apart, and what is typed is looked for as it is (no patterns). Replace
changes the one selected and goes to the next; Replace all changes every one in one step
that the text box's own Ctrl+Z takes back. Nothing is stored in the module by replacing:
that is still "Store in module". Finding is in the script shown only, not across scripts.

**A script deleted.** "Delete script" in the script editor takes the source and the
compiled file out of the module as one change in the history; Undo brings both back, and
nothing is gone from the file until the module is saved. The status line says how many
other scripts include the deleted one, since they stop compiling without it. Fields,
conversations and other scripts that name it are left as they are: the editor does not
look for them, which is a limit.

Core: `ScriptEdit.Delete` (`src/OpenWinter.Editor/Commands/ScriptEdit.cs`), tested in
`ScriptEditTests`. Client: `EditorScreen.Scripts.cs` (find bar, delete),
`EditorScreen.Edit.cs` (`FieldScript`, `OpenFieldScript`).

### What was run

On a copy of Honor Among Thieves CN with `--editor-scripts`, Chinese interface: the find
bar found the one `OwTwice` and selected it at line 6; one replace and two replace-alls
(there and back) left the text as meant; a new script was deleted (source and compiled
file gone), brought back by Undo and deleted again by Redo; deleting the include said one
script includes it, and was undone; the area's OnEnter was set to the test script and
"Open script" opened it from the field. The saved copy differs from the original in the
test scripts, the one script the earlier steps change, and that area's `.are` only.
Not checked: by hand, and the keys themselves (the run calls what the keys call).

## Stage 8: conversations

The resource tree's conversations (`.dlg`) open in a conversation panel over the view, as
scripts do; a field labelled "Conversation" that names one of the module's conversations
gets an "Open conversation" button beside Revert and Apply.

**What is shown.** A tree of lines as the game walks them: what the creature may say
first, under each the player's answers, under each answer what the creature says next. The
first column is the text (in the interface's language when the line has it, else the first
language it has), the second who speaks (the Speaker tag, else "NPC", or "Player") and the
scripts on it. A line that is reached from a second spot is stored once and shown there as
a link, in another colour and without its own children; "Go to its place" goes from a link
to the spot where the line lives. Branches fold, and stay folded while the conversation is
open.

**Changing a line.** The strip under the tree has the chosen line's text, Speaker (for
what a creature says), "Shown when" (the condition script on the pointer that leads to
it, so a link has its own) and "Runs" (the script run when the line is said), each script
with an Open button that opens it in the script editor when its source is in the module.
Apply stores all of them as one change in the history. The text goes into the language
the line was shown in, and is asked about like any other text when the module's encoding
is not certain. A script name that is not a resource name is refused. The chosen line's
other fields (sound, animation, quest, delay) are in the property panel, as for any
struct.

**Changing the shape.** "Add line" (Insert) puts a new line under the chosen one, of the
other speaker, or a new first line when nothing is chosen. "Delete line" (Delete) takes
out the chosen spot. "Move up" and "Move down" (Alt+Up, Alt+Down) change its order among
its siblings, which is the order the game tries conditions in. "Mark for a link", then
"Link marked here" on a line of the other speaker, makes the marked line reachable from
there as well.

Deleting follows what the file means, not only what is shown: a line that is still
reached from somewhere else stays, and the first of its links becomes its place (with
its children showing there); lines that nothing reaches any more are taken out of the
file and the rest renumbered, with every pointer following. Lines that nothing reached
when the conversation was opened are left alone. Every one of these is one change in the
history and undoes whole.

**New and deleted conversations.** "New conversation" asks for a name (a resource name,
not taken) and adds an empty conversation; "Delete conversation" takes it out of the
module. Both undo. Fields that name a deleted conversation are left as they are.

**Limits.** No conversation-wide fields in the panel other than through the property
panel (end scripts, word count, zoom). No drag and drop, no tokens preview, no sound
playing. Text is edited in one language at a time. A line's Quest is typed by hand.
(Search, copied branches and the journal came in stage 9.)

Core: `DialogEdit`, `SwapFieldsCommand` (`src/OpenWinter.Editor/Commands/DialogEdit.cs`),
tested in `DialogEditTests`. Client: `EditorScreen.Dialogs.cs`; `FieldDialog` in
`EditorScreen.Edit.cs`. The format is the public BioWare conversation document's
(`EntryList`, `ReplyList`, `StartingList`; pointers with `Index`, `Active`, `IsChild`).

### What was run

On a copy of Honor Among Thieves CN with `--editor-dialogs`, Chinese interface: all 157
conversations of the module open (8877 rows in all, the largest 886, 0.7 s for all of
them) and the game's own reader finds every pointer of each in range; a line of the
largest was changed and undone. A new conversation got five lines, a condition, a script
and a link back to its first line, and the game's reader took it (1 start, 2 entries, 3
replies, 1 link); a bad file name and a bad script name were refused; a line was moved up
and back; deleting an answer with two lines and a link under it took three lines out and
Undo brought them back; the conversation was deleted and brought back. The saved copy
differs from the original in the one new `.dlg` only.
Not checked: by hand, the keys themselves (the run calls what the keys call), the saved
conversation in the original toolset, and talking it through in the game.

## Stage 9: search and copied branches in conversations, the journal, scripts searched and renamed

**Finding a line.** The conversation panel has a find row: what is typed is looked for in
every line's text, Speaker and scripts (the condition and the one it runs), without regard
to case; the count of lines that have it stands beside the box. "Find next" (F3, or Enter
in the box) and "Find previous" (Shift+F3) go from the chosen line through the tree in
the order shown and around its end; Ctrl+F puts the caret in the box. A line that is only
shown as a link is skipped: the search stops at the spot where the line lives. Folded
branches open as needed.

**Copying a branch.** "Copy branch" (Ctrl+C in the tree) remembers the chosen line with
every line placed under it; "Paste branch" (Ctrl+V) puts the copy under the chosen line as
new lines, or at the start when nothing is chosen. A creature's line goes under an answer
or at the start, an answer under a creature's line; the other way round is refused and
says why. Links between lines of the branch are kept and point at the copies; links to
lines outside the branch are left out of the copy, and the status line says how many. The
copy is kept while the editor is open, so it can be pasted into another conversation of
the module. A paste is one change in the history.

**The journal.** "Journal…" under the list of areas (or `module.jrl` in the resource
tree) shows the module's quests over the view: a tree of quests, under each the entries
the player's journal shows as the quest goes on. The strip below changes the chosen row:
a quest's name, tag (what `AddJournalQuestEntry` and a conversation line's Quest call it
by), priority (Highest to Lowest) and XP; an entry's text, its number (what the quest is
set to, to show this entry) and whether it ends the quest. Apply (Ctrl+Enter in the text,
Enter in a box) stores them as one change. Two quests with one tag, two entries of a
quest with one number, an empty tag and a number that is none are refused. "Add quest",
"Add entry" (Insert), "Delete" (Delete; a quest goes with its entries) and "Move up" /
"Move down" (Alt+Up, Alt+Down) change the shape; every one undoes. A module that has no
`module.jrl` gets one with its first quest, and Undo takes the file out again. A new
quest's tag is `quest`, `quest2`, … until changed; a new entry's number is one more than
the quest's highest. Text is asked about like any other text when the module's encoding
is not certain. A quest's other fields (Comment, Picture) are in the property panel.

**Searching all scripts.** "In all scripts" in the script editor's find bar lists every
line of the module's scripts that has the text (up to 500 lines, and it says so when
there are more) where the compiler's findings are listed; a click goes to the script and
line. Text typed and not stored in the open script is searched as typed.

**Renaming a script.** "Rename…" in the script editor asks for a new file name (a
resource name, not taken). The source and the compiled script move to it; script fields
of the module's other resources that name it (events, a conversation's conditions and
actions and end scripts) are changed, and so are the `#include` lines of the other
scripts. Only resources whose bytes have the name are opened to look. Scripts that
include the renamed one are not compiled again: their compiled form does not hold the
name. A name a script builds as text (for `ExecuteScript`) cannot be found this way; "In
all scripts" shows where the old name still stands. The whole rename is one change in the
history.

**Limits.** Conversations: no drag and drop, no tokens preview, no sound playing; the
copy does not go to the system clipboard or to another module. Journal: one language at
a time. Search in all scripts has no replace. (A line's quest chosen from the journal,
and conversation lines following a changed tag, came right after: next section.)

Core: `DialogEdit.Copy` / `Paste`, `JournalEdit`, `ScriptEdit.Find` / `Rename`
(`src/OpenWinter.Editor/Commands`), tested in `DialogEditTests`, `JournalEditTests`,
`ScriptEditTests`. Client: `EditorScreen.Dialogs.cs`, `EditorScreen.Journal.cs`,
`EditorScreen.Scripts.cs`. The journal's format is the public BioWare journal document's
(`Categories` with `Name`, `Tag`, `Priority`, `XP`, `EntryList` of `ID`, `Text`, `End`).

### What was run

On a copy of Honor Among Thieves CN with `--editor-dialogs --editor-journal
--editor-rename --editor-save`, Chinese interface. In the test conversation a word was
found forwards and backwards and one that is not there was reported as such; a branch of
three lines with a link out of it was copied (the link reported as left out), refused
under an answer, pasted under the first line (9 rows, the game's reader took it: 3
entries, 5 replies, every pointer in range), undone and redone. The module's journal
opened with 46 quests and 326 entries; a quest with a tag, priority and XP and two
entries was added; "ten" as a number, a number already taken and "x" as XP were refused;
an entry was moved and put back; the quest was deleted with its entries and brought
back. "GetFirstPC" was found on 47 lines of 20 scripts in 22 ms and a finding opened its
script; `at_1000gold` was renamed to `ow_renamed` in 145 ms, 4 fields in 3 conversations
following, undone and done again. The saved copy differs from the original in exactly
these: `ow_dlg_test.dlg` new, the script's two files under the new name, `module.jrl`,
and the three conversations that named the script.
Not checked: by hand, the keys themselves (the run calls what the keys call), a module
with no journal in the client (the core's test covers the new file), `#include` lines
following a rename in a real module (the core's test covers it; this script is included
nowhere), the saved files in the original toolset, and the quest showing in the game's
journal.

## After stage 9: a line's quest from the journal, the conversation as a whole, tags that are followed

**A line's quest.** Under a line's boxes the conversation panel has two lists: "Journal"
with the module's quests (name and tag; "(none)" first) and "Entry" with the chosen
quest's entries (number, the start of the text, and whether it ends the quest). Apply
writes the line's `Quest` and `QuestEntry` with the rest of the strip, as one change. A
tag or a number the journal does not have stays in its list, marked "(not in the
journal)", so applying something else does not lose it unseen. The tree's second column
shows "journal *tag* *number*" on such a line. The lists are read from the journal as it
stands, unsaved changes included.

**The conversation as a whole.** While the row "start of the conversation" is chosen (no
line), the strip shows the conversation's own boxes instead: "When it ends"
(`EndConversation`) and "When it is broken off" (`EndConverAbort`), each with an Open
button, and "No zoom" (`PreventZoomIn`). Apply stores them as one change; a name that is
not a script name is refused. The other fields of the root are in the property panel.

**A quest's tag changed.** When Apply in the journal changes a quest's tag, every
conversation line of the module whose Quest is the old tag (capitals and small letters
alike) gets the new one in the same change, so one Undo takes all of it back; the status
line says how many lines in how many conversations. Only conversations whose bytes have
the old tag are opened to look. Scripts are not changed: a tag there is text like any
other, and "In all scripts" finds it.

**Small.** A quest that Undo brings back is chosen again in the journal.

**Limits.** A changed entry number is not followed in conversations or scripts. (The list
of the lines and scripts that use a quest came in stage 10.)

Core: `JournalEdit.Retag` (tested in `ScriptEditTests`, which has the module helper).
Client: `EditorScreen.Dialogs.cs` (`FillQuests`, `ApplyWhole`), `EditorScreen.Journal.cs`.

### What was run

On a copy of Honor Among Thieves CN with `--editor-dialogs --editor-journal
--editor-save`, Chinese interface: for the first line of the test conversation the lists
offered the 47 quests and the two entries of the new quest, and the choice was written
(the row shows "journal ow_quest_test 20"); a bad end script was refused, an end script
and "No zoom" were stored, undone and redone; the new quest's tag was changed and the
line followed (1 line in 1 conversation), back with Undo; the tag of the module's first
quest was changed (3 lines in 2 conversations followed) and undone; the quest brought
back by Undo was chosen again. The saved copy differs from the original in the new
`ow_dlg_test.dlg` and `module.jrl` only.
Not checked: by hand; the lists clicked with the mouse (the run sets them as a click
does); the journal moving on in the game when the line is said.

## Stage 10: where a quest is used, a line as the game shows it, a store's goods

**Where a quest is used.** In the journal, "Where used" lists under the tree every place
of the module that calls the chosen quest: the conversation lines whose `Quest` is its tag
(file, entry number, who speaks, the start of the text) and the script lines that have the
tag in double quotes (file, line number, the line), capitals and small letters alike.
Conversations come first, by name, then scripts. A click on a row goes there: the
conversation opens with the line chosen, or the script opens at the line. Script text that
is typed and not stored yet counts as typed. Only files whose bytes have the tag are
read. The list shows at most 500 places and says so when there are more; it empties when
another quest is chosen.

**A line as the game shows it.** Under the text box of a conversation line, a row "In the
game" appears as soon as the text has a `<…>` token. It shows the text with the game's
tokens put in for a made-up player character (Aldric Vane, or Mira Vane with "As a woman"
ticked; a human fighter of level 5), using the game's own token code
(`TextTokens.Replace`), and `<StartAction>` and the like in the style the game's
conversation panel gives them. It follows the typing. `<CUSTOM…>` tokens are set by
scripts while the game runs, so they show as written. Tokens the game does not know stay
as written too, and a line under the preview names them, so a misspelled token is seen
before the game shows it. `<cRGB>` colour tokens and a `<` with blanks after it ("3 < 4")
are not taken for tokens. The preview changes nothing in the module. The token words are
the English ones whatever the interface language, as the made-up character is.

**A store's goods.** "Store goods…" under the list of areas is on while the property
panel shows a store: a store chosen in an area, or a store blueprint (`.utm`) chosen in
the list of resources. It puts a panel over the view:

- a tree of the store's pages (Armor, Miscellaneous, Potions and scrolls, Rings and
  amulets, Weapons: `StoreList` structs 0 to 4, as the game reads them) with the items of
  each: name, blueprint name, and "never runs out" for `Infinite`. A page the file does
  not have shows empty. Choosing an item shows its fields in the property panel, where
  they are changed as everywhere; choosing a page shows the store's.
- "Add goods…" (Insert): a form takes the name of an item blueprint, of the module or of
  the game, and says the item's name and the page it will go on, or that there is none
  of this name. The page is "By the item's kind" (the page the game itself shows the
  item on: `baseitems.2da`, column `StorePanel`) or one chosen from the list. A store
  placed in an area gets the item whole, as the blueprint's fields (without `Comment` and
  `PaletteID`); a store blueprint gets the blueprint's name (`InventoryRes`). Which of
  the two a store holds is seen from the goods it has, and said in the head line. The
  item goes to the end of its page with the next place in the page's grid
  (`Repos_PosX`, `Repos_Posy`, ten to a row); a page the store lacks is made.
- "Remove" (Delete) takes the chosen item out; "Never runs out" sets or clears its mark.
- below, the store's numbers: "Sells at %" (`MarkUp`), "Buys at %" (`MarkDown`), "Gold"
  (`StoreGold`), "Pays at most" (`MaxBuyPrice`), "Identifies for" (`IdentifyPrice`),
  "Stolen at %" (`BM_MarkDown`) and "Black market". Apply, or Enter in a box, stores what
  differs as one change. -1 is allowed where the game takes it (no limit, never runs
  out, does not identify); anything that is no whole number, or less than -1, is refused.
  An empty box leaves a number the store does not have out of the file.

Every change is one step for Undo. The panel goes away when another object or resource is
chosen, and when Undo takes the store itself away.

**Limits.** (A new store blueprint came with stage 13. Picking the item from a list, and the kinds a store buys, came with stage 11;
putting items in order and on another page with stage 12.)

Core: `StoreEdit`, `JournalEdit.Uses`, `DialogEdit.TokensLeft` (tests: `StoreEditTests`,
`ScriptEditTests`). Client: `EditorScreen.Stores.cs`, `EditorScreen.DialogPreview.cs`,
`EditorScreen.Journal.cs` (`ShowQuestUses`).

### What was run

Unit tests of the editor core for stores, tokens, scripts, conversations and the journal:
28 passed.

On a copy of Honor Among Thieves CN with `--editor-store --editor-save`, English and
Chinese interface: the first quest (Calabar) is used by 3 conversation lines and on 6
script lines, and the first row went to its line in `dariush.dlg`. The test line showed
as "Well met, Aldric. [He bows.] A human fighter such as him is welcome, sir.", with "her"
and "madam" as a woman, `<CUSTOM1001>` as written and `<NoSuchToken>` named as unknown; a
line without tokens shows no preview, and nothing was changed in the module. The store
StoreZerga of the first area opened with 74 items on five pages (whole items); a name
that is no blueprint was refused; `nw_wswls001` (Longsword) went to Weapons as item 25;
"never runs out" was set on it; a price "x" was refused; 175 and no black market were
stored; the item was removed; four Undos gave the store as it was (no unsaved changes)
and three Redos the changed one, which was saved. The saved copy differs from the
original in `hoppinghobgobinn.git` only;
opened again, the store has 75 items, sells at 175 and is no black market.
Not checked: by hand; a store blueprint (`.utm`), which neither test module has (the
blueprint way is covered by the unit tests only); the changed store opened in the game.

## Stage 11: blueprints picked from a list, the kinds a store buys, an encounter's creatures

**A blueprint picked from a list.** Where a form takes the name of a blueprint ("Add
goods…" of a store, "Add creature…" of an encounter) a list under the box shows the
blueprints of that kind whose name or resource name has what is typed: the module's
first (marked "module"), then the game's by the name they show, then those the game's
palette leaves out. A click puts the blueprint's resource name into the box; the name can
still be typed whole. The list shows 80 at most and says when there are more.

**The kinds of item a store buys.** The store panel has "Will not buy (n)…" and "Will
only buy (n)…". Each opens a list of the kinds of item (`baseitems.2da`, by name) to
tick. Apply stores the ticked kinds in `WillNotBuy` or `WillOnlyBuy` (entries of struct
0x17E4 with `BaseItem`) as one change: entries that stay are not touched, others are
taken out, new ones go to the end. Kinds the file names that the game's table does not
are kept. With nothing ticked in "Will only buy" the store buys every kind.

**An encounter's creatures.** "Encounter…" under the list of areas is live when the
property panel shows an encounter: one chosen in an area, or an encounter blueprint
(`.ute`). It puts a panel over the view:

- the creatures the encounter makes its spawns from (`CreatureList`): name and blueprint
  name, challenge rating (`CR`), and "one only" for `SingleSpawn`. A creature whose
  blueprint neither the module nor the game has is shown in the warning colour. Choosing
  a row shows the entry's fields in the property panel.
- "Add creature…" (Insert): a form takes a creature blueprint, typed or picked from the
  list, says its name and challenge rating, and has "One only". The entry gets the
  blueprint's `ChallengeRating` and `Appearance_Type` as `CR` and `Appearance`.
- "Remove" (Delete); "One only" sets or clears the chosen creature's mark.
- below: Difficulty (`DifficultyIndex`: very easy to impossible), Fewest
  (`RecCreatures`), Most (`MaxCreatures`), Respawns (-1: always), "Resets after (s)"
  (`ResetTime`), and Active, Resets, "Players only" and "Keeps filled" (`SpawnOption` 0;
  unticked is 1, once each time it is set off). Apply, or Enter in a box, stores what
  differs as one change. Refused: fewer than one creature, a most below the fewest,
  respawns below -1, a negative time, anything that is no whole number.

Every change is one step for Undo. The panel goes away when another object or resource is
chosen, and when Undo takes the encounter itself away. The outline and the spawn points
of a placed encounter are changed in the view as before.

**Limits.** The faction and the scripts of an encounter stay in the property panel. (A
new encounter blueprint came with stage 13. Putting the creatures in order, and another challenge
rating for an entry, came with stage 12.)

Core: `EncounterEdit`, `StoreEdit.SetBuying` (tests: `EncounterEditTests`,
`StoreEditTests`). Client: `EditorScreen.Encounters.cs`, `EditorScreen.Pick.cs`,
`EditorScreen.Stores.cs` (`ChooseBuying`).

### What was run

Unit tests of the editor core for stores and encounters (`StoreEditTests`,
`EncounterEditTests`): 11 passed.

On copies of Honor Among Thieves CN (English and Chinese interface) and of Doom of
Icewind Dale (English) with `--editor-store`: in the store, "wswdg" typed into "Add
goods…" left the daggers in the list, a click on `nw_wswdg001` put it into the box, and
the dagger went to Weapons; Undo gave the goods as before. "Will not buy…" with two
kinds ticked stored base items 20 and 22; opened again with one unticked it stored 20
alone; two Undos took the list out of the file again, one Redo brought both back. An
encounter was found in each module (`NW_AniAmbWild` with a boar; `AbominableYetiBremen`
with a yeti marked "one only"): a name that is no blueprint was refused; "goblin" typed
and `nw_goblina` clicked added the goblin at challenge 0.25; "One only" marked it; fewest
0 and a most of "x" were refused; fewest 2, most 5, hard, once per setting off were
stored as one change; the goblin was removed; four Undos gave the encounter as it was
and three Redos the changed one. The English copies were saved: they differ from the
originals in the two area files with the store and the encounter only
(`hoppinghobgobinn.git` and `valleyof4corners.git`; `di_brynnogate.git` and
`di_bremen.git`).
Not checked: by hand; the saved copies opened again or in the game; an encounter
blueprint (`.ute`) or a store blueprint opened from the list of resources ("Will only
buy" and the blueprint way are covered by the unit tests and the shared code only).

## Stage 12: the order of an encounter's creatures and of a store's goods

**An encounter's creatures.** The encounter panel has three more buttons for the chosen
creature:

- "Move up" and "Move down" put it one place earlier or later in `CreatureList`. Each is
  one step for Undo; the choice stays on the creature moved.
- "Challenge…" opens a form with the entry's challenge rating (`CR`) and says what the
  creature's blueprint has. A number that is not negative is taken (0.5, 3); anything
  else is refused. The blueprint itself is not changed.

**A store's goods.** The store panel has three more buttons for the chosen item:

- "Move up" and "Move down" put it one place earlier or later on its page. The two items
  change places in the page's `ItemList` and take each other's `Repos_PosX` and
  `Repos_Posy`, so the place the game shows them in follows the list.
- "To page…" opens a form with the other pages (armor, miscellaneous, potions and
  scrolls, rings and amulets, weapons). The item is taken off its page and put at the end
  of the page chosen, with the place after that page's last item; a page the store does
  not have yet is made. One step for Undo.

**Limits.** No dragging with the mouse. An item put on another page does not get the
places of the items left behind closed up. Several items are not moved at once.

Core: `EncounterEdit.Move`, `EncounterEdit.SetCr`, `StoreEdit.Move`,
`StoreEdit.MoveToPage` (tests: `EncounterEditTests`, `StoreEditTests`). Client:
`EditorScreen.Encounters.cs` (`MoveFoe`, `ChangeFoeCr`), `EditorScreen.Stores.cs`
(`MoveGoods`, `MoveGoodsToPage`).

### What was run

- Unit tests `EncounterEditTests` and `StoreEditTests`: 13 passed.
- A copy of Honor Among Thieves, Chinese interface, `--editor-store --editor-save`: the
  first item of a store's page moved down; then moved to another page (form, status
  line); two undos gave the goods as before. The encounter's last creature (the goblin
  just added) moved up; challenge rating -1 refused, 2.5 taken and shown; two undos gave
  the list as before; redone and saved. The saved copy differs from the original in
  `hoppinghobgobinn.git` and `valleyof4corners.git` only.
- `--toolset --toolset-capture`: the window is titled "OpenWinter 模组编辑器" and shows
  the modules to choose from with Edit and Quit.
- Not checked: by hand with the mouse; the saved copy opened again or played; "Move up"
  and "Move down" on a store blueprint (`.utm`) from the resource list; `--toolset` with
  a module's path, and coming back to the modules after closing the editor;
  `OpenWinter-Editor.cmd` beside an exported `OpenWinter.exe` (no export was made).

## The editor on its own, outside the game

`OpenWinter.exe -- --toolset` starts the editor without the game's main menu: the window
is titled "OpenWinter module editor" and shows the modules to choose from (the same list
as the main menu's "Module editor"), with Edit and Quit. `--toolset <module>` (a path, or
a name in the user's modules folder) opens that module at once. Closing the editor comes
back to the modules; Quit ends the program.

`build/release/OpenWinter-Editor.cmd` does this for the packaged game: `build/package.py`
copies it beside `OpenWinter.exe`. Double-click it, or drop a `.mod` on it. From the
source tree: `tools/godot.sh -- --toolset`.

It is the same program as the game, started another way: it needs the same Neverwinter
Nights installation and reads the same settings. The main menu's "Module editor" entry
stays.

Since stage 13 the list of modules has "Open a file…" beside Quit: the system's own
file dialog, for a `.mod` anywhere on the disk.

## Stage 13: a store and an encounter made from nothing

Under the list of areas, "New store…" and "New encounter…" open a form with the file
name (letters without accents, digits and the underscore, 16 at most; refused when the
module has a blueprint of the kind under that name) and the name shown (the file name
when left empty). The blueprint is added to the module as one step for Undo, shown in the
property panel, and its panel opens, so goods or creatures can be added at once. It is
placed in an area with the blueprint palette, under the module's blueprints.

- A new store (`.utm`): the five pages, empty; sells at the price marked (`MarkUp` 100),
  buys at half (`MarkDown` 50; 25 as a black market); no limit to its gold or to what it
  pays (-1); identifying costs 100.
- A new encounter (`.ute`): hostile (`Faction` 1), normal difficulty, two to four
  creatures, active, player characters only, resets after 60 seconds, once each time it
  is set off (`SpawnOption` 1); no creatures yet.

The tag is the file name. The name is written in the language of the module's first
area's name and in the module's text encoding.

**Limits.** No copy of a store or an encounter under another name from here (the
blueprint palette's "Copy to module" copies the game's). A blueprint is deleted with
Undo only; there is no "Delete blueprint" yet. Other kinds (creature, item, placeable,
door) are still made by copying one of the game's.

Core: `BlueprintNew` (test in `ScriptEditTests`). Client:
`EditorScreen.NewBlueprints.cs`; `ShowEditorChooser` in `Main.Editor.cs`.

### What was run

- Unit tests `EncounterEditTests`, `StoreEditTests`, `ScriptEditTests`: 27 passed (the
  new one saves a module with a new store and a new encounter and reads them back).
- A copy of Honor Among Thieves, Chinese interface, `--editor-store --editor-save`: a
  file name with a space refused for both; `n13_shop` and `n13_wolves` added, their
  panels opened (0 goods, numbers 100, 50, -1, -1, 100, 25; 0 creatures, 2 to 4, normal).
  The saved copy has `n13_shop.utm` and `n13_wolves.ute` more than the original and
  differs besides in the two `.git` the run changes.
- Not checked: by hand; the new blueprints placed in an area or opened by another
  program or the game; "Open a file…" (it builds; the system dialog was not driven).

## Stage 14: test play from the editor

"Test play" in the top bar, beside Save, plays the module in the game: the editor closes,
the game starts on the module's file as a new game does (choose a character, then the
module's start), and leaving the game ("Main menu" on the character screen, or the game
menu's way out) opens the editor on the module again instead of the main menu. Started
with `--toolset`, it comes back to the editor of the program on its own.

The game reads the saved file, and the editor does not stay in memory while the game
runs. With changes not saved, or a script being typed, "Test play" asks first: "Save and
play" saves and then starts; Cancel stays. A save that fails starts nothing. One of the
game's own modules, opened to look at only, plays as it is.

**Limits.** The editor comes back on the module, not on the area, the object or the panel
that was shown, and the Undo history is gone (the changes were saved). The play starts at
the module's start, not in the area shown. The module's missing hak or tlk files are not
warned of as the main menu's New Game does. Saved games made while test playing are kept
like any other.

Client: `EditorScreen.Save.cs` (`TestPlay`), `Main.Editor.cs` (`PlayFromEditor`,
`TakeEditorPlay`, `BackToEditor`), two lines in `Main.cs`.

### What was run

- A copy of Honor Among Thieves, Chinese interface, `--editor copy.mod --editor-play dir`:
  Test play pressed in the editor; 40 seconds later the game was on the module's
  character screen with its own server running; leaving it opened the editor on the same
  file again (`play_1_game.png`, `play_2_back.png`).
- Not checked: by hand; "Save and play" with changes not saved; playing past the
  character screen and leaving from the game menu; with `--toolset`.

## Stage 15: a creature's sheet and an item's sheet

"Sheet…" (called "Creature / item…" until stage 16) under the list of areas is live when the property panel shows a
creature or an item whole: one chosen in an area, or a blueprint of the module (`.utc`,
`.uti`). It puts a sheet over the view. The property panel stays, and still changes any
field.

**Boxes.** The fields changed most have a box each; "Apply" at the top, or Enter in a
box, stores every box that differs as one change for Undo. A number that does not fit its
field is refused with the box's name. A field the file leaves out shows as 0 or empty and
is made when something is typed.

- Creature: first and last name, tag, race, sex, appearance, faction number,
  conversation, the six ability scores, hit points (rolled, most, now), natural armour,
  the three save bonuses, good and lawful (0 to 100), challenge rating, and ticks for
  plot, immortal, body stays, can be disarmed, leaves a body to loot.
- Item: name, tag, kind (`BaseItem`), stack, charges, cost, added cost, and ticks for
  identified, plot, stolen, cursed.

Race, sex, appearance and kind are buttons that show the row's name from the game's table
(`racialtypes`, `gender`, `appearance`, `baseitems`); a press opens a list to narrow by
typing and choose from. A name typed over a name that came from the talk table takes its
place (the talk-table number is cleared); it is written in the language of the module's
other names.

**A creature's classes, feats and skills** are listed under the boxes.

- "Add class…": a class of `classes.2da` the creature has none of, and its level (1 to
  60). "Level…" changes the chosen class's level. "Remove" takes a class away, but not
  the last one.
- "Add feat…": a feat of `feat.2da`, found by typing part of its name. "Remove" takes
  the chosen feat away.
- "Skill ranks…": a skill of `skills.2da` and its ranks (0 to 255). Skills with ranks are
  listed; "Remove" on one sets it to 0. A skill list shorter than the table gets entries
  of no ranks up to the skill.

**An item's properties** (`PropertiesList`) are listed with what they are, what of, and
how much, as `itempropdef.2da` and the tables it names put it. "Add property…" (Insert)
asks for the property, then, where the property has them, what it is of (its subtype
table), how much (its cost table) and with what (its parameter table; a subtype that names
a parameter table of its own gets that one). The line under the lists says what will be
added. The entry is written as the game's own items have it: `PropertyName`, `Subtype`,
`CostTable`, `CostValue`, `Param1` (255 for none), `Param1Value`, `ChanceAppear` 100. The
same property twice is refused. "Remove" (Delete) takes the chosen property away.

**Limits.** Nothing is reckoned: adding a class does not change hit points, saves, feats
or the challenge rating, and a property does not change the item's cost. Any property can
be put on any kind of item (`itemprops.2da` is not asked), and a property is changed by
removing it and adding another. A creature's equipment and what it carries, its spells,
special abilities, scripts and its look piece by piece stay in the property panel. An
item a creature or a container holds is not opened as a sheet; its blueprint is. Not for
placeables or doors. The faction is a number. No new creature or item blueprint from
here; "Copy to module" of the blueprint palette makes one from the game's.

Core: `SheetEdit`, `CreatureEdit`, `ItemEdit` in `SheetEdit.cs` (tests: `SheetEditTests`).
Client: `EditorScreen.Sheets.cs`.

### What was run

- `SheetEditTests`: 4 passed.
- A copy of Honor Among Thieves, Chinese interface, `--editor-sheet --editor-save`
  (`Main.EditorSheet.cs`). The creature blueprint `acolyte.utc`: Strength 300 refused;
  four boxes changed in one step; fighter 3 added; cleric set to level 9; a feat the
  creature has refused, another added; a skill given 7 ranks, then removed; all six
  changes undone (the sheet the same as at first) and redone. The item blueprint
  `aarcl008.uti`: name and added cost changed; an enhancement bonus and an ability bonus
  (Dexterity) added; a property with nothing chosen in the second list refused; one
  removed; all four undone and redone. A property the editor adds has the same seven
  fields, of the same types, as one the file had. Saved: against the original only
  `acolyte.utc` and `aarcl008.uti` differ.
- Not checked: by hand; the saved creature and item in the game; a creature or item placed
  in an area (only blueprints were opened); a property with a parameter; a module with
  hak tables. After the run "how much" was made to start on the table's second row
  instead of "random" (row 0), and that was built but not run again.

## Stage 16: a door's sheet, a placeable's sheet, and the module's factions

**Doors and placeables.** "Sheet…" now also takes a door or a placeable: one chosen in an
area, or a blueprint of the module (`.utd`, `.utp`). The sheet has boxes only, no list
below them: name, tag, appearance (a door has two: the one its tileset gives, of
`doortypes.2da`, and the free-standing kind, of `genericdoors.2da`), faction,
conversation, hit points, hardness, the three saves, the key's tag, the DCs to unlock and
to lock, the trap (of `traps.2da`) with its DCs to find and to disarm, and ticks for plot,
locked, can be locked, needs its key, uses up the key, trapped, trap can be found, can be
disarmed, fires once. A door also has where it leads (a tag, and 0 nowhere / 1 a door /
2 a waypoint); a placeable has static, usable and holds items. "Apply" stores the boxes
that differ as one change, as for a creature.

Not in the sheet: a placeable's inventory, the scripts (the property panel has them),
the portrait, and the description.

**Factions.** "Factions…" beside it shows the module's `repute.fac` in place of the area
as a table. Each row is a faction; each column is the faction it looks at; the cell is how
the row's faction feels about the column's, 0 hostile to 100 friendly (red at 10 or
below, green at 90 or above). "—" is a feeling the file leaves out; original modules
leave out what the player's faction feels.

- "Set feeling…" (Enter, or a double click) asks for the chosen cell's number. A cell the
  file left out is written when set.
- "Add faction…" (Insert) asks for a name and the faction it is made from. The new
  faction is put after the others. It feels about each faction, and each about it, as the
  one it is made from does (50 where the file does not say, or when made from none), and
  100 about itself. A file that leaves out the player's feelings keeps leaving them out.
- "Rename…" (F2) renames the chosen row's faction. A name another faction has is refused.
- "Remove" (Delete) takes the last faction away, with every feeling it is part of. Only
  the last can go and never one of the first five: creatures, doors and placeables name
  their faction by its place in the list, so taking one from the middle would move
  everyone after it into another faction. It is refused while any creature, door,
  placeable or encounter of the module (blueprints and the ones set in areas) is of that
  faction.

Every change is one step for Undo. The button is dead when the module has no
`repute.fac`; the editor does not make one.

Code: `FixtureEdit` in `src/OpenWinter.Editor/Commands/SheetEdit.cs`,
`src/OpenWinter.Editor/Commands/FactionEdit.cs`, `client/Editor/EditorScreen.Factions.cs`;
tests in `tests/OpenWinter.Editor.Tests/FactionEditTests.cs`.

### What was run

- A copy of Honor Among Thieves, Chinese interface, `--editor-factions --editor-save`.
- Door `door_fancy.utd` and placeable `acidfog.utp`: an unlock DC of 300 is refused with
  the box's name; name, unlock DC and four more boxes are applied as one change (6
  fields), taken back (same as before: True) and done again.
- Factions (14 in the file): the cell Commoner about Merchant set to 5, then refused when
  set to 5 again; "狼群" added made from Hostile (number 14, feeling as Hostile does,
  Hostile 100 about it), a second "狼群" refused, renamed "灰狼群", removed; "守夜人"
  added made from Defender. The 5 changes taken back (same as before: True) and done
  again (same: True); saved.
- The saved copy differs from the original in `acidfog.utp`, `door_fancy.utd` and
  `repute.fac` only. `FactionEditTests` (3) and `SheetEditTests` (4) pass.
- Screenshots `fixture_*.png`, `factions_*.png`.
- Not checked: by hand; doors and placeables set in an area; a module without
  `repute.fac`; removing a faction some creature is of; the saved factions in the game.

## Stage 17: what a creature wears and carries, and what a placeable holds

A creature's sheet has two more parts in the list under its skills, and a placeable's
sheet now has a list too.

- **Worn**: one row a slot, with the item's name, its blueprint and the slot. "Wear…"
  asks for an item blueprint (type part of its name or click one in the list, of the
  module and of the game) and one of the 18 slots; what the slot held is replaced, as one
  step for Undo.
- **Carried** (a creature) and **Contents** (a placeable): "Add item…" asks for an item
  blueprint and puts it after the others. For a creature a tick says whether the item is
  left behind when the creature dies; "Left at death" switches that for the chosen row.
- "Remove" (Delete) takes the chosen worn, carried or held item away.

A blueprint names each item by its blueprint (`EquippedRes`, `InventoryRes`); a creature
or placeable set in an area holds each item whole, so there the item blueprint's own
fields are copied in, as a placed store's goods are.

Not done: the editor does not check that an item fits the slot or that the creature can
use it; it does not tick "Holds items" on a placeable that is given items (the box is on
the same sheet); a held item's own fields are changed in the property panel; items inside
items (bags).

Code: `HoldEdit` in `src/OpenWinter.Editor/Commands/SheetEdit.cs`; the rows and forms in
`client/Editor/EditorScreen.Sheets.cs`; tests in `SheetEditTests`.

### What was run

- A copy of Honor Among Thieves, Chinese interface, `--editor-hold --editor-save`.
- Creature `acolyte.utc`: a blueprint the game has not is refused; a longsword is put in
  the right hand, a dagger takes its place, clothes replace the robe on the body; a
  potion and a gem are carried; the gem's "left at death" is switched off and the gem
  removed; the clothes are taken off. The 8 changes taken back (same as before: True)
  and done again (same: True).
- Placeable `acidfog.utp`: a gem and a longsword put in; "Wear…" gives no form; the 2
  changes taken back (True) and done again (True); saved.
- The saved copy differs from the original in `acidfog.utp` and `acolyte.utc` only.
  `SheetEditTests` (6) pass.
- Screenshots `hold_*.png`.
- Not checked: by hand; a creature or placeable set in an area (items copied whole); the
  saved creature in the game.

## Stage 18: the module's sheet and an area's sheet

Two more buttons by "Sheet…" open the same panel over the 3D view for the module and for
the shown area. "Apply" puts every box changed into the file as one step for Undo.

- **Module…** (`module.ifo`): name, description, tag; start area, start point and facing;
  opening movie; experience scale; the clock (start year, month, day, hour, dawn and dusk,
  minutes per hour); the 15 module event scripts.
- **Area…** (the area's `.are`): name, tag, kind (bits), lighting, sky and loading screen
  chosen by name from `environment.2da`, `skyboxes.2da` and `loadscreens.2da`; rain, snow,
  lightning, wind, fog, shadows, Spot and Listen modifiers, player fighting; the 4 event
  scripts; day and night, always night, no resting. Music by day, night and in battle and
  the sounds around (of `ambientmusic.2da`, `ambientsound.2da`) are kept in the
  `AreaProperties` struct of the area's `.git`, and the boxes change that file.

The fields are those the public descriptions of the IFO, ARE and GIT formats give.

Not done: the editor does not check that the start area exists or that the start point is
on the ground; the area list keeps an area's old name until the module is opened again;
the lighting colors (sun, moon, fog colors) are changed in the property panel; a
description with several lines is shown on one line (its line breaks are kept unless the
box is typed in); the module's hak list, custom talk table and area list.

Code: `PlaceEdit` in `src/OpenWinter.Editor/Commands/SheetEdit.cs`; `PlaceTools`,
`OpenPlaceSheet`, `SheetNode` in `client/Editor/EditorScreen.Sheets.cs`; tests in
`SheetEditTests`.

### What was run

- A copy of Honor Among Thieves, Chinese interface, `--editor-place --editor-save`.
- Module: name, start X, experience 150 and the rest script changed (4 fields, one step);
  taken back (same as before: True), done again (same: True).
- Area `hoppinghobgobinn`: name, rain 40, no resting, day and battle music, enter script
  (6 fields; the music in the `.git`); taken back (True), done again (True); saved.
- The saved copy differs from the original in `hoppinghobgobinn.are`,
  `hoppinghobgobinn.git` and `module.ifo` only. `SheetEditTests` (7) pass.
- Screenshots `place_*.png`.
- Not checked: by hand; the saved module in the game.

## Stage 19: what the original toolset could still do and this editor could not

- **Play from here.** Test play starts in the shown area, on a copy of the module saved to a
  temporary file (`PlayCopy`); coming back opens the editor on the same area.
- **Delete blueprint.** Removes the chosen blueprint of the module (one step for Undo).
- **Module tools** (by the module sheet): the hak list (add, remove, raise) and the custom
  talk table (`Mod_HakList`, `Mod_CustomTlk` of `module.ifo`); **Export ERF…** writes the
  chosen resources (an area with its `.git` and `.gic`, blueprints, scripts, dialogs) to an
  `.erf`; **Import ERF…** reads one in, replacing or keeping what the module has of the
  same name. Code: `ModuleTools` in `src/OpenWinter.Editor/Commands/ModuleTools.cs`.
- **2DA…** opens a table by name. A table of the game is first copied into the module (one
  step). The panel shows the cells; Set cell…, Add row, Remove last row, Add column… each
  write the whole table as one step. Text is Latin-1; a cell with a space is written in
  quotes and a blank cell as `****`. Code: `TableText`, `TableEdit` in
  `src/OpenWinter.Editor/Commands/TableEdit.cs`; `client/Editor/EditorScreen.Tables.cs`.
- **Trigger, sound and waypoint sheets.** "Sheet…" now opens for these blueprints too
  (name, tag, scripts, trap fields; sound list flags, volume, distances; map note).
  Code: `MarkerEdit` in `SheetEdit.cs`.
- **Palette categories.** "Category…" puts a module blueprint into a category of the custom
  palette (`PaletteID`), or into a new category added to the module's own `<kind>palcus.itp`.
  The "In this module" list of the browser is grouped by category. Code: `PaletteEdit`;
  `client/Editor/EditorScreen.Palettes.cs`.
- **Wizards.** "New module…" on the chooser writes an empty module (`module.ifo` with a new
  `Mod_ID`, `repute.fac` with the five standard factions) to `modules/` and opens it; the
  first area added becomes the start area. "New creature…" and "New item…" start from any
  blueprint of the game's palettes under a new file name and name. Code: `ModuleNew`,
  `BlueprintNew.FromTemplate`.
- A module without `repute.fac` gets one made when Factions is opened; renaming an area in
  its sheet renames it in the area list at once.

Not done: the custom talk table is only named, not edited; a 2DA column cannot be removed or
renamed; palette categories cannot be renamed or removed; the 2DA panel does not read tables
from haks.

### What was run

- A copy of Honor Among Thieves, Chinese interface, `--editor-more --editor-save`.
- 2DA: `gender` copied into the module, cell (1, GENDER) set to 9999, a row added and
  taken back.
- Trigger `conversationtrig`, sound `torchfiresmal001`, waypoint `wpbed`: the tag changed in
  each sheet; taken back (same as before: True), done again (same: True).
- Category: `acidfog` put into a new category "N 测试分类" of `placeablepalcus`.
- New creature `n_test_creature` from `nw_battdevour`, new item `n_test_item` from
  `nw_cloth027`; each opens its sheet with the new name and tag.
- Factions window, module tools (delete, export, import on), ERF export of one resource
  (the test file was deleted afterwards).
- The saved copy has `gender.2da`, `n_test_creature.utc`, `n_test_item.uti` more, and differs
  in `acidfog.utp`, `conversationtrig.utt`, `placeablepalcus.itp`, `torchfiresmal001.uts`,
  `wpbed.utw` only. `ModuleToolsTests` (7) pass.
- Screenshots `more_*.png`.
- Not checked: by hand; play from here, hak and import in Godot (unit tests only); "New
  module…" on the chooser; the saved module in the original toolset or the game.

## Stage 20: the rest of what the original toolset did

- **Numbers worked out.** On a creature, changing Constitution or race, or adding,
  levelling or removing a class, works out the hit points (the first level's whole die,
  then half the die plus one, with the Constitution bonus, at least 1 a level) and the
  challenge rating (Monster Manual table 4-4 and the DMG's NPC rules: NPC-class levels count
  one less, racial levels by the race's rate). On an item, changing its base item, extra
  cost, stack size or armour part, or adding or removing a property, works out the cost as
  `ItemRules` does. Each is part of the same Undo step. Only properties that the base
  item's column of `itemprops.2da` allows are offered. Code: `Reckon`, `ReckonCommand` in
  `src/OpenWinter.Editor/Commands/Reckon.cs`.
- **Local variables.** Every sheet has a Variables part (`VarTable`): Variable… adds or
  changes an int, float or string variable; Remove takes one away. Object and location
  variables are shown, not typed. Code: `VarEdit`.
- **Build module** (module tools) compiles every script as one step, then lists the scripts
  that do not compile and the scripts, conversations and start area that the module's files
  name but neither the module nor the game has. Code: `ModuleBuild`.
- **Items in items.** A creature's worn or carried item, or a placeable's, opens its own
  sheet with Open item; Back returns to what holds it. A bag (an item with a Contents list, or
  a base item marked Container) shows and takes its contents.
- **Area light colours**: sun and moon ambient, diffuse and fog colours, typed as `#RRGGBB`.
- **Custom talk table.** Talk table… (module sheet) writes one entry of the module's own
  `.tlk` (string reference 16777216 + entry) at once, only in the user's `tlk` folder; a
  table of the same name among the game's files is read, never written over. Not undoable.
  Code: `TlkFile` (TLK V3.0 as its public description gives it).
- **2DA**: Rename column… and Remove column; the Open 2DA form also lists the tables that
  the module's haks bring.
- **Palette categories**: the Category… form can rename the chosen category, or delete it
  when nothing is under it and no blueprint of the module is in it.
- **Journal numbers follow.** Changing an entry's number changes the conversation lines that
  set the quest to the old number, and `AddJournalQuestEntry("tag", old…)` calls written out
  in script sources, in the same Undo step. A script being typed is left alone and named.
  Build the module afterwards to compile the changed scripts. Code: `JournalEdit.Renumber`.
- **Conversations and the journal to another module.** Export ERF has "Conversations and the
  journal". Import ERF also takes a `.mod` of the same folder; a `module.ifo` never comes in,
  and a journal's quests join the module's journal by tag (`JournalEdit.Merge`).

Not done: scripts that name a quest's old tag are still not changed on a retag; Build module
does not check items, sounds or other resources a file names.

### What was run

- Tests: `Stage20Tests` (7), `ReckonTests`, `VarEditTests` and the build test in `ModuleToolsTests` pass.
- In Godot, Chinese, on a copy of a module (`--editor-capture dir --editor-twenty`):
  - The acolyte at Con 20 went from 17/26/17 hit points and CR 2 to 18/33/33 and CR 3.
  - The variable `nTest` int 7 was set.
  - Item aarcl008: Armor Bonus +1 was added and the cost went from 1500 to 2156. Only properties that fit armour were listed.
  - The area's day fog colour was set to #336699.
  - In the gender table, a column was renamed and then removed; undoing both restored the table.
  - Journal entry renumber: 1 line in 1 conversation followed it.
  - A placeable category was renamed.
  - Build: 1241 scripts compiled, 2 do not compile, 6 resources are missing (2.4 s).
  - A talk table entry was written; the test file was deleted afterwards.
- `--editor-imports`: a hak was added to the list, and another `.mod` was imported (3 new, the rest kept).
- `--toolset --toolset-new name`: a new module was made and opened; the test file was deleted afterwards.
- `--editor-play-here`: the game started on a play copy and came back to the editor.
- Not checked:
  - In Godot, opening the full sheet of an item held inside a module creature. The test creature held only game blueprints, so the "open a copy" message was shown instead.
  - That play-from-here starts the player at the camera spot (only that the game started).
  - Opening the saved module in the original toolset or the game.
  - Trying everything by hand.

## Stage 21: test play, checks, and the toolset parts that were still missing

- Test play:
  - Before the game starts, the editor warns about a missing start area or start point, and missing scripts, conversations, items, creatures, sounds and haks (`ModuleBuild.StartProblems`).
  - The editor is kept during play and comes back with Undo intact.
- Renaming a quest tag also follows `AddJournalQuestEntry("tag", …)` in scripts. Scripts open with unsaved typing are skipped and named (`JournalEdit.Retag`).
- Creatures:
  - Adding a class recomputes saves and granted feats.
  - New fields: build, portrait, sound set, tail, wings, remains, colours, body parts, and the 13 event scripts.
  - Spells known or ready for each class and level, and special abilities with a caster level (`SpellEdit`).
- Items:
  - "Change property…" replaces a property in its place.
  - Wearing checks `EquipableSlots`, and warns when no feat named in `ReqFeat0`–`ReqFeat4` is held.
- Giving an item to a placeable ticks "Holds items".
- A module blueprint can be copied under a new name, stores and encounters included.
- Conversations:
  - Lines can be dragged among lines of the same parent.
  - A line's sound can be played.
  - DelayEntry and DelayReply can be set for the whole conversation.
  - Text can be written in any language; the others stay as they are.
- The journal can also be written in any language.
- "Replace in all scripts" changes every script and leaves the changed ones open as unsaved typing.
- Store goods and encounter creatures:
  - Ctrl or Shift selects several; they can then be dragged, stepped up or down, or removed together (`ListOrder`).
- Areas:
  - "Tileset…" lays the whole area as plain ground of another tileset and counts the doors and the objects off the ground to look over (`AreaTileset`).
  - Painting ground warns about doors on the painted tiles.
- The module description takes several lines.
- Script wizard (`ScriptWizard`):
  - From the tool grid, or "Wizard…" beside a line's "Shown when" and "Runs" boxes.
  - Up to four steps: gold, experience, items, a local or plot variable, a quest entry, a waypoint jump, a full heal, a spoken line.
  - Or up to four tests for a condition, each can be negated, combined with all or any.
  - The script is compiled before it is stored. From a conversation line, its name goes into the box.
- Not done here (see Stage 22 for the first two):
  - A plot wizard that builds a quest, its conversation and its scripts together.
  - A preview of armour parts on the body.
  - Script debugging. It needs virtual machine hooks; asked for in `接口需求.md` no. 234.
- Tests: `Stage21Tests` (7).
- In Godot, Chinese, on a copy of a module (`--editor-capture dir --editor-twentyone`):
  - A spell and a special ability were added.
  - A property was changed in place.
  - Both wizard scripts compiled against the game's `nwscript.nss`.
  - Journal text written in Chinese left the first language unchanged.
  - The tileset was changed from tin01 to tti01; 3 doors and 13 objects were counted. The view redrew, and Undo put tin01 back.
- Not checked:
  - Dragging with the mouse.
  - Playing sounds.
  - That the editor is kept across test play. Stage 20 only checked that the game started.
  - Trying everything by hand.

## Stage 22: the plot wizard and the figure beside the sheet

- Plot wizard (`PlotWizard`), from the tool grid or the journal's "Plot wizard…":
  - Makes a fetch quest in one step, undone as one: the player brings an item with a tag, or, with no item, the quest is ready when a script sets the variable `<tag>_ok` to 1 on the character.
  - The journal gets the quest with two entries: 1 the task, 2 its end (which closes the quest).
  - A conversation of the quest's tag. Its first lines, tried in order:
    1. thanks, once the quest is over (`<tag>_end`);
    2. the hand-in, when the player is ready (`<tag>_rdy`), whose answer runs `<tag>_win`;
    3. the question while it is under way (`<tag>_on`);
    4. the offer, whose answers accept (runs `<tag>_go`) or decline.
  - `<tag>_new` (not started yet) is written for the designer's own use.
  - The scripts are plain wizard scripts and are compiled before they are stored. The state is the game's own journal state (`NW_JOURNAL_ENTRY` plus the tag), which `AddJournalQuestEntry` keeps.
  - The tag is at most 12 letters, so that every name stays within 16. A tag already used by a quest, a conversation or one of the scripts is refused.
  - The conversation still has to be given to the giver.
- A figure beside the sheet:
  - A creature's sheet shows the creature as it is built, with what it wears.
  - An item's sheet shows the item worn by a plain human: armour, a helmet, a cloak, or a weapon or shield in hand. Items that are not worn show nothing.
  - Drag to turn the figure; the wheel brings it nearer. It is built again only when the look changes.
- Item sheets now have boxes for the armour parts (19), the model parts of other items (3) and the six colours, where the item has those fields (`ItemEdit.FieldsOf`). Changing the chest part works the cost out again, as before.
- Tests: `Stage22Tests` (5).
- In Godot, Chinese, on a copy of a module (`--editor-capture dir --editor-twentytwo`): see the handoff for the run.

## Stage 23: what stage 22 left simple

- The plot wizard makes three kinds of quest (`PlotWizard.Kind`):
  - fetch, as before;
  - kill: ready when the creature with the tag given is dead, or is nowhere (`!GetIsObjectValid(GetObjectByTag(..)) || GetIsDead(..)`). The creature is to be placed in an area: one that is spawned later counts as gone until it is there;
  - escort: taking the quest makes the creature the player's henchman (`AddHenchman`); the quest is ready when the creature stands alive within 10 m of the giver, in the same area; handing it in lets it go (`RemoveHenchman`).
- The wizard writes its texts in the language chosen in the form ("Written in"); it starts on the module's own language, that of its first area's name.
- The script wizard has the steps and tests this needed, for any script: "A creature joins as henchman", "A henchman leaves", "A creature is dead or gone", "A creature is near the speaker".
- Part numbers above 255 (`SheetKind.Part`): Enhanced Edition keeps them in a word field named like the byte one with `x` before it (`xArmorPart_Torso`). The armour parts and model parts of items, and the head and body parts of creatures, show the wide number when there is one. A number above 255 is written as 255 in the byte and in full in the wide field; once a wide field is there, it keeps every number. 0 to 65535.
- Tests: `Stage22Tests` (8).
- The sheet's boxes scroll, at most half the panel high: with the part numbers a creature's boxes ran taller than a 900-pixel window and pushed the list of fields and the figure out of sight.
- Checked by running the editor and the game:
  - `--editor-twentytwo --editor-mouse`, with mouse events through the window: the figure beside a creature's sheet turned by dragging; a player's answer dragged over the one above it changes places and Undo puts it back; a line's sound plays (`it_coins`); two goods of a store picked with a click and a Ctrl-click and dragged onto the fourth move together, and Undo puts them back. While a drag is on, Godot follows the real pointer, not the events sent: the capture moves the pointer along (`Input.WarpMouse`).
  - `--editor-play <folder> --editor-play-here --editor-quest`: the wizard makes a kill quest whose creature is nowhere, with 77 gold; its conversation goes to the first creature of the area; "Play here" plays a plain character (no vault holds `ow_nobody_pc`). In the game the giver offers, the answer takes the quest (the journal shows it), the next talk sees it done, handing it in gives the 77 gold, and the talk after that is the thanks, a one-liner spoken over the giver as the original does with a first line that has no answers. Back in the editor Undo is still there and takes the conversation off the creature.

## Stage 24: script debugging

Breakpoints are set in the script editor's left gutter and kept in `ScriptDebugSession`, so they survive the editor being
set aside for a test play. From *Test play* the game attaches the engine's `ScriptDebugger` (request 267) to the script
machine on each frame, only while a breakpoint is set. The debugger asks the editor for a script's debug information; the
editor compiles the stored source again and uses the result only when it equals the module's compiled file byte for byte.
While a script is stopped the game tick waits inside it, so the panel (`ScriptDebugPanel`) draws straight to a canvas item
and the keys are polled by the debugger's pump: F5 continue, F11 step into, F10 step over, Shift+F11 step out,
Ctrl+Up/Down choose a call, Esc abort the script. Development: `--debug-script name:line` (with `--editor-quest`),
`--debug-capture dir`, `--debug-steps over,resume`.

## Stage 25: a placeable's look and seat

*Look and seat…* (object tools; for a selected placeable) turns a placeable about X, Y, Z (180 about X or Y turns it over),
scales it as a whole and along each axis, shifts it from where it stands, and makes it a seat. The look is stored in the
area's object file as the flat float fields `OwScale`, `OwScaleX/Y/Z`, `OwRotateX/Y/Z` (degrees) and `OwTranslateX/Y/Z`
(metres) of the placeable (request 394); a field that is not there is the default, so areas that never used them do not
change, and fields the editor does not know stay as they were. The seat is the placeable's local variables `OW_SIT`,
`OW_SIT_X/Y/Z`, `OW_SIT_FACE` and `OW_SIT_ANIM` (`chair`, `ground`, `lie`); a default is not written, and unchecking removes
all of them. The 3D view shows the look at once (`EditorStage.ApplyLook`, the same matrix the game uses for a visual
transform); the three axis scales are channels 11–13 of `VisualPose`, default 1. Development: `--editor-twentyfive`.

## Which encoding a module's text is in

`ModuleEncoding.Survey` classifies every string in every GFF of the module. No non-ASCII text:
UTF-8. Otherwise the largest group wins (UTF-8, then the Chinese code pages, then Western, on a
tie), and the verdict is *certain* only when that group holds nine tenths of the non-ASCII
strings; between GBK and Big5 only strings valid in one alone decide. `ModuleFile.TextEncoding`
is what new text is written in: the verdict, unless the user chose another. Existing text is
never converted.

## Checking by hand that other programs open what the editor saves

```
dotnet openwinter-editor-tool.dll set-text <module> <resource.ext> <Label> <text> --out <copy> [--encoding utf8|gbk|big5|western]
```

changes one top-level text field and saves a copy; it refuses to write over its source. Open
the copy in the original toolset and in the game.

## Development captures

`--editor <module> --editor-capture <folder>` waits for the first area, saves screenshots
and quits. With `--editor-set "Label=text"` it also changes that top-level field of the
area, asks to leave (the unsaved-changes question), and clicks a marker with a real mouse
event; with `--editor-save` it then saves and undoes once; `--editor-text <text>` goes into
the filter. Run the saving ones on a copy of a module, never on the module itself.

`--editor-objects` goes through the object tools on the first area: adds a waypoint, drags
a placeable with real mouse events, turns it, duplicates it, deletes the copy, undoes and
redoes that; `--editor-place <name.utp>` then places that blueprint and
`--editor-entry "ItemList,0"` duplicates and removes that entry of the first object that
has one. With `--editor-save` the result is saved (and not undone afterwards).

`--editor-palette` prints how many blueprints each kind has (module / game palette / game,
not in the palette), places the first of the game's creatures, stores and encounters, drops
one of its triggers on a point of the view, drags a corner of that trigger with real mouse
events, adds and removes a corner, undoes and redoes, draws a five-corner outline with real
clicks and Enter, and hides two layers.

`--editor-ground "<strokes>"` turns ground painting on and paints with real mouse events:
strokes apart by semicolons, each a brush as the log lists them (`terrain:<name>`,
`crosser:<name>`, `crosser:` to remove, `raise`, `lower`, `feature:<group index>`, `vary`),
then `@x,y` in tiles from the area's lower left corner and more points after `>` for a drag,
as in `terrain:water@2,3>4,3;raise@5,5`. An empty value only lists the brushes. Afterwards
everything is undone and redone. `--editor-area <resref>` shows that area first.

`--editor-small` waits for the creature and item models and prints how many there are,
drags a creature, selects an item, then on the first encounter of the area (or one of the
game's, placed first) adds, drags, chooses and removes spawn points, undoes and redoes, and
drags the encounter; last it copies a creature blueprint of the game into the module
(`--editor-copy <name.utc>` for a certain one), places the copy, and undoes and redoes both.

`--editor-areas` resizes the shown area through the form (east and north, west and south,
a size that is refused, one tile less), undoes and redoes, adds a new area of the same
tileset (`--editor-tileset <name>` for another), puts a waypoint in it, resizes it, and
undoes and redoes all three.

`--editor-areas` then goes on to copy the first area, delete the copy, undo that, delete
the new area, and try to delete the area the module starts in.

`--editor-scripts` compiles every script of the module and counts those that come to the
module's own compiled bytes, then goes through the script editor: opens a script
(`--editor-script <name>` for a certain one), checks it, breaks a line, stores a change,
undoes and redoes, makes a file of functions and an event script that includes it, breaks
and mends the include, and leaves text typed and not stored for the save.

`--editor-dialogs` opens every conversation of the module, counts the rows and has the
game's own reader take each; changes a line of the largest (`--editor-dialog <name>` for a
certain one) and undoes; then makes a conversation `ow_dlg_test` with answers, a
condition, a script, a link and a moved line, looks for lines in it, copies a branch and
pastes it, deletes a branch and the conversation and undoes both.

`--editor-journal` shows the journal, adds a quest with two entries, tries numbers that
are refused, moves an entry, deletes the quest and undoes; when `--editor-dialogs` ran
before it, it also gives a line of `ow_dlg_test` the quest from the lists, sets the
conversation's end script, and changes quest tags to see the lines follow.

`--editor-rename` looks for a word in all scripts (`--editor-find <text>`, default
`GetFirstPC`), then renames a script (`--editor-script <name>`, else the first) to
`ow_renamed`, undoes and does it again.

`--editor-store` lists where the first quest that is used anywhere is used and goes to
the first place, shows a line with tokens as the game shows it (as a man and as a woman),
then finds a store in the module's areas, adds an item to it (`--editor-item <blueprint>`,
default `nw_wswls001`), marks it as never running out, changes a price, removes the item,
and undoes and redoes; adds an item picked from the list and undoes; ticks two kinds the
store does not buy, unticks one, undoes and redoes. Then it finds an encounter in the
module's areas, adds a creature picked from the list, marks it "one only", changes the
numbers (after two refused tries), removes the creature, and undoes and redoes. Since
stage 12 it also moves a store's first item down and to another page, moves the
encounter's last creature up and gives it another challenge rating (after a refused try),
and undoes both each time.

`--editor-place` changes the module's sheet and the shown area's sheet, and takes them back.

`--editor-more` (stage 19) opens a 2DA table and changes it, changes the trigger, sound and
waypoint sheets, puts a placeable into a new palette category, makes a creature and an item
from templates, opens Factions and exports an ERF (to the user's `erf` folder).

`--editor-hold` gives the first creature blueprint things to wear and carry and the first
placeable blueprint things to hold, and takes them back.

`--editor-factions` opens the sheet of the module's first door blueprint and of its first
placeable blueprint, changes boxes and takes them back, then changes the factions.

`--editor-sheet` opens the sheet of the module's first creature blueprint and of its first
item blueprint with properties, and changes them as "What was run" of stage 15 says.

More switches for the cases that do not come up by themselves:

- `--editor-answer <UTF-8|GBK|Big5|Cancel>`: the answer given when the encoding question
  comes up after `--editor-set` (default GBK); the question is captured first.
- `--editor-block-save` with `--editor-save`: holds the module file as another program
  would, so the save fails; captures the message, lets go, and saves again.
- `--capture-menu <folder> --menu-editor`: the main menu's *Module editor* page, then *Edit*
  on the module it selects.
- A module file marked read-only by the system opens read-only; no switch is needed.
