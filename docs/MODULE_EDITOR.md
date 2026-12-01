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

More switches for the cases that do not come up by themselves:

- `--editor-answer <UTF-8|GBK|Big5|Cancel>`: the answer given when the encoding question
  comes up after `--editor-set` (default GBK); the question is captured first.
- `--editor-block-save` with `--editor-save`: holds the module file as another program
  would, so the save fails; captures the message, lets go, and saves again.
- `--capture-menu <folder> --menu-editor`: the main menu's *Module editor* page, then *Edit*
  on the module it selects.
- A module file marked read-only by the system opens read-only; no switch is needed.
