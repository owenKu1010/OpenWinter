# Module editor

OpenWinter's built-in module editor. It is being built in stages; this page says what each
finished stage does and how to run it. The storage layer under it is described in
[MODULE_EDITOR_STORAGE.md](MODULE_EDITOR_STORAGE.md).

## Where the code is

| Part | Place | Depends on |
|---|---|---|
| Editing core: storage, text encodings, undo history, module index | `src/OpenWinter.Editor` | nothing (no Godot, no engine code) |
| Command-line tool: round-trip acceptance, `set-text` | `src/OpenWinter.Editor.Tool` | core, `OpenWinter.Aurora` (resource type names only) |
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

- Placeable and door **models** are drawn from the file on disk: after their position is
  changed they stay where they were until the module is saved.
- Objects cannot yet be added, removed or dragged; only their fields change.
- Lists and structs cannot gain or lose entries.
- The reason given by a failed save is in English when it carries file names or numbers.
- One resource manager serves the whole session, so changing area no longer reads the hak
  packs again; a save opens it again.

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

More switches for the cases that do not come up by themselves:

- `--editor-answer <UTF-8|GBK|Big5|Cancel>`: the answer given when the encoding question
  comes up after `--editor-set` (default GBK); the question is captured first.
- `--editor-block-save` with `--editor-save`: holds the module file as another program
  would, so the save fails; captures the message, lets go, and saves again.
- `--capture-menu <folder> --menu-editor`: the main menu's *Module editor* page, then *Edit*
  on the module it selects.
- A module file marked read-only by the system opens read-only; no switch is needed.
