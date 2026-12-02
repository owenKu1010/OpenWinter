using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

// The outline of the selected trigger or encounter: its corners show as handles that are
// dragged over the ground, corners are added and removed, and a whole new outline is drawn
// by clicking its corners in order.
public partial class EditorScreen
{
    Button _drawOutline = null!, _addPoint = null!, _removePoint = null!;

    /// <summary>The corner of the selected object's outline that is chosen; null for none.</summary>
    int? _point;
    int? _dragPoint;
    bool _pointMoved;
    Vector3 _pointTo;
    /// <summary>The corners clicked so far while an outline is being drawn; null when none is.</summary>
    List<Vector3>? _draft;

    void OutlineTools(Container grid)
    {
        _drawOutline = Tool(grid, "Draw outline", ToggleDraft, "Draws the selected trigger's or encounter's outline anew: click its corners on the ground in order, then Enter or a double click. Esc gives it up.");
        _addPoint = Tool(grid, "Add corner", AddPoint, "Adds a corner to the outline, halfway to the next one after the chosen corner.");
        _removePoint = Tool(grid, "Remove corner", RemovePoint, "Takes the chosen corner out of the outline. An outline keeps at least three.");
    }

    AreaObject? Outlined => _selectedObject is { } o && OutlineEdit.Has(o.Kind) ? o : null;

    void RefreshOutlineTools()
    {
        bool can = _module != null && !_readOnly && !_saving && Outlined != null;
        int corners = Outlined?.Outline().Count ?? 0;
        if (_point >= corners || Outlined == null) _point = null;
        if (Outlined == null && _draft != null) EndDraft();
        _drawOutline.Disabled = !can;
        _drawOutline.Text = T(_draft != null ? "Finish outline" : "Draw outline");
        _addPoint.Disabled = !can || corners == 0 || _draft != null;
        _removePoint.Disabled = !can || _point == null || corners <= OutlineEdit.FewestPoints || _draft != null;
        Stage.ActivePoint = _point;
    }

    /// <summary>Another object is selected, or none: its corner and any outline being drawn are let go.</summary>
    void DropOutlineState()
    {
        _point = null;
        _dragPoint = null;
        EndDraft();
        DropSpawnState();
    }

    // ---- corners ----

    void AddPoint()
    {
        if (_readOnly || _saving || Outlined is not { } o) return;
        var outline = o.Outline();
        if (outline.Count == 0) return;
        int after = _point ?? outline.Count - 1;
        var a = outline[after];
        var b = outline[(after + 1) % outline.Count];
        if (OutlineEdit.InsertPoint(o, after + 1, (a.X + b.X) / 2, (a.Y + b.Y) / 2, (a.Z + b.Z) / 2, ObjectLabel("Add outline point", o)) is not { } command) return;
        _history.Do(command);
        _point = after + 1;
        RefreshOutlineTools();
        _status.Text = T("Added a corner halfway to the next one. Drag it to where it belongs. Not saved yet.");
    }

    void RemovePoint()
    {
        if (_readOnly || _saving || Outlined is not { } o || _point is not { } index) return;
        if (OutlineEdit.RemovePoint(o, index, ObjectLabel("Remove outline point", o)) is not { } command) return;
        _history.Do(command);
        _point = null;
        RefreshOutlineTools();
        _status.Text = T("Removed the corner. Undo brings it back. Not saved yet.");
    }

    /// <summary>The left button went down: a corner of the selected outline under it is taken hold of.</summary>
    bool BeginPointPress(Vector2 at)
    {
        _dragPoint = null;
        _pointMoved = false;
        if (_readOnly || _saving || Outlined == null) return false;
        // A spawn point as near the click as a corner is the one meant: its cone stands above the outline.
        float spawnAt = Stage.PickSpawn(at) != null ? Stage.PickDistance : float.MaxValue;
        if (Stage.PickPoint(at) is not { } index || spawnAt <= Stage.PickDistance) return false;
        _dragPoint = _point = index;
        _spawn = null;
        RefreshObjectTools();
        return true;
    }

    bool DragPoint(Vector2 from, Vector2 to)
    {
        if (_dragPoint is not { } index || Outlined is not { } o) return false;
        if (!_pointMoved && from.DistanceTo(to) < 5) return true;
        _pointMoved = true;
        var was = o.Outline()[index];
        if (Stage.Ground(to, was.Z) is not { } ground) return true;
        _pointTo = ground;
        Stage.ShowPointMoving(index, ground);
        _status.Text = F("Corner {0} to {1}, {2}, {3}. Release to put it there; Esc leaves it where it was.", index + 1, Metres(ground.X), Metres(ground.Y), Metres(ground.Z));
        return true;
    }

    /// <summary>The left button came up. True when a corner was held, which is then not a click on anything else.</summary>
    bool EndPointPress()
    {
        if (_dragPoint is not { } index) return false;
        bool moved = _pointMoved;
        _dragPoint = null;
        _pointMoved = false;
        if (!moved || Outlined is not { } o)
        {
            _status.Text = F("Corner {0} of {1} is chosen. Drag it, or use Add corner and Remove corner.", index + 1, Outlined?.Outline().Count ?? 0);
            return true;
        }
        Stage.ShowPointMoving(null);
        if (OutlineEdit.MovePoint(o, index, _pointTo.X, _pointTo.Y, _pointTo.Z, ObjectLabel("Move outline point", o)) is { } command) _history.Do(command);
        _status.Text = F("Corner {0} moved to {1}, {2}, {3}. Not saved yet.", index + 1, Metres(_pointTo.X), Metres(_pointTo.Y), Metres(_pointTo.Z));
        return true;
    }

    bool CancelPointDrag()
    {
        if (_dragPoint == null || !_pointMoved) return false;
        _dragPoint = null;
        _pointMoved = false;
        Stage.ShowPointMoving(null);
        _status.Text = T("Left where it was.");
        return true;
    }

    // ---- drawing a new outline ----

    void ToggleDraft()
    {
        if (_draft != null) { FinishDraft(); return; }
        if (_readOnly || _saving || Outlined == null) return;
        _draft = [];
        _point = null;
        Stage.SetDraft(_draft, null);
        RefreshOutlineTools();
        _status.Text = T("Drawing an outline: click its corners on the ground in order. Enter or a double click finishes, Backspace takes the last corner back, Esc gives it up.");
    }

    void EndDraft()
    {
        if (_draft == null) return;
        _draft = null;
        Stage.SetDraft(null, null);
    }

    bool CancelDraft()
    {
        if (_draft == null) return false;
        EndDraft();
        RefreshOutlineTools();
        _status.Text = T("The outline was left as it was.");
        return true;
    }

    void DraftClick(Vector2 at)
    {
        if (_draft == null || Outlined is not { } o || Stage.Ground(at, o.Z) is not { } ground) return;
        _draft.Add(ground);
        Stage.SetDraft(_draft, null);
        _status.Text = F("{0} corners so far. Enter or a double click finishes; Backspace takes the last one back.", _draft.Count);
    }

    void DraftHover(Vector2 at)
    {
        if (_draft == null || Outlined is not { } o) return;
        Stage.SetDraft(_draft, Stage.Ground(at, o.Z));
    }

    bool DraftBack()
    {
        if (_draft == null) return false;
        if (_draft.Count > 0) _draft.RemoveAt(_draft.Count - 1);
        Stage.SetDraft(_draft, null);
        _status.Text = F("{0} corners so far. Enter or a double click finishes; Backspace takes the last one back.", _draft.Count);
        return true;
    }

    bool FinishDraft()
    {
        if (_draft == null) return false;
        if (Outlined is not { } o) { CancelDraft(); return true; }
        if (_draft.Count < OutlineEdit.FewestPoints)
        {
            _status.Text = F("An outline needs at least three corners; {0} so far. Esc gives it up.", _draft.Count);
            return true;
        }
        var points = _draft.Select(p => (p.X, p.Y, p.Z)).ToList();
        EndDraft();
        if (OutlineEdit.Replace(o, points, ObjectLabel("Draw outline", o)) is { } command) _history.Do(command);
        RefreshOutlineTools();
        _status.Text = F("The outline now has {0} corners. Not saved yet.", points.Count);
        return true;
    }

    // ---- development runs ----

    public int? DevPoint => _point;
    public bool DevDrafting => _draft != null;
}
