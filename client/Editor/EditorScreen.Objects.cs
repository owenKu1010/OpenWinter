using OpenWinter.Aurora.Resources;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

// Changing what is placed in the area: adding, copying, deleting, moving and turning objects,
// and adding and removing the entries of any list in the property panel.
public partial class EditorScreen
{
    /// <summary>How far a copy stands from its original, in metres.</summary>
    const float CopyOffset = 1f;
    /// <summary>One press of a turn button or key: a twenty-fourth of a circle.</summary>
    const float TurnStep = MathF.PI / 12;

    Button _addWaypoint = null!, _place = null!, _copyBlueprint = null!, _duplicate = null!, _delete = null!, _turnLeft = null!, _turnRight = null!;
    Button _entryCopy = null!, _entryRemove = null!;

    Row? _entryRow;

    // The fields now shown, to show them again when entries were added or removed.
    string _shownTitle = "";
    GffStruct? _shownNode;
    readonly List<Func<bool>> _stale = new();

    AreaObject? _dragging;
    bool _dragMoved;
    Vector3 _dragOffset, _dragTo;

    // ---- layout ----

    Control ObjectTools()
    {
        // Two to a row: the panel is narrow, and the words are longer in some languages.
        var add = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        add.AddThemeConstantOverride("h_separation", 6);
        add.AddThemeConstantOverride("v_separation", 6);
        var change = add;
        _addWaypoint = Tool(add, "Add waypoint", AddWaypoint, "Puts a new waypoint on the ground in the middle of the view.");
        _place = Tool(add, "Place blueprint", PlaceBlueprint, "Puts the chosen blueprint into the area, in the middle of the view. Choose one under Blueprints; a double click there, or dragging it into the view, places it too.");
        _copyBlueprint = Tool(add, "Copy to module", CopyBlueprintToModule, "Makes the chosen blueprint of the game a blueprint of this module, under a new name, so that its fields can be changed and every object placed from it starts that way. A blueprint of the module is copied under a name you type.");
        DeleteBlueprintTool(add);
        CategoryTool(add);
        _duplicate = Tool(change, "Duplicate", DuplicateSelected, "A copy of the selected object beside it. Ctrl+D");
        _delete = Tool(change, "Delete", DeleteSelected, "Takes the selected object out of the area. Undo brings it back. Delete");
        _turnLeft = Tool(change, "Turn left", () => TurnSelected(TurnStep), "Turns the selected object 15 degrees counter-clockwise. Q");
        _turnRight = Tool(change, "Turn right", () => TurnSelected(-TurnStep), "Turns the selected object 15 degrees clockwise. E");
        LookTool(change);
        OutlineTools(change);
        SpawnTools(change);
        return add;
    }

    Control EntryTools()
    {
        var row = Ui.HBox(6);
        row.Alignment = BoxContainer.AlignmentMode.End;
        _entryCopy = Tool(row, "Duplicate entry", DuplicateEntry, "Adds a copy of the selected list entry right after it.");
        _entryRemove = Tool(row, "Remove entry", RemoveEntry, "Takes the selected entry out of its list. Undo brings it back.");
        _entryCopy.SizeFlagsHorizontal = _entryRemove.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        _entryCopy.ClipText = _entryRemove.ClipText = false; // shrunk to their words, not to nothing
        return row;
    }

    static Button Tool(Container row, string text, Action pressed, string tooltip)
    {
        var b = Ui.Ghost(text, pressed);
        b.TooltipText = tooltip;
        b.FocusMode = FocusModeEnum.None;
        b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        b.ClipText = true;
        b.AddThemeFontSizeOverride("font_size", 13);
        row.AddChild(b);
        return b;
    }

    void RefreshObjectTools()
    {
        bool can = _module != null && !_readOnly && !_saving && AreaGit() != null;
        _addWaypoint.Disabled = !can;
        _place.Disabled = !can || _blueprint == null;
        _copyBlueprint.Disabled = _module == null || _readOnly || _saving || _blueprint == null;
        _duplicate.Disabled = _delete.Disabled = !can || _selectedObject == null;
        _turnLeft.Disabled = _turnRight.Disabled = !can || _selectedObject == null || ObjectEdit.Facing(_selectedObject.Node) == null;
        _entryCopy.Disabled = _entryRemove.Disabled = _module == null || _readOnly || _saving || _entryRow == null;
        RefreshLookTool();
        RefreshOutlineTools();
        RefreshSpawnTools();
        RefreshAreaTools();
        RefreshModuleTools();
    }

    /// <summary>The shown area's object file, opened for editing; null when the area has none or it cannot be read.</summary>
    GffDocument? AreaGit()
    {
        if (_module == null || _area?.Git == null) return null;
        try { return _module.Gff(_area.Git); }
        catch (Exception e) when (e is GffFormatException or IOException) { return null; }
    }

    // ---- keeping the lists in step with the data ----

    /// <summary>
    /// Reads the area's objects again after a change: entries may have come or gone, and with
    /// them each object's place in its list. The selection follows the object's own data.
    /// </summary>
    void ReloadObjects()
    {
        if (AreaGit() is not { } git) { Stage.RefreshObjects(); return; }
        var fresh = AreaObjects.Read(git);
        bool same = fresh.Count == _objects.Count;
        for (int i = 0; same && i < fresh.Count; i++) same = ReferenceEquals(fresh[i].Node, _objects[i].Node);
        if (same) { Stage.RefreshObjects(); return; }

        var keep = _selectedObject == null ? null : fresh.FirstOrDefault(o => ReferenceEquals(o.Node, _selectedObject.Node));
        bool lost = _selectedObject != null && keep == null;
        _objects = fresh;
        _selectedObject = keep;
        Stage.SetObjects(_objects, keep);
        // The object whose fields were shown is gone: the area's own fields take their place.
        if (lost && _area?.Are != null) ShowResource(_area.Are, _area.ResRef + ".are");
    }

    void SelectNode(GffStruct node)
    {
        if (_objects.FirstOrDefault(o => ReferenceEquals(o.Node, node)) is { } o) SelectObject(o, look: false);
    }

    string ObjectLabel(string action, AreaObject o) => action + "\t" + (o.Tag.Length > 0 ? o.Tag : $"{KindOne(o.Kind)} [{o.Index}]");

    // ---- adding, copying, deleting, turning ----

    /// <summary>Where a new object goes: the ground in the middle of the view.</summary>
    Vector3 NewSpot() => Stage.Ground(Stage.ScreenCentre, 0) ?? default;

    void AddWaypoint()
    {
        if (_readOnly || _saving || AreaGit() is not { } git) return;
        var at = NewSpot();
        string tag = ObjectEdit.FreeTag(_objects, "WP_");
        var (command, node) = ObjectEdit.NewWaypoint(git, at.X, at.Y, at.Z, tag, "Add waypoint\t" + tag);
        _history.Do(command);
        SelectNode(node);
        _status.Text = F("Added waypoint {0}. Drag its marker to where it belongs. Not saved yet.", tag);
    }

    void DuplicateSelected()
    {
        if (_readOnly || _saving || _selectedObject is not { } o || AreaGit() is not { } git) return;
        var (command, copy) = ObjectEdit.Duplicate(git, o, CopyOffset, 0, ObjectLabel("Duplicate object", o));
        _history.Do(command);
        SelectNode(copy);
        _status.Text = T("Duplicated: the copy is selected, one metre east of the original. Not saved yet.");
    }

    void DeleteSelected()
    {
        if (_readOnly || _saving || _selectedObject is not { } o || AreaGit() is not { } git) return;
        string name = ObjectText(o);
        _history.Do(ObjectEdit.Delete(git, o, ObjectLabel("Delete object", o)));
        _status.Text = F("Deleted {0}. Undo brings it back. Not saved yet.", name);
    }

    void TurnSelected(float by)
    {
        if (_readOnly || _saving || _selectedObject is not { } o || ObjectEdit.Facing(o.Node) is not { } facing) return;
        if (ObjectEdit.Face(o.Node, facing + by, ObjectLabel("Turn object", o)) is not { } command) return;
        _history.Do(command);
        float degrees = Mathf.RadToDeg(ObjectEdit.Facing(o.Node) ?? 0);
        _status.Text = F("Now facing {0} degrees. Not saved yet.", MathF.Round(degrees < 0 ? degrees + 360 : degrees));
    }

    // ---- dragging an object across the ground ----

    /// <summary>The left button went down in the view: a marker under it may be dragged.</summary>
    void BeginPress(Vector2 at)
    {
        _dragMoved = false;
        _dragging = _readOnly || _saving ? null : Stage.Pick(at);
    }

    /// <summary>The mouse moved with the left button down. True when it is moving an object.</summary>
    bool Drag(Vector2 from, Vector2 to)
    {
        if (_dragging is not { } o) return false;
        if (!_dragMoved)
        {
            if (from.DistanceTo(to) < 5) return false;
            _dragMoved = true;
            if (_selectedObject != o) SelectObject(o, look: false);
            // The marker was taken hold of somewhere above the object's foot: that offset is kept, so it does not jump.
            var held = Stage.Ground(from, o.Z);
            _dragOffset = held is { } h ? new Vector3(o.X - h.X, o.Y - h.Y, o.Z - h.Z) : default;
        }
        if (Stage.Ground(to, o.Z) is not { } ground) return true;
        _dragTo = ground + _dragOffset;
        Stage.ShowMoving(o, _dragTo);
        _status.Text = F("Moving to {0}, {1}, {2}. Release to put it there; Esc leaves it where it was.", Metres(_dragTo.X), Metres(_dragTo.Y), Metres(_dragTo.Z));
        return true;
    }

    /// <summary>The left button came up. True when that ended a drag, which is then not a click.</summary>
    bool EndPress()
    {
        var o = _dragging;
        bool moved = _dragMoved;
        _dragging = null;
        _dragMoved = false;
        if (o == null || !moved) return false;
        Stage.ShowMoving(null);
        _history.Do(ObjectEdit.Move(o, _dragTo.X, _dragTo.Y, _dragTo.Z, ObjectLabel("Move object", o)));
        _status.Text = F("Moved to {0}, {1}, {2}. Not saved yet.", Metres(_dragTo.X), Metres(_dragTo.Y), Metres(_dragTo.Z));
        return true;
    }

    /// <summary>A length to the centimetre, without the minus sign a rounded-away negative would leave.</summary>
    static string Metres(float v) => (MathF.Round(v, 2) + 0f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Gives up a drag under way. True when there was one.</summary>
    bool CancelDrag()
    {
        if (_dragging == null || !_dragMoved) return false;
        _dragging = null;
        _dragMoved = false;
        Stage.ShowMoving(null);
        _status.Text = T("Left where it was.");
        return true;
    }

    // ---- list entries in the property panel ----

    void DuplicateEntry()
    {
        if (_readOnly || _saving || _entryRow is not { Entry: { } entry, Owner: { } owner } row) return;
        int at = owner.GetList(row.ListField).FindIndex(e => ReferenceEquals(e, entry));
        if (at < 0) return;
        _history.Do(new InsertStructCommand(owner, row.ListField, at + 1, entry.Clone(), "Duplicate list entry\t" + row.ListField));
        _status.Text = F("Added a copy to {0}. Not saved yet.", row.ListField);
    }

    void RemoveEntry()
    {
        if (_readOnly || _saving || _entryRow is not { Entry: { } entry, Owner: { } owner } row) return;
        _history.Do(new RemoveStructCommand(owner, row.ListField, entry, "Remove list entry\t" + row.ListField));
        _status.Text = F("Removed an entry from {0}. Undo brings it back. Not saved yet.", row.ListField);
    }

    /// <summary>
    /// Shows the fields again when an entry or a field came or went, opening what was open.
    /// Rows are addressed by their place under their parent, which is how the tree was built.
    /// </summary>
    void ReshowIfStale()
    {
        if (_shownNode == null || !_stale.Any(check => check())) return;
        var open = new List<int[]>();
        void Collect(TreeItem item, int[] path)
        {
            int i = 0;
            foreach (var child in item.GetChildren())
            {
                int[] at = [.. path, i++];
                if (child.Collapsed || child.GetChildCount() == 0 || _lazy.ContainsKey(child.GetInstanceId())) continue;
                open.Add(at);
                Collect(child, at);
            }
        }
        if (_properties.GetRoot() is { } root) Collect(root, []);
        var blueprint = _blueprint;
        ShowStruct(_shownTitle, _shownNode);
        _blueprint = blueprint;
        foreach (var path in open)
        {
            var item = _properties.GetRoot();
            foreach (int i in path) item = item != null && i < item.GetChildCount() ? item.GetChild(i) : null;
            if (item == null) continue;
            item.Collapsed = false;
            Expanded(item);
        }
    }

    // ---- development runs ----

    /// <summary>Development: the object buttons, by name. False when the button is disabled or there is none.</summary>
    public bool DevObjectTool(string name)
    {
        var button = name switch
        {
            "waypoint" => _addWaypoint,
            "place" => _place,
            "copy-blueprint" => _copyBlueprint,
            "duplicate" => _duplicate,
            "delete" => _delete,
            "left" => _turnLeft,
            "right" => _turnRight,
            "draw" => _drawOutline,
            "add-corner" => _addPoint,
            "remove-corner" => _removePoint,
            "add-spawn" => _addSpawn,
            "remove-spawn" => _removeSpawn,
            "entry-copy" => _entryCopy,
            "entry-remove" => _entryRemove,
            _ => null,
        };
        if (button == null || button.Disabled) return false;
        button.EmitSignal(BaseButton.SignalName.Pressed);
        return true;
    }

    /// <summary>Development: shows a resource of the module by file name, as picking it in the list does.</summary>
    public bool DevShowResource(string fileName)
    {
        if (_module?.Archive.Items.FirstOrDefault(i => $"{i.Name}.{ResType.Extension(i.Type)}".Equals(fileName, StringComparison.OrdinalIgnoreCase)) is not { } item) return false;
        ShowResource(item, fileName.ToLowerInvariant());
        return true;
    }

    /// <summary>Development: opens a top-level list of what is shown and selects one of its entries.</summary>
    public bool DevSelectEntry(string listField, int index)
    {
        foreach (var (id, row) in _rows.ToList())
        {
            if (row.Label != listField || row.Node == null || InstanceFromId(id) is not TreeItem item || item.GetParent() != _properties.GetRoot()) continue;
            item.Collapsed = false;
            Expanded(item);
            if (index >= item.GetChildCount()) return false;
            var entry = item.GetChild(index);
            entry.Select(0);
            _properties.ScrollToItem(entry);
            _rows.TryGetValue(entry.GetInstanceId(), out var picked);
            _entryRow = picked is { Entry: not null, Owner: not null } ? picked : null;
            RefreshObjectTools();
            return _entryRow != null;
        }
        return false;
    }

    public IReadOnlyList<AreaObject> DevObjects => _objects;

    public void DevSelect(AreaObject o) => SelectObject(o, look: true);

    public void DevRedo() => _history.Redo();
}
