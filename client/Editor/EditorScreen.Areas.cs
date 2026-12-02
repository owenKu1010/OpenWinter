using OpenWinter.Aurora.Resources;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using OpenWinter.Editor.Tiles;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>Whole areas: a new one, and the shown one made larger or smaller.</summary>
public partial class EditorScreen
{
    Button _changeTileset = null!;
    Button _newArea = null!, _resizeArea = null!, _copyArea = null!, _deleteArea = null!;
    /// <summary>Said in front of what the status line says of the area shown next.</summary>
    string? _shownNote;
    /// <summary>Another area was asked for and is not shown yet: the view's size is still the last one's.</summary>
    bool _building;
    List<(string ResRef, string Name)>? _tilesetList;
    (string ResRef, int Width, int Height)? _reshown;

    Control AreaTools()
    {
        var row = Ui.HBox(6);
        _newArea = Tool(row, "New area…", NewArea, "Adds an area of plain ground to the module: you choose its name, its tileset and its size.");
        _resizeArea = Tool(row, "Resize area…", ResizeArea, "Adds tiles to the sides of the shown area, or takes them away. Objects stay on the ground they stand on.");
        ScriptTool(row);
        var second = Ui.HBox(6);
        _copyArea = Tool(second, "Copy area…", CopyArea, "Adds a second area like the shown one: its ground, its light and every object in it, under a new name.");
        _deleteArea = Tool(second, "Delete area", DeleteArea, "Takes the shown area out of the module, with everything in it. Undo brings it back.");
        DialogTool(second);
        var third = Ui.HBox(6);
        JournalTool(third);
        StoreTool(third);
        EncounterTool(third);
        var both = Ui.VBox(4);
        both.AddChild(row);
        both.AddChild(second);
        both.AddChild(third);
        // The rest, three to a row like the rows above, so that no button is cut to one letter.
        var rest = new GridContainer { Columns = 3 };
        rest.AddThemeConstantOverride("h_separation", 6);
        rest.AddThemeConstantOverride("v_separation", 4);
        _changeTileset = Tool(rest, "Tileset…", ChangeTileset, "Puts the shown area on another tileset. Its ground becomes plain ground of the new set, to paint again; the objects stay where they are.");
        _scriptWizard = Tool(rest, "Script wizard…", () => ScriptWizardForm(false), "Writes a script from steps chosen in a form: give gold or an item, move a quest on, set a variable, send to a waypoint.");
        _plotWizard = Tool(rest, "Plot wizard…", PlotWizardForm, "Makes a quest in one go: its journal quest, a conversation for whoever gives it, and the scripts that run it.");
        NewBlueprintTools(rest);
        SheetTool(rest);
        FactionTool(rest);
        PlaceTools(rest);
        ErfTools(rest);
        TableTool(rest);
        both.AddChild(rest);
        return both;
    }

    void RefreshAreaTools()
    {
        bool can = _module != null && !_readOnly && !_saving;
        _newArea.Disabled = !can;
        _resizeArea.Disabled = !can || _area?.Are == null;
        _changeTileset.Disabled = !can || _area?.Are == null;
        _copyArea.Disabled = !can || _area?.Are == null;
        _deleteArea.Disabled = !can || _area == null;
        RefreshScriptTools();
        RefreshDialogTools();
        RefreshJournalTools();
        RefreshStoreTools();
        RefreshEncounterTools();
        RefreshNewBlueprintTools();
        RefreshSheetTools();
        RefreshFactionTools();
    }

    /// <summary>The tilesets the game and the module's hak files have, by the names they show.</summary>
    List<(string ResRef, string Name)> Tilesets()
    {
        if (_tilesetList != null) return _tilesetList;
        var list = new List<(string, string)>();
        var keys = Stage.Read(rm => rm.All(ResType.Set).Select(k => k.ResRef).ToList()) ?? [];
        foreach (string resref in keys)
        {
            string name = resref;
            try
            {
                if (Stage.Read(rm => rm.Read(resref, ResType.Set)) is { } bytes)
                {
                    var set = Tileset.Parse(bytes, resref);
                    if (set.Tiles.Count == 0) continue;
                    if (Stage.Read(rm => rm.TlkString(set.DisplayName)) is { Length: > 0 } shown) name = shown;
                }
            }
            catch (Exception e) when (e is IOException or InvalidDataException or ObjectDisposedException) { continue; }
            list.Add((resref, name));
        }
        list.Sort((a, b) => string.Compare(a.Item2, b.Item2, StringComparison.CurrentCultureIgnoreCase));
        if (keys.Count > 0) _tilesetList = list;
        return list;
    }

    EditorForm? _form;

    void NewArea()
    {
        if (_module == null || _readOnly || _saving) return;
        var tilesets = Tilesets();
        if (tilesets.Count == 0) { _status.Text = T("No tileset could be read: an area cannot be made."); return; }
        var form = _form = EditorForm.Show(this, "New area", "Create");
        var name = form.Row("Name", new LineEdit { PlaceholderText = T("As players see it"), MaxLength = 64 });
        var file = form.Row("File name", new LineEdit { PlaceholderText = T("Made from the name when left empty"), MaxLength = ResourceEdit.NameSize });
        var tileset = form.Row("Tileset", new OptionButton());
        tileset.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        foreach (var (resref, shown) in tilesets) tileset.AddItem(shown == resref ? resref : $"{shown}  ·  {resref}");
        int like = tilesets.FindIndex(t => t.ResRef.Equals(_area?.Tileset, StringComparison.OrdinalIgnoreCase));
        tileset.Selected = Math.Max(like, 0);
        SpinBox width = null!, height = null!;
        width = form.Number("Width (tiles)", 1, AreaEdit.MaxSide, 8, Say);
        height = form.Number("Height (tiles)", 1, AreaEdit.MaxSide, 8, Say);
        void Say() => form.Note(F("{0} × {1} tiles of plain ground, each 10 metres along a side. The file name takes letters without accents, digits and the underscore, 16 at most.", (int)width.Value, (int)height.Value));
        Say();
        name.GrabFocus();
        form.Accept = () =>
        {
            if (_module == null || _readOnly || _saving) return T("The module cannot be changed now.");
            string resref = tilesets[tileset.Selected].ResRef;
            if (TilesetOf(resref) is not var (set, solver)) return T("This tileset could not be read.");
            if (name.Text.Trim().Length == 0 && file.Text.Trim().Length == 0) return T("Give the area a name.");
            if (file.Text.Trim().Length > 0 && AreaEdit.CleanName(file.Text).Length == 0) return T("The file name takes letters without accents, digits and the underscore only.");
            var made = AreaEdit.Create(_module, set, solver, resref, name.Text, file.Text, (int)width.Value, (int)height.Value);
            if (made.Command == null) return T(made.Error ?? "");
            _history.Do(made.Command);
            if (_index?.Areas.FirstOrDefault(a => a.ResRef == made.ResRef) is { } area) ShowArea(area);
            _status.Text = F("Area {0} added: {1} × {2} tiles. Not saved yet.", made.ResRef, (int)width.Value, (int)height.Value);
            return null;
        };
    }

    void ChangeTileset()
    {
        if (_module == null || _readOnly || _saving || _area?.Are is not { } item) return;
        var area = _area;
        GffDocument are;
        try { are = _module.Gff(item); }
        catch (Exception e) when (e is GffFormatException or IOException) { _status.Text = T("This area's tile list could not be read."); return; }
        var tilesets = Tilesets().Where(t => !t.ResRef.Equals(area.Tileset, StringComparison.OrdinalIgnoreCase)).ToList();
        var form = _form = EditorForm.Show(this, "Change tileset", "Change");
        var pick = form.Row("Tileset", new OptionButton { AutoTranslateMode = AutoTranslateModeEnum.Disabled });
        foreach (var (resRef, name) in tilesets) pick.AddItem(name + "  ·  " + resRef);
        form.Note(F("Now {0}. The ground becomes plain ground of the new tileset, to paint again; the objects stay where they are.", area.Tileset));
        form.Accept = () =>
        {
            if (_module == null || _readOnly || _saving || _area != area) return T("The module cannot be changed now.");
            if (pick.Selected < 0 || pick.Selected >= tilesets.Count) return T("Choose one from the list.");
            string to = tilesets[pick.Selected].ResRef;
            if (TilesetOf(to) is not var (set, solver)) return T("This tileset could not be read.");
            var result = AreaTileset.Change(are, AreaGit(), set, solver, to, "Change tileset\t" + area.Name);
            if (result.Command == null) return T(result.Error ?? "");
            CancelStroke();
            _history.Do(result.Command); // the history's change shows the area again
            _status.Text = F("The area is on the tileset {0} now: plain ground to paint again. Not saved yet.", to)
                + (result.Doors + result.Others > 0 ? " " + F("Look over {0} doors and {1} objects above or below the ground: a door fits only a tile's doorway.", result.Doors, result.Others) : "");
            GD.Print($"[editor] tileset {area.Tileset} -> {to}: doors {result.Doors}, others {result.Others}");
            return null;
        };
    }

    void ResizeArea()
    {
        if (_module == null || _readOnly || _saving || _area?.Are is not { } item) return;
        var area = _area;
        if (TilesetOf(area.Tileset) is not var (set, solver)) { _status.Text = T("This area's size cannot be changed: its tileset could not be read."); return; }
        GffDocument are;
        try { are = _module.Gff(item); }
        catch (Exception e) when (e is GffFormatException or IOException) { _status.Text = T("This area's size cannot be changed: its tile list could not be read."); return; }
        int wide = (int)are.Root.GetUInt("Width"), deep = (int)are.Root.GetUInt("Height");
        var form = _form = EditorForm.Show(this, "Resize area", "Resize");
        int far = AreaEdit.MaxSide - 1;
        SpinBox west = null!, east = null!, south = null!, north = null!;
        west = form.Number("Tiles added at the west side", -far, far, 0, Say);
        east = form.Number("Tiles added at the east side", -far, far, 0, Say);
        south = form.Number("Tiles added at the south side", -far, far, 0, Say);
        north = form.Number("Tiles added at the north side", -far, far, 0, Say);
        void Say()
        {
            if (north == null) return;
            int w = wide + (int)west.Value + (int)east.Value, h = deep + (int)south.Value + (int)north.Value;
            bool ok = w >= 1 && h >= 1 && w <= AreaEdit.MaxSide && h <= AreaEdit.MaxSide;
            form.Note(F("Now {0} × {1} tiles; it would be {2} × {3}. A number below zero takes tiles away. An area is 1 to 32 tiles along a side.", wide, deep, w, h), !ok);
        }
        Say();
        form.Accept = () =>
        {
            if (_module == null || _readOnly || _saving || _area != area) return T("The module cannot be changed now.");
            var result = AreaEdit.Resize(are, AreaGit(), set, solver, (int)west.Value, (int)east.Value, (int)south.Value, (int)north.Value, "Resize area\t" + area.Name);
            if (result.Command == null) return T(result.Error ?? "");
            CancelStroke();
            _history.Do(result.Command); // the history's change shows the area again
            Stage.Shift((int)west.Value * AreaEdit.TileSize, (int)south.Value * AreaEdit.TileSize);
            _status.Text = F("The area is now {0} × {1} tiles: {2} tiles are new, {3} changed to join them. Not saved yet.", result.Width, result.Height, result.NewTiles, result.ChangedTiles)
                + (result.Outside > 0 ? " " + F("{0} objects are now outside the area; they were kept where they are.", result.Outside) : "");
            return null;
        };
    }

    void CopyArea()
    {
        if (_module == null || _readOnly || _saving || _area?.Are == null) return;
        var area = _area;
        var form = _form = EditorForm.Show(this, "Copy area", "Copy");
        var name = form.Row("Name", new LineEdit { Text = F("{0} (copy)", area.Name), MaxLength = 64 });
        var file = form.Row("File name", new LineEdit { PlaceholderText = T("Made from this area's file name when left empty"), MaxLength = ResourceEdit.NameSize });
        form.Note(F("A second area like {0} as it is now: {1} × {2} tiles and {3} objects. The objects keep their tags.", area.ResRef, area.Width, area.Height, _objects.Count));
        name.GrabFocus();
        name.SelectAll();
        form.Accept = () =>
        {
            if (_module == null || _readOnly || _saving) return T("The module cannot be changed now.");
            if (file.Text.Trim().Length > 0 && AreaEdit.CleanName(file.Text).Length == 0) return T("The file name takes letters without accents, digits and the underscore only.");
            var made = AreaEdit.Copy(_module, area.ResRef, name.Text, file.Text);
            if (made.Command == null) return T(made.Error ?? "");
            CancelStroke();
            _history.Do(made.Command);
            _shownNote = F("Area {0} copied as {1}. Not saved yet.", area.ResRef, made.ResRef);
            if (_index?.Areas.FirstOrDefault(a => a.ResRef == made.ResRef) is { } copy) ShowArea(copy);
            else { _status.Text = _shownNote; _shownNote = null; }
            return null;
        };
    }

    void DeleteArea()
    {
        if (_module == null || _readOnly || _saving || _area == null) return;
        var area = _area;
        var gone = AreaEdit.Delete(_module, area.ResRef, "Delete area\t" + area.Name);
        if (gone.Command == null) { _status.Text = T(gone.Error ?? ""); return; }
        CancelStroke();
        _shownNote = F("Area {0} deleted with its {1} objects; Undo brings it back. Not saved yet.", area.ResRef, _objects.Count);
        _history.Do(gone.Command); // the history's change shows another area
        if (_area == null) { _status.Text = _shownNote; _shownNote = null; }
    }

    /// <summary>The area's entry with its size as it is now: a resize may have been undone or redone while another area was shown.</summary>
    AreaEntry Fresh(AreaEntry area)
    {
        if (_module == null || _index == null || area.Are == null) return area;
        try
        {
            var root = _module.Gff(area.Are).Root;
            if (root.GetUInt("Width") == (uint)area.Width && root.GetUInt("Height") == (uint)area.Height) return area;
        }
        catch (Exception e) when (e is GffFormatException or IOException) { return area; }
        RebuildIndex();
        return _index.Areas.FirstOrDefault(a => a.ResRef == area.ResRef) ?? area;
    }

    /// <summary>Gives the view the area's files as they are now, unsaved changes and all.</summary>
    void FeedStage(AreaEntry area)
    {
        if (_module == null) return;
        try
        {
            if (area.Are != null) Stage.SetUnsaved(area.ResRef, ModuleIndex.Are, _module.Gff(area.Are).Serialize());
            if (area.Git != null) Stage.SetUnsaved(area.ResRef, ModuleIndex.Git, _module.Gff(area.Git).Serialize());
        }
        catch (Exception e) when (e is GffFormatException or IOException) { GD.PrintErr($"[editor] {area.ResRef}: {e.Message}"); }
    }

    /// <summary>
    /// After a change: the shown area's entry in the list may be out of date (its size
    /// changed), or the area may be gone (the undo of a new area).
    /// </summary>
    void SyncArea()
    {
        if (_module == null || _index == null || _area == null) return;
        var now = _index.Areas.FirstOrDefault(a => a.ResRef == _area.ResRef);
        bool retiled = false;
        if (now?.Are != null)
        {
            try
            {
                var root = _module.Gff(now.Are).Root;
                retiled = !string.Equals(System.Text.Encoding.Latin1.GetString(root.GetRaw("Tileset") ?? []), now.Tileset, StringComparison.OrdinalIgnoreCase);
                if (retiled || root.GetUInt("Width") != (uint)now.Width || root.GetUInt("Height") != (uint)now.Height)
                {
                    RebuildIndex();
                    now = _index.Areas.FirstOrDefault(a => a.ResRef == _area.ResRef);
                }
            }
            catch (Exception e) when (e is GffFormatException or IOException) { }
        }
        if (now != null)
        {
            _area = now;
            if (retiled) ShowArea(now, keepCamera: true); // another tileset: its tiles are other models
            return;
        }
        // The area was taken out of the module: another is shown in its place.
        _area = null;
        _tiles = null;
        if (_index.Areas.FirstOrDefault() is { } other) ShowArea(other);
    }

    /// <summary>Shows the area again when its size is no longer what the view shows. True when it was asked for.</summary>
    bool ReshowIfResized()
    {
        if (_building || _area == null || _tiles == null || Stage.ShownSize is not var (w, h) || (w == _tiles.Width && h == _tiles.Height)) return false;
        var want = (_area.ResRef, _tiles.Width, _tiles.Height);
        if (_reshown == want) return false; // asked for already; not again should it fail
        _reshown = want;
        _quietShow = true;
        ShowArea(_area, keepCamera: true);
        return true;
    }

    public EditorForm? DevForm => _form != null && IsInstanceValid(_form) && !_form.IsQueuedForDeletion() ? _form : null;
    public void DevNewArea() => NewArea();
    public void DevResizeArea() => ResizeArea();
    public void DevChangeTileset() => ChangeTileset();
    public void DevCopyArea() => CopyArea();
    public void DevDeleteArea() => DeleteArea();
    public string DevEntryArea => _index?.EntryArea ?? "";
    public string DevAreaNames => _index == null ? "" : string.Join(" ", _index.Areas.Select(a => a.ResRef));
    public string DevArea => _area == null ? "none" : $"{_area.ResRef} {_area.Width}x{_area.Height} {_area.Tileset}";
    public (int Width, int Height)? DevShownSize => Stage.ShownSize;
}
