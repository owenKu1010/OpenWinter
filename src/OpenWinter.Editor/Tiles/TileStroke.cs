using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Tiles;

/// <summary>
/// One change to an area's ground, worked out on a copy: what the user asks for is set and
/// held (a terrain or a level at a corner, a crosser on an edge, a tile in a cell), then
/// <see cref="Solve"/> gives every cell around a tile that shows it. Where no tile shows
/// exactly what the neighbours ask, the tile nearest to it is taken and the corners and
/// edges it differs in change with it, and so on outwards. What was asked for never changes.
/// </summary>
public sealed class TileStroke
{
    public readonly TileMap Map;
    readonly TileSolver _solver;
    readonly TileCell[] _before;
    readonly HashSet<int> _heldCorners = [];
    readonly HashSet<(bool Across, int At)> _heldEdges = [];
    readonly HashSet<int> _heldCells = [];
    readonly Dictionary<int, int> _cornerMoves = [];
    readonly Dictionary<(bool, int), int> _edgeMoves = [];
    readonly Queue<int> _queue = new();
    readonly HashSet<int> _queued = [];

    public TileStroke(TileMap from, TileSolver solver)
    {
        Map = new TileMap(from.Set, from.Width, from.Height, (TileCell[])from.Cells.Clone());
        _solver = solver;
        _before = (TileCell[])from.Cells.Clone();
    }

    void Enqueue(int x, int y)
    {
        if (Map.Inside(x, y) && _queued.Add(x + y * Map.Width)) _queue.Enqueue(x + y * Map.Width);
    }

    void CornerChanged(int cx, int cy)
    {
        Enqueue(cx - 1, cy - 1); Enqueue(cx, cy - 1); Enqueue(cx - 1, cy); Enqueue(cx, cy);
    }

    bool CornerInside(int cx, int cy) => cx >= 0 && cy >= 0 && cx <= Map.Width && cy <= Map.Height;

    /// <summary>Asks for a cell to be given a tile that shows what the grids say around it.</summary>
    public void Demand(int x, int y) => Enqueue(x, y);

    /// <summary>Asks for a corner to stay as the grids have it: no tile may be chosen that shows it otherwise.</summary>
    public void HoldCorner(int cx, int cy)
    {
        if (CornerInside(cx, cy)) _heldCorners.Add(Map.CornerAt(cx, cy));
    }

    /// <summary>Asks for a terrain at a corner of the grid (0..Width, 0..Height).</summary>
    public void SetTerrain(int cx, int cy, string terrain)
    {
        if (!CornerInside(cx, cy)) return;
        int at = Map.CornerAt(cx, cy);
        Map.Terrain[at] = terrain;
        _heldCorners.Add(at);
        CornerChanged(cx, cy);
    }

    /// <summary>Asks for a corner to be so many levels up or down from where it is.</summary>
    public void Raise(int cx, int cy, int by)
    {
        if (!CornerInside(cx, cy)) return;
        int at = Map.CornerAt(cx, cy);
        Map.Level[at] += by;
        _heldCorners.Add(at);
        CornerChanged(cx, cy);
    }

    /// <summary>Asks for a crosser ("" for none) on an edge of a cell (0 top, 1 right, 2 bottom, 3 left).</summary>
    public void SetEdge(int x, int y, int edge, string crosser)
    {
        if (!Map.Inside(x, y)) return;
        var (list, at) = Map.EdgeOf(x, y, edge);
        list[at] = crosser;
        _heldEdges.Add((ReferenceEquals(list, Map.Across), at));
        Enqueue(x, y);
        var (nx, ny) = Neighbour(x, y, edge);
        Enqueue(nx, ny);
    }

    static (int X, int Y) Neighbour(int x, int y, int edge) => edge switch { 0 => (x, y + 1), 1 => (x + 1, y), 2 => (x, y - 1), _ => (x - 1, y) };

    /// <summary>Puts a tile into a cell as it is; its corners and edges are then what its neighbours must meet.</summary>
    public void SetTile(int x, int y, TileCell cell)
    {
        if (!Map.Inside(x, y) || Map.Set.Tile(cell.Id) == null) return;
        Map.Cells[x + y * Map.Width] = cell;
        Map.Imprint(x, y);
        _heldCells.Add(x + y * Map.Width);
        for (int c = 0; c < 4; c++)
        {
            _heldCorners.Add(Map.CornerOf(x, y, c));
            var (list, at) = Map.EdgeOf(x, y, c);
            _heldEdges.Add((ReferenceEquals(list, Map.Across), at));
        }
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                if (dx != 0 || dy != 0) Enqueue(x + dx, y + dy);
    }

    /// <summary>The level of a cell's lowest corner.</summary>
    public int BaseLevel(int x, int y) => Enumerable.Range(0, 4).Min(c => Map.Level[Map.CornerOf(x, y, c)]);

    /// <summary>Gives every cell a tile that shows what is around it. False: no tiles of this tileset do; nothing is to be used.</summary>
    public bool Solve()
    {
        int budget = 40 * Map.Cells.Length + 400;
        while (_queue.Count > 0)
        {
            if (--budget < 0) return false;
            int i = _queue.Dequeue();
            _queued.Remove(i);
            int x = i % Map.Width, y = i / Map.Width;
            if (_heldCells.Contains(i) || Map.Fits(x, y)) continue;
            if (TileSolver.Wanted(Map, x, y) is var (_, _, _, low) && _solver.Choices(Map, x, y) is { Count: > 0 } choices)
            {
                var pick = TileSolver.Pick(choices, Map.Set, x, y);
                Map.Cells[i] = new TileCell(pick.Id, pick.Orientation, low - pick.Heights.Min());
                continue;
            }
            var near = Nearest(x, y, true) ?? Nearest(x, y, false);
            if (near is not var (fit, level) || !Apply(x, y, fit, level)) return false;
        }
        return true;
    }

    /// <summary>
    /// The tile that differs least from what the grids ask of a cell, and the level to put it
    /// at. Held corners and edges must be met; with <paramref name="keepMoved"/>, so must
    /// those an earlier step of this stroke already changed.
    /// </summary>
    (TileFit Fit, int Level)? Nearest(int x, int y, bool keepMoved)
    {
        int i = x + y * Map.Width;
        var corner = new int[4];
        var edgeList = new string?[4][];
        var edgeAt = new int[4];
        var cornerHeld = new bool[4];
        var edgeHeld = new bool[4];
        var edgeFree = new bool[4];
        for (int c = 0; c < 4; c++)
        {
            corner[c] = Map.CornerOf(x, y, c);
            cornerHeld[c] = _heldCorners.Contains(corner[c]) || (keepMoved && _cornerMoves.ContainsKey(corner[c]));
            (edgeList[c], edgeAt[c]) = Map.EdgeOf(x, y, c);
            var key = (ReferenceEquals(edgeList[c], Map.Across), edgeAt[c]);
            edgeHeld[c] = _heldEdges.Contains(key) || (keepMoved && _edgeMoves.ContainsKey(key));
            var (nx, ny) = Neighbour(x, y, c);
            edgeFree[c] = !Map.Inside(nx, ny); // nothing on the other side of the area's rim
        }
        int current = Map.Cells[i].Id;
        (TileFit, int)? best = null;
        int bestCost = int.MaxValue;
        Span<int> bases = stackalloc int[4];
        foreach (var fit in _solver.All)
        {
            int n = 0;
            for (int c = 0; c < 4; c++)
            {
                int b = Map.Level[corner[c]] - fit.Heights[c];
                if (!bases[..n].Contains(b)) bases[n++] = b;
            }
            for (int k = 0; k < n; k++)
            {
                int cost = Map.Set.Tile(fit.Id) is { InGroup: true } ? 1000 : 0;
                if (fit.Id != current) cost += 1;
                bool ok = true;
                for (int c = 0; c < 4 && ok; c++)
                {
                    bool terrain = Map.Terrain[corner[c]] == fit.Corners[c];
                    bool level = Map.Level[corner[c]] == bases[k] + fit.Heights[c];
                    if (cornerHeld[c] && !(terrain && level)) ok = false;
                    if (!terrain) cost += 40;
                    if (!level) cost += 30;
                    if (edgeFree[c]) continue;
                    bool edge = (edgeList[c][edgeAt[c]] ?? "") == fit.Edges[c];
                    if (edgeHeld[c] && !edge) ok = false;
                    if (!edge) cost += 20;
                }
                if (ok && cost < bestCost)
                {
                    bestCost = cost;
                    best = (fit, bases[k]);
                }
            }
        }
        return best;
    }

    bool Apply(int x, int y, TileFit fit, int level)
    {
        Map.Cells[x + y * Map.Width] = new TileCell(fit.Id, fit.Orientation, level);
        for (int c = 0; c < 4; c++)
        {
            int at = Map.CornerOf(x, y, c);
            if (Map.Terrain[at] != fit.Corners[c] || Map.Level[at] != level + fit.Heights[c])
            {
                Map.Terrain[at] = fit.Corners[c];
                Map.Level[at] = level + fit.Heights[c];
                int moves = _cornerMoves.GetValueOrDefault(at) + 1;
                if (moves > 6) return false; // going round in circles
                _cornerMoves[at] = moves;
                CornerChanged(at % (Map.Width + 1), at / (Map.Width + 1));
            }
            var (list, e) = Map.EdgeOf(x, y, c);
            if ((list[e] ?? "") != fit.Edges[c])
            {
                list[e] = fit.Edges[c];
                var key = (ReferenceEquals(list, Map.Across), e);
                int moves = _edgeMoves.GetValueOrDefault(key) + 1;
                if (moves > 6) return false;
                _edgeMoves[key] = moves;
                var (nx, ny) = Neighbour(x, y, c);
                Enqueue(nx, ny);
            }
        }
        _queued.Remove(x + y * Map.Width);
        return true;
    }

    /// <summary>The cells this stroke changed.</summary>
    public IEnumerable<int> Changed() => Enumerable.Range(0, _before.Length).Where(i => _before[i] != Map.Cells[i]);

    /// <summary>The stroke as one undoable change to the area's tile list; null when it changes nothing.</summary>
    public IEditCommand? Command(GffDocument are, string label)
    {
        var list = are.Root.GetList("Tile_List");
        if (list.Count != Map.Cells.Length) return null;
        var parts = new List<IEditCommand>();
        foreach (int i in Changed())
        {
            var (was, now) = (_before[i], Map.Cells[i]);
            void Set(string field, int a, int b)
            {
                if (a != b) parts.Add(new SetFieldCommand(list[i], field, list[i].Find(field)?.Type ?? GffType.Int, (uint)b, label));
            }
            Set("Tile_ID", was.Id, now.Id);
            Set("Tile_Orientation", was.Orientation, now.Orientation);
            Set("Tile_Height", was.Height, now.Height);
        }
        return parts.Count == 0 ? null : new CompositeCommand(label, parts);
    }

    /// <summary>The ground's height in levels at a point given in tiles: between the four corners of its cell.</summary>
    static float LevelAt(TileMap map, float gx, float gy)
    {
        int x = Math.Clamp((int)MathF.Floor(gx), 0, map.Width - 1), y = Math.Clamp((int)MathF.Floor(gy), 0, map.Height - 1);
        float fx = Math.Clamp(gx - x, 0, 1), fy = Math.Clamp(gy - y, 0, 1);
        float south = map.Level[map.CornerAt(x, y)] * (1 - fx) + map.Level[map.CornerAt(x + 1, y)] * fx;
        float north = map.Level[map.CornerAt(x, y + 1)] * (1 - fx) + map.Level[map.CornerAt(x + 1, y + 1)] * fx;
        return south * (1 - fy) + north * fy;
    }

    /// <summary>
    /// The objects standing where this stroke raised or lowered the ground, moved up or down
    /// by as much as the ground under them, as one change; and how many they are. The ground
    /// between corners is taken as even, which a slope is and the foot of a cliff is not quite.
    /// </summary>
    public (IEditCommand? Command, int Count) LiftObjects(GffDocument git, string label, float tileSize = 10f)
    {
        if (Map.Cells.Length == 0) return (null, 0);
        var was = new TileMap(Map.Set, Map.Width, Map.Height, (TileCell[])_before.Clone());
        var parts = new List<IEditCommand>();
        foreach (var o in AreaObjects.Read(git))
        {
            float gx = o.X / tileSize, gy = o.Y / tileSize;
            if (gx < 0 || gy < 0 || gx > Map.Width || gy > Map.Height) continue;
            float by = (LevelAt(Map, gx, gy) - LevelAt(was, gx, gy)) * Map.Set.Transition;
            if (MathF.Abs(by) < 0.001f) continue;
            parts.Add(ObjectEdit.Move(o, o.X, o.Y, o.Z + by, label));
        }
        return (parts.Count == 0 ? null : new CompositeCommand(label, parts), parts.Count);
    }

    // ---- what a user asks for, in one call ----

    /// <summary>A group of the tileset with its bottom left cell at (x, y), turned by quarter turns anticlockwise.</summary>
    public bool PlaceGroup(TileGroup group, int x, int y, int turns)
    {
        turns &= 3;
        int w = (turns & 1) == 0 ? group.Columns : group.Rows, h = (turns & 1) == 0 ? group.Rows : group.Columns;
        if (!Map.Inside(x, y) || !Map.Inside(x + w - 1, y + h - 1)) return false;
        int level = BaseLevel(x, y);
        for (int r = 0; r < group.Rows; r++)
            for (int c = 0; c < group.Columns; c++)
            {
                int id = group.Tiles[c + r * group.Columns];
                if (Map.Set.Tile(id) is not { } def) continue;
                var (px, py) = turns switch
                {
                    0 => (c, r),
                    1 => (group.Rows - 1 - r, c),
                    2 => (group.Columns - 1 - c, group.Rows - 1 - r),
                    _ => (r, group.Columns - 1 - c),
                };
                SetTile(x + px, y + py, new TileCell(id, turns, level - def.Heights.Min()));
            }
        return true;
    }

    /// <summary>The other tiles that show the same as a cell's: features and variations of the same ground.</summary>
    public static IReadOnlyList<TileFit> Variants(TileMap map, TileSolver solver, int x, int y) =>
        map.Inside(x, y) && map.Fits(x, y) ? solver.Choices(map, x, y) : [];
}
