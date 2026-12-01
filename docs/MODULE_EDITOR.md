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

Closing the editor returns to the main menu. There is no main-menu entry yet; it comes with
the first stage that can save.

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
  at night can be read; off shows the area's own lighting. Placeables and doors are drawn;
  creatures, items, waypoints, triggers and the rest come with object editing.
- **Right**: the fields of the chosen resource (the area's `.are` when an area is chosen):
  label, type, value, with structs and lists opening in place. Text is decoded as what its own
  bytes say it is; bytes valid as both GBK and Big5 follow the module's encoding. Below it,
  *Text check* shows how a typed text would be stored in this module, or that the module's
  encoding cannot hold it.

Nothing in this stage writes. The module file is opened for reading and shared with other readers.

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

`--editor <module> --editor-capture <folder> [--editor-text <text>]` waits for the first area,
saves two screenshots and quits; the text goes into the filter and the text check.
