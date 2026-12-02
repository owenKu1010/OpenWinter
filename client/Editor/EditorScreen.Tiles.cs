using OpenWinter.Aurora.Resources;
using OpenWinter.Client.UI.Kit;
using static OpenWinter.Client.UI.Kit.UiLanguage;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using OpenWinter.Editor.Tiles;
using Godot;
using TileMap = OpenWinter.Editor.Tiles.TileMap;

namespace OpenWinter.Client.Editor;

/// <summary>
/// Painting an area's ground. The user never chooses tiles: a brush says what the ground is
/// to be (a terrain or a level at a corner where cells meet, a road or a wall along an edge,
/// a feature on a cell), and the tiles that show it are found. A drag is one change, undone
/// in one step; the view shows it as it grows.
/// </summary>
public partial class EditorScreen
{
    enum BrushKind { Terrain, Crosser, Level, Feature, Vary }

    sealed record Brush(BrushKind Kind, string Name = "", int By = 0, TileGroup? Group = null);

    /// <summary>Where a brush acts: a corner of the grid, an edge of a cell (0 top, 1 right, 2 bottom, 3 left), or a cell.</summary>
    readonly record struct GroundSpot(BrushKind Kind, int X, int Y, int Edge, int Turns);

    readonly Dictionary<string, (Tileset Set, TileSolver Solver)?> _tilesets = new(StringComparer.OrdinalIgnoreCase);
    Tileset? _tileset;
    TileSolver? _solver;
    TileMap? _tiles;
    string _brushesFor = "\0";

    bool _ground;
    Brush? _brush;
    int _featureTurns;
    GroundSpot? _hover;
    List<GroundSpot> _strokeSpots = [];
    TileStroke? _pending;
    bool _stroking;

    Control _objectsPart = null!, _groundPart = null!;
    Tree _brushTree = null!;
    Label _brushHint = null!;
    Button _turnFeature = null!;
    CheckButton _groundToggle = null!;
    readonly Dictionary<ulong, Brush> _brushPick = new();

    // ---- layout ----

    CheckButton GroundToggle()
    {
        _groundToggle = new CheckButton
        {
            Text = "Ground", FocusMode = FocusModeEnum.None,
            TooltipText = "Paint the area's ground: terrain, height, roads and walls, features. While on, clicks in the view paint; objects are not picked.",
        };
        _groundToggle.Toggled += SetGround;
        return _groundToggle;
    }

    Control GroundPanel()
    {
        var col = Ui.VBox(Palette.Space2);
        col.SizeFlagsVertical = SizeFlags.ExpandFill;
        col.SizeFlagsStretchRatio = 3;
        col.Visible = false;
        col.AddChild(Ui.Section("Ground brushes"));
        _brushTree = MakeTree(1);
        _brushTree.ItemSelected += () =>
        {
            if (_brushTree.GetSelected() is { } item && _brushPick.TryGetValue(item.GetInstanceId(), out var brush)) ChooseBrush(brush);
        };
        col.AddChild(_brushTree);
        _brushHint = Data(Ui.Text("", Ui.TextStyle.Small, Palette.TextSecondary));
        _brushHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _brushHint.CustomMinimumSize = new Vector2(0, 54);
        col.AddChild(_brushHint);
        var row = Ui.HBox(6);
        _turnFeature = Tool(row, "Turn feature", () => TurnFeature(1), "Turns the feature to be placed a quarter turn. Q and E");
        col.AddChild(row);
        _groundPart = col;
        return col;
    }

    // ---- the shown area's ground ----

    (Tileset Set, TileSolver Solver)? TilesetOf(string name)
    {
        if (name.Length == 0) return null;
        if (_tilesets.TryGetValue(name, out var had)) return had;
        (Tileset, TileSolver)? made = null;
        try
        {
            if (Stage.Read(rm => rm.Read(name.ToLowerInvariant(), ResType.Set)) is { } bytes)
            {
                var set = Tileset.Parse(bytes, name);
                if (set.Tiles.Count > 0) made = (set, new TileSolver(set));
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ObjectDisposedException) { GD.PrintErr($"[editor] {name}.set: {e.Message}"); }
        // Not remembered while the resources are closed (a save is under way): asked again later.
        if (made != null || Stage.Read(_ => true)) _tilesets[name] = made;
        return made;
    }

    /// <summary>
    /// Reads the shown area's ground from the editor's data and brings the view in line with
    /// it: after an edit, an undo, or the area being built from the file, which lacks unsaved changes.
    /// </summary>
    void RefreshGround()
    {
        if (_stroking) return;
        _tiles = null;
        _tileset = null;
        _solver = null;
        if (_module != null && _area?.Are != null && TilesetOf(_area.Tileset) is var (set, solver))
        {
            try
            {
                _tiles = TileMap.Read(_module.Gff(_area.Are), set);
                _tileset = set;
                _solver = solver;
            }
            catch (Exception e) when (e is GffFormatException or IOException) { GD.PrintErr($"[editor] {_area.ResRef}.are: {e.Message}"); }
        }
        if (!ReshowIfResized() && _tiles != null && !Stage.Shows(_tiles.Cells)) Stage.Retile(_tiles.Cells);
        if (_ground) FillBrushes();
        MarkGround(null);
    }

    void SetGround(bool on)
    {
        if (_ground == on) return;
        CancelStroke();
        _ground = on;
        _objectsPart.Visible = !on;
        _groundPart.Visible = on;
        if (_groundToggle.ButtonPressed != on) _groundToggle.SetPressedNoSignal(on);
        MarkGround(null);
        if (!on) { _status.Text = T("Ground painting is off: clicks pick objects again."); return; }
        CancelDraft();
        RefreshGround();
        _status.Text = _tiles == null ? T("This area's ground cannot be painted: its tileset or its tile list could not be read.")
            : _readOnly ? T("This module is opened to look at only: the brushes show where they would act, but change nothing.")
            : T("Choose a brush on the left, then click or drag in the view. Every drag is one change; Ctrl+Z takes it back.");
    }

    void FillBrushes()
    {
        string key = _tileset == null ? "" : _tileset.Name.ToLowerInvariant();
        if (key == _brushesFor) return;
        _brushesFor = key;
        _brushTree.Clear();
        _brushPick.Clear();
        _brush = null;
        var root = _brushTree.CreateItem();
        if (_tileset is not { } set)
        {
            var none = _brushTree.CreateItem(root);
            none.SetText(0, T("No tileset could be read for this area."));
            none.SetSelectable(0, false);
            none.SetCustomColor(0, Palette.TextMuted);
            RefreshBrushHint();
            return;
        }
        TreeItem Add(TreeItem head, string text, Brush brush)
        {
            var item = _brushTree.CreateItem(head);
            item.SetText(0, text);
            _brushPick[item.GetInstanceId()] = brush;
            return item;
        }
        if (set.Terrains.Count > 0)
        {
            var head = Heading(_brushTree, root, F("Terrain ({0})", set.Terrains.Count));
            foreach (var t in set.Terrains) Add(head, set.Spell(t), new Brush(BrushKind.Terrain, t));
        }
        if (set.HasHeight)
        {
            var head = Heading(_brushTree, root, T("Height"));
            Add(head, T("Raise ground"), new Brush(BrushKind.Level, By: 1));
            Add(head, T("Lower ground"), new Brush(BrushKind.Level, By: -1));
        }
        if (set.Crossers.Count > 0)
        {
            var head = Heading(_brushTree, root, F("Along edges ({0})", set.Crossers.Count));
            foreach (var c in set.Crossers) Add(head, set.Spell(c), new Brush(BrushKind.Crosser, c));
            Add(head, T("Remove from edge"), new Brush(BrushKind.Crosser, ""));
        }
        var other = Heading(_brushTree, root, T("Tiles"));
        Add(other, T("Another tile for the same ground"), new Brush(BrushKind.Vary));
        if (set.Groups.Count > 0)
        {
            var head = Heading(_brushTree, root, F("Features ({0})", set.Groups.Count));
            head.Collapsed = set.Groups.Count > 12;
            foreach (var g in set.Groups)
            {
                string name = g.StrRef != 0xFFFFFFFF ? Stage.Read(rm => rm.Talk.Get(g.StrRef)) ?? "" : "";
                if (name.Length == 0) name = g.Name.Length > 0 ? g.Name : $"[{g.Index}]";
                Add(head, g.Rows * g.Columns > 1 ? $"{name}  ·  {g.Columns} × {g.Rows}" : name, new Brush(BrushKind.Feature, name, Group: g));
            }
        }
        RefreshBrushHint();
    }

    void ChooseBrush(Brush brush)
    {
        CancelStroke();
        _brush = brush;
        _featureTurns = 0;
        MarkGround(null);
        RefreshBrushHint();
    }

    void RefreshBrushHint()
    {
        _turnFeature.Disabled = _brush?.Kind != BrushKind.Feature;
        _brushHint.Text = _brush switch
        {
            null => T("No brush is chosen."),
            { Kind: BrushKind.Terrain } b => F("{0}: click or drag over the corners where tiles meet. The tiles around each corner change to show it.", _tileset?.Spell(b.Name) ?? b.Name),
            { Kind: BrushKind.Level, By: > 0 } => T("Raise: each click lifts the corner under the pointer one level."),
            { Kind: BrushKind.Level } => T("Lower: each click lowers the corner under the pointer one level."),
            { Kind: BrushKind.Crosser, Name: "" } => T("Remove: click or drag along tile edges to take away what crosses them."),
            { Kind: BrushKind.Crosser } b => F("{0}: click or drag along tile edges; it runs across each edge marked.", _tileset?.Spell(b.Name) ?? b.Name),
            { Kind: BrushKind.Vary } => T("Each click gives the tile under the pointer another look, where the tileset has more than one for the same ground."),
            var b => F("{0}: click to place it with its lower left tile under the pointer. The ground around changes to meet it.", b.Name),
        };
    }

    void TurnFeature(int by)
    {
        if (_brush?.Kind != BrushKind.Feature) return;
        _featureTurns = (_featureTurns + by) & 3;
        if (_hover is { } h) MarkGround(h with { Turns = _featureTurns });
        _status.Text = F("The feature is turned {0} degrees.", _featureTurns * 90);
    }

    // ---- pointer ----

    /// <summary>Where the brush would act for a point of the screen; null off the area or with no brush.</summary>
    GroundSpot? SpotAt(Vector2 screen)
    {
        if (_brush is not { } brush || _tiles is not { } map || _tileset is not { } set) return null;
        float fallback = map.Cells.Length > 0 ? map.Cells[0].Height * set.Transition : 0;
        if (Stage.Ground(screen, fallback) is not { } p) return null;
        float gx = p.X / 10f, gy = p.Y / 10f;
        if (gx < -0.5f || gy < -0.5f || gx > map.Width + 0.5f || gy > map.Height + 0.5f) return null;
        if (brush.Kind is BrushKind.Terrain or BrushKind.Level)
            return new GroundSpot(brush.Kind, Math.Clamp(Mathf.RoundToInt(gx), 0, map.Width), Math.Clamp(Mathf.RoundToInt(gy), 0, map.Height), 0, 0);
        int x = Math.Clamp(Mathf.FloorToInt(gx), 0, map.Width - 1), y = Math.Clamp(Mathf.FloorToInt(gy), 0, map.Height - 1);
        if (brush.Kind != BrushKind.Crosser) return new GroundSpot(brush.Kind, x, y, 0, _featureTurns);
        float fx = gx - x, fy = gy - y;
        float[] far = [1 - fy, 1 - fx, fy, fx];
        return new GroundSpot(brush.Kind, x, y, Array.IndexOf(far, far.Min()), 0);
    }

    /// <summary>Shows where the brush would act.</summary>
    void MarkGround(GroundSpot? spot)
    {
        _hover = spot;
        var map = _pending?.Map ?? _tiles;
        if (spot is not { } s || map == null || _tileset is not { } set || !_ground) { Stage.SetGroundMark(null); return; }
        Vector3 Corner(int cx, int cy)
        {
            cx = Math.Clamp(cx, 0, map.Width);
            cy = Math.Clamp(cy, 0, map.Height);
            return new Vector3(cx * 10f, cy * 10f, map.Level[map.CornerAt(cx, cy)] * set.Transition);
        }
        var lines = new List<Vector3[]>();
        switch (s.Kind)
        {
            case BrushKind.Terrain or BrushKind.Level:
                var at = Corner(s.X, s.Y);
                lines.Add([at]);
                lines.Add([at + new Vector3(-5, -5, 0), at + new Vector3(5, -5, 0), at + new Vector3(5, 5, 0), at + new Vector3(-5, 5, 0), at + new Vector3(-5, -5, 0)]);
                break;
            case BrushKind.Crosser:
                var (a, b) = s.Edge switch
                {
                    0 => (Corner(s.X, s.Y + 1), Corner(s.X + 1, s.Y + 1)),
                    1 => (Corner(s.X + 1, s.Y), Corner(s.X + 1, s.Y + 1)),
                    2 => (Corner(s.X, s.Y), Corner(s.X + 1, s.Y)),
                    _ => (Corner(s.X, s.Y), Corner(s.X, s.Y + 1)),
                };
                var side = s.Edge is 0 or 2 ? new Vector3(0, 0.4f, 0) : new Vector3(0.4f, 0, 0);
                lines.Add([a + side, b + side, b - side, a - side, a + side]);
                break;
            default:
                int w = 1, h = 1;
                if (_brush?.Group is { } g) (w, h) = (s.Turns & 1) == 0 ? (g.Columns, g.Rows) : (g.Rows, g.Columns);
                lines.Add([Corner(s.X, s.Y), Corner(s.X + w, s.Y), Corner(s.X + w, s.Y + h), Corner(s.X, s.Y + h), Corner(s.X, s.Y)]);
                break;
        }
        Stage.SetGroundMark(lines);
    }

    /// <summary>The view's mouse input while ground painting is on. True when it was the brush's.</summary>
    bool GroundInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } b:
                if (b.Pressed) BeginStroke(b.GlobalPosition);
                else EndStroke();
                return true;
            case InputEventMouseMotion m when !_orbiting && !_panning:
                var spot = SpotAt(m.GlobalPosition);
                if (_stroking && spot is { } s && _brush?.Kind is BrushKind.Terrain or BrushKind.Crosser) Extend(s);
                if (spot != _hover) MarkGround(spot);
                return true;
        }
        return false;
    }

    void BeginStroke(Vector2 at)
    {
        CancelStroke();
        if (_saving || _tiles == null) return;
        if (_brush == null) { _status.Text = T("Choose a brush on the left first."); return; }
        if (_readOnly) { _status.Text = T("This module is opened to look at only."); return; }
        if (SpotAt(at) is not { } spot) return;
        _stroking = true;
        _strokeSpots = [];
        Extend(spot);
    }

    /// <summary>Adds a spot to the stroke under way, if tiles can be found for the whole of it.</summary>
    void Extend(GroundSpot spot)
    {
        if (_tiles == null || _solver == null || _brush is not { } brush || _strokeSpots.Contains(spot)) return;
        var stroke = new TileStroke(_tiles, _solver);
        string? refused = null;
        foreach (var s in _strokeSpots.Append(spot))
            if ((refused = Apply(stroke, _solver, brush, s)) != null) break;
        if (refused == null && !stroke.Solve()) refused = "This tileset has no tiles that would show that here.";
        if (refused != null)
        {
            _status.Text = T(refused);
            return;
        }
        _strokeSpots.Add(spot);
        _pending = stroke;
        Stage.Retile(stroke.Map.Cells);
        int changed = stroke.Changed().Count();
        _status.Text = F("{0} tiles change. Release to keep it; Esc gives it up.", changed);
    }

    /// <summary>What a brush asks for at a spot, put to a stroke. A sentence when it cannot be asked for there.</summary>
    static string? Apply(TileStroke stroke, TileSolver solver, Brush brush, GroundSpot s)
    {
        switch (brush.Kind)
        {
            case BrushKind.Terrain: stroke.SetTerrain(s.X, s.Y, brush.Name); return null;
            case BrushKind.Level: stroke.Raise(s.X, s.Y, brush.By); return null;
            case BrushKind.Crosser: stroke.SetEdge(s.X, s.Y, s.Edge, brush.Name); return null;
            case BrushKind.Feature:
                return brush.Group != null && stroke.PlaceGroup(brush.Group, s.X, s.Y, s.Turns) ? null : "The feature does not fit inside the area there.";
            default:
                var cell = stroke.Map.Cells[s.X + s.Y * stroke.Map.Width];
                var same = TileStroke.Variants(stroke.Map, solver, s.X, s.Y);
                if (same.Count < 2) return "The tileset has no other tile for this ground.";
                int now = 0;
                for (int i = 0; i < same.Count; i++) if (same[i].Id == cell.Id) now = i;
                var next = same[(now + 1) % same.Count];
                stroke.SetTile(s.X, s.Y, new TileCell(next.Id, next.Orientation, stroke.BaseLevel(s.X, s.Y) - next.Heights.Min()));
                return null;
        }
    }

    void EndStroke()
    {
        if (!_stroking) return;
        _stroking = false;
        var stroke = _pending;
        _pending = null;
        _strokeSpots = [];
        if (stroke == null || _module == null || _area?.Are == null) return;
        GffDocument are;
        try { are = _module.Gff(_area.Are); }
        catch (Exception e) when (e is GffFormatException or IOException) { RefreshGround(); return; }
        var changedTiles = stroke.Changed().ToList();
        int changed = changedTiles.Count;
        if (stroke.Command(are, "Paint ground\t" + _area.Name) is not { } command)
        {
            _status.Text = T("The ground there is already so: nothing changed.");
            return;
        }
        int lifted = 0, doors = 0;
        if (AreaGit() is { } git)
        {
            doors = AreaTileset.DoorsOn(git, changedTiles, (int)are.Root.GetUInt("Width"));
            var (lift, count) = stroke.LiftObjects(git, command.Label);
            if (lift != null) command = new CompositeCommand(command.Label, [command, lift]);
            lifted = count;
        }
        _history.Do(command); // the history's change reads the ground again
        _status.Text = F("Ground painted: {0} tiles changed. Not saved yet.", changed)
            + (lifted > 0 ? " " + F("{0} objects went up or down with the ground under them.", lifted) : "")
            + (doors > 0 ? " " + F("{0} doors stand on the tiles painted: see that the ground there still has their doorway.", doors) : "");
    }

    /// <summary>Gives up a stroke under way. True when there was one.</summary>
    bool CancelStroke()
    {
        if (!_stroking) return false;
        _stroking = false;
        _pending = null;
        _strokeSpots = [];
        if (_tiles != null) Stage.Retile(_tiles.Cells);
        _status.Text = T("Left as it was.");
        return true;
    }

    // ---- development captures ----

    public void DevGround(bool on) => SetGround(on);

    public string DevStatus => _status.Text;

    /// <summary>Shows an area of the module by its resource name, as a click on its row would.</summary>
    public bool DevShowArea(string resref)
    {
        if (_index?.Areas.FirstOrDefault(a => a.ResRef.Equals(resref, StringComparison.OrdinalIgnoreCase)) is not { } area) return false;
        ShowArea(area);
        return true;
    }

    /// <summary>The brushes on offer, as the specs <see cref="DevBrush"/> takes.</summary>
    public string DevBrushes() => string.Join(" ", _brushPick.Values.Select(Spec));

    static string Spec(Brush b) => b.Kind switch
    {
        BrushKind.Terrain => "terrain:" + b.Name,
        BrushKind.Crosser => "crosser:" + b.Name,
        BrushKind.Level => b.By > 0 ? "raise" : "lower",
        BrushKind.Feature => "feature:" + b.Group!.Index,
        _ => "vary",
    };

    /// <summary>Chooses a brush by its row in the list, as a click on it would.</summary>
    public bool DevBrush(string spec)
    {
        foreach (var (id, brush) in _brushPick)
        {
            if (Spec(brush) != spec || InstanceFromId(id) is not TreeItem item) continue;
            for (var head = item.GetParent(); head != null; head = head.GetParent()) head.Collapsed = false;
            item.Select(0);
            _brushTree.ScrollToItem(item, true);
            return _brush == brush;
        }
        return false;
    }

    /// <summary>A corner of the grid in area coordinates, on the ground as the data has it.</summary>
    public Vector3? DevCorner(int cx, int cy) =>
        _tiles is { } map && _tileset is { } set && cx >= 0 && cy >= 0 && cx <= map.Width && cy <= map.Height
            ? new Vector3(cx * 10f, cy * 10f, map.Level[map.CornerAt(cx, cy)] * set.Transition) : null;

    /// <summary>The ground as text: its size, the cells that disagree with a neighbour, and a sum over its tiles.</summary>
    public string DevGroundState()
    {
        if (_tiles is not { } map) return "no ground";
        int bad = 0;
        long sum = 0;
        for (int i = 0; i < map.Cells.Length; i++)
        {
            if (!map.Fits(i % map.Width, i / map.Width)) bad++;
            sum = sum * 31 + map.Cells[i].Id * 16 + map.Cells[i].Orientation * 4 + map.Cells[i].Height;
        }
        return $"{map.Width}x{map.Height} tileset {map.Set.Name}, {bad} cells disagree, sum {sum & 0xFFFFFFFF:x8}, terrains at corners: {string.Join(",", map.Terrain.GroupBy(t => t ?? "?").Select(g => $"{g.Key}:{g.Count()}"))}";
    }
}
