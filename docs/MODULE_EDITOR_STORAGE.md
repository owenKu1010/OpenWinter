# Module editor: storage layer

`src/OpenWinter.Editor` is the core of the built-in module editor. It has no Godot and no
running `World`. This first part is the storage layer: opening a module, changing it, and
saving it without disturbing anything that was not changed.

It does not use `OpenWinter.Aurora.Formats.Gff` / `Erf` or `ObjectSerializer`. Those are built
for running the game: they decode strings and lay files out their own way, which is fine for
play and lossy for editing.

## Rules it keeps

- A resource that was not changed is copied byte for byte.
- A string that was not changed keeps its stored bytes, whatever encoding they are in.
- A changed string is written wholly in one encoding (`TextCodec.Encode`); a character the
  encoding lacks is refused, never replaced by `?`.
- Field order, unknown labels, localized-string order and resource-name case are kept.
- A file that cannot be read faithfully throws (`GffFormatException`, `ErfFormatException`);
  the editor opens such a thing read-only.
- A save never leaves a half-written module: temporary file, read-back check, backup, swap.

## Pieces (`Storage/`)

| File | What it is |
|---|---|
| `TextCodec.cs` | Classifies stored text (ASCII, UTF-8, GBK, Big5, Western, mixed) and converts to and from `string`. Colour tokens `<cRGB>` carry three raw bytes that belong to no encoding and pass through untouched. |
| `GffDocument.cs` | A GFF V3.2 file as an editable tree of raw values. `ToBytes()` returns the original file while the tree equals it, and a fresh layout once it differs. |
| `ErfArchive.cs` | A MOD/ERF/HAK/NWM archive (V1.0, V1.1). Reads resources on demand; unchanged, it writes out as an exact copy; changed, it is rebuilt with the header's build date, description and reserved bytes carried over. |
| `SafeSave.cs` | The save sequence, and `FileStamp` to notice another program changing the file. Backups go to `<file>.bak\<time>-<n>.<ext>`, ten kept by default. |
| `ModuleFile.cs` | An open module: archive, opened GFF trees, `Save()` and `SaveCopy()`. |

Two real-world oddities are read rather than refused, and written back in the specified form
when the resource is changed:

- a struct's field index stored as a position instead of a byte offset
  (`GffDocument.PackedFieldIndices`);
- a localized string whose stated size disagrees with its texts
  (`GffDocument.LocSizeMismatches`); the texts are found by their count.

## Checking against real modules

```
dotnet run -c Release --project src/OpenWinter.Editor.Tool -- roundtrip <module-or-folder>... [--work <folder>] [--out <report.txt>] [--no-probe]
```

For every module it checks that saving with no change reproduces the file, that every GFF
parses and reads back as the same tree after a rewrite, and (the probe) that changing one
string and saving a copy into the work folder leaves every other resource byte-identical.
Modules are only read; the copy goes to the work folder and is deleted afterwards. Exit code
1 means at least one module failed.

Unit tests: `tests/OpenWinter.Editor.Tests`.

## Not here yet

- TLK, 2DA and NSS text handling (NSS is copied as bytes, so it is safe; editing it is later).
- Choosing a module's encoding for new text: the tool prints a rough verdict per module; the
  editor's rule (majority of existing non-ASCII strings, UTF-8 for new modules) is still to
  be written into the core.
- Commands, undo, and everything on screen.
