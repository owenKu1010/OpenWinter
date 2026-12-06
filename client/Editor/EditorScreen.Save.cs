using OpenWinter.Aurora.Resources;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

// Saving, and leaving with changes not saved.
public partial class EditorScreen
{
    bool _saving, _quietShow;

    /// <summary>Raised on the main thread when a save has finished; true when the file was written.</summary>
    public event Action<bool>? Saved;

    public bool Dirty => _dirty;

    /// <summary>
    /// Writes the changes into the module file. The 3D view lets go of the file first and is
    /// built again afterwards; the edit history stays. <paramref name="then"/> runs only after
    /// a save that worked.
    /// </summary>
    void Save(Action? then = null)
    {
        if (_module == null || _saving || _readOnly) return;
        if (!StoreDrafts()) return; // what is typed in scripts goes into the module first
        if (!_dirty) { then?.Invoke(); return; }
        _saving = true;
        _save.Disabled = true;
        var busy = EditorModal.Show(this, "Saving", T("Writing the module, then reading it back to check every resource…"));
        _status.Text = T("Saving…");
        Stage.Release(); // the view holds the module file open; a save replaces that file

        var module = _module;
        var paths = Paths;
        string path = ModulePath;
        _ = Task.Run(() =>
        {
            SaveResult? result = null;
            string? error = null, leftover = null;
            int changed = 0;
            try
            {
                changed = module.ChangedItems().Count;
                result = module.Save();
            }
            catch (SaveException e) { error = e.Message; leftover = e.Leftover; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or GffFormatException or ErfFormatException) { error = e.Message; }

            var rm = OpenResources(paths, path);
            ModuleIndex? index = null;
            if (result != null)
            {
                // The saved file's resources are new objects: the lists are read again from them.
                try { index = ModuleIndex.Build(module, Talk(rm)); }
                catch (Exception e) when (e is IOException or InvalidDataException or GffFormatException or ErfFormatException) { error = e.Message; }
            }
            return (result, error, leftover, changed, rm, index);
        }).ContinueWith(t => Callable.From(() =>
        {
            var (result, error, leftover, changed, rm, index) = t.IsCompletedSuccessfully ? t.Result : (null, t.Exception?.GetBaseException().Message, null, 0, null, null);
            if (!IsInsideTree()) { rm?.Dispose(); return; }
            if (IsInstanceValid(busy)) busy.QueueFree();
            if (rm != null) Stage.Use(rm);
            if (index != null)
            {
                _index = index;
                if (index.Name.Length > 0) _title.Text = index.Name;
                FillBrowser();
            }
            _dirty = module.Changed;
            // The same area again, camera and selection where they were.
            if (_area != null && (_index?.Areas.FirstOrDefault(a => a.ResRef == _area.ResRef) ?? _area) is { } area)
            {
                _quietShow = true;
                ShowArea(area, keepCamera: true);
            }
            _saving = false;
            RefreshChips();

            bool ok = result != null && error == null;
            if (ok)
            {
                _status.Text = result!.Backup != null
                    ? F("Saved: {0} resources changed. The file as it was before is kept at {1}", changed, result.Backup)
                    : F("Saved: {0} resources changed.", changed);
            }
            else
            {
                string message = F("Not saved: {0}", T(error ?? "")) + (leftover != null ? " " + F("What was written is left at {0}", leftover) : "");
                _status.Text = message;
                EditorModal.Show(this, "Not saved", message + "\n\n" + T("The module file is as it was. Your changes are still here; you can try again."), ("OK", null));
            }
            Saved?.Invoke(ok);
            if (ok) then?.Invoke();
        }).CallDeferred());
    }

    // ---- leaving ----

    void Close() => LeaveAsking(() => Closed?.Invoke());

    Button _play = null!, _playHere = null!;

    /// <summary>
    /// Plays the module in the game, first warning of hak files or a talk table not on this
    /// computer and, when the play starts at the module's start, of a start that is not there.
    /// </summary>
    void TestPlay(bool here)
    {
        if (_module == null || _saving || Play == null || (_leaving != null && IsInstanceValid(_leaving))) return;
        var warnings = new List<string>();
        var addOns = MissingAddOns();
        if (addOns.Count > 0) warnings.Add(F("Not on this computer: {0}. What they hold will be absent from the game.", string.Join(", ", addOns)));
        if (!here) warnings.AddRange(StartProblems());
        GD.Print($"[editor] before play: {string.Join(" / ", warnings)}");
        if (warnings.Count == 0) { PlayNow(here); return; }
        _leaving = EditorModal.Show(this, "Test play", string.Join("\n\n", warnings), ("Play anyway", () => PlayNow(here)), ("Cancel", null));
    }

    /// <summary>
    /// The game reads the saved file, so changes not saved are saved first (or the play is
    /// called off). The editor is set aside while the game runs and comes back as it was.
    /// </summary>
    void PlayNow(bool here)
    {
        if (_module == null || _saving || Play == null) return;
        if (here && _area?.Are == null) { _status.Text = T("Show an area first."); return; }
        ArmDebugger();
        string path = ModulePath;
        string? area = _area?.ResRef;
        var spot = here ? Stage.Ground(Stage.ScreenCentre, 0) : null;
        void Go()
        {
            if (_dirty || DraftsPending) return; // a save that failed leaves the module changed: no play
            if (!here) { Play?.Invoke(path, path); return; }
            if (spot is not { } at) { _status.Text = T("The middle of the view is not on the area's ground: turn the camera toward it."); return; }
            string copy = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "OpenWinter-play", System.IO.Path.GetFileName(path));
            try { PlayCopy.Write(path, copy, area!, at.X, at.Y, at.Z); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ErfFormatException)
            { _status.Text = F("Could not write the copy to play: {0}", e.Message); return; }
            Play?.Invoke(copy, path);
        }
        if (!_dirty && !DraftsPending) { Go(); return; }
        if (_readOnly) return;
        _leaving = EditorModal.Show(this, "Test play", T("The game plays the module as it is saved, so the changes are saved first. The editor comes back as it was when the game ends."),
            ("Save and play", () => Save(Go)), ("Cancel", null));
    }

    public void DevTestPlay(bool here = false) => TestPlay(here);
    public bool DevCanUndo => _history.CanUndo;

    /// <summary>Put back after a test play: the same area, camera, panels and Undo history.</summary>
    public void BackFromPlay()
    {
        Stage.TakeCamera();
        _status.Text = T("Back from the game: the editor is as it was, Undo included.");
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) LeaveAsking(() => GetTree().Quit());
    }

    EditorModal? _leaving;

    /// <summary>Runs <paramref name="leave"/>, after asking what to do with changes not saved.</summary>
    void LeaveAsking(Action leave)
    {
        if (_saving || (_leaving != null && IsInstanceValid(_leaving))) return;
        if (!_dirty && !DraftsPending) { leave(); return; }
        _leaving = EditorModal.Show(this, "Unsaved changes", T("This module has changes that are not saved. Leaving without saving loses them."),
            ("Save", () => Save(leave)), ("Discard changes", leave), ("Cancel", null));
    }

    // ---- development runs ----

    /// <summary>Development: types a value into a top-level field of what is shown and applies it. False when there is no such field.</summary>
    public bool DevEdit(string label, string text)
    {
        foreach (var (id, row) in _rows)
        {
            if (row.Label != label || row.Node == null || InstanceFromId(id) is not TreeItem item || item.GetParent() != _properties.GetRoot()) continue;
            item.Select(0);
            _properties.ScrollToItem(item);
            BeginEdit(row, null);
            _editText.Text = text;
            RefreshEditVerdict();
            Apply();
            return true;
        }
        return false;
    }

    /// <summary>Development: the first marked object of the shown area, by preference one that has no model of its own.</summary>
    public AreaObject? DevObject() =>
        _objects.FirstOrDefault(o => o.Kind is AreaObjectKind.Waypoint or AreaObjectKind.Creature or AreaObjectKind.Trigger) ?? _objects.FirstOrDefault();

    public AreaObject? DevSelected => _selectedObject;

    public void DevSave() => Save();

    /// <summary>Development: the question or notice now over the editor, if any.</summary>
    public EditorModal? DevModal => GetChildren().OfType<EditorModal>().LastOrDefault(m => !m.IsQueuedForDeletion());

    public bool DevReadOnly => _readOnly;

    public void DevClose() => Close();

    public void DevUndo() => _history.Undo();
}
