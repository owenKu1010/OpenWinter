using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

// The spawn points of the selected encounter: where its creatures appear. They show in the
// view as cones, are dragged over the ground like an outline's corners, and are added and
// removed with two buttons.
public partial class EditorScreen
{
    Button _addSpawn = null!, _removeSpawn = null!;

    /// <summary>The chosen spawn point of the selected encounter; null for none.</summary>
    int? _spawn;
    int? _dragSpawn;
    bool _spawnMoved;
    Vector3 _spawnTo;

    void SpawnTools(Container grid)
    {
        _addSpawn = Tool(grid, "Add spawn point", AddSpawn, "Gives the selected encounter another place for its creatures to appear, in the middle of the view. Drag its cone to where it belongs.");
        _removeSpawn = Tool(grid, "Remove spawn point", RemoveSpawn, "Takes the chosen spawn point out of the encounter. With none left, its creatures appear inside the outline.");
    }

    AreaObject? Spawning => _selectedObject is { } o && SpawnPointEdit.Has(o.Kind) ? o : null;

    void RefreshSpawnTools()
    {
        bool can = _module != null && !_readOnly && !_saving && Spawning != null && _draft == null;
        int count = Spawning == null ? 0 : SpawnPointEdit.Points(Spawning).Count;
        if (_spawn >= count || Spawning == null) _spawn = null;
        _addSpawn.Disabled = !can;
        _removeSpawn.Disabled = !can || _spawn == null;
        Stage.ActiveSpawn = _spawn;
    }

    void DropSpawnState()
    {
        _spawn = null;
        _dragSpawn = null;
    }

    void AddSpawn()
    {
        if (_readOnly || _saving || Spawning is not { } o) return;
        var at = Stage.Ground(Stage.ScreenCentre, o.Z) ?? new Vector3(o.X, o.Y, o.Z);
        if (SpawnPointEdit.Add(o, at.X, at.Y, at.Z, ObjectLabel("Add spawn point", o)) is not { } command) return;
        _history.Do(command);
        _spawn = SpawnPointEdit.Points(o).Count - 1;
        _point = null;
        RefreshObjectTools();
        _status.Text = F("Added spawn point {0} in the middle of the view. Drag its cone to where it belongs. Not saved yet.", _spawn + 1);
    }

    void RemoveSpawn()
    {
        if (_readOnly || _saving || Spawning is not { } o || _spawn is not { } index) return;
        if (SpawnPointEdit.Remove(o, index, ObjectLabel("Remove spawn point", o)) is not { } command) return;
        _history.Do(command);
        _spawn = null;
        RefreshObjectTools();
        _status.Text = T("Removed the spawn point. Undo brings it back. Not saved yet.");
    }

    /// <summary>The left button went down: a spawn point of the selected encounter under it is taken hold of.</summary>
    bool BeginSpawnPress(Vector2 at)
    {
        _dragSpawn = null;
        _spawnMoved = false;
        if (_readOnly || _saving || Spawning == null || Stage.PickSpawn(at) is not { } index) return false;
        _dragSpawn = _spawn = index;
        _point = null;
        RefreshObjectTools();
        return true;
    }

    bool DragSpawn(Vector2 from, Vector2 to)
    {
        if (_dragSpawn is not { } index || Spawning is not { } o) return false;
        if (!_spawnMoved && from.DistanceTo(to) < 5) return true;
        _spawnMoved = true;
        if (Stage.Ground(to, SpawnPointEdit.Points(o)[index].Z) is not { } ground) return true;
        _spawnTo = ground;
        Stage.ShowSpawnMoving(index, ground);
        _status.Text = F("Spawn point {0} to {1}, {2}, {3}. Release to put it there; Esc leaves it where it was.", index + 1, Metres(ground.X), Metres(ground.Y), Metres(ground.Z));
        return true;
    }

    /// <summary>The left button came up. True when a spawn point was held, which is then not a click on anything else.</summary>
    bool EndSpawnPress()
    {
        if (_dragSpawn is not { } index) return false;
        bool moved = _spawnMoved;
        _dragSpawn = null;
        _spawnMoved = false;
        if (!moved || Spawning is not { } o)
        {
            _status.Text = F("Spawn point {0} of {1} is chosen. Drag it, or use Remove spawn point.", index + 1, Spawning == null ? 0 : SpawnPointEdit.Points(Spawning).Count);
            return true;
        }
        Stage.ShowSpawnMoving(null);
        if (SpawnPointEdit.Move(o, index, _spawnTo.X, _spawnTo.Y, _spawnTo.Z, ObjectLabel("Move spawn point", o)) is { } command) _history.Do(command);
        _status.Text = F("Spawn point {0} moved to {1}, {2}, {3}. Not saved yet.", index + 1, Metres(_spawnTo.X), Metres(_spawnTo.Y), Metres(_spawnTo.Z));
        return true;
    }

    bool CancelSpawnDrag()
    {
        if (_dragSpawn == null || !_spawnMoved) return false;
        _dragSpawn = null;
        _spawnMoved = false;
        Stage.ShowSpawnMoving(null);
        _status.Text = T("Left where it was.");
        return true;
    }

    // ---- development runs ----

    public int? DevSpawn => _spawn;
}
