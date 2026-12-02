using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Tiles;

/// <summary>One cell of an area: which tile, turned how many quarter turns anticlockwise, at which level.</summary>
public readonly record struct TileCell(int Id, int Orientation, int Height);

/// <summary>A tile as it lies in an area: the corners and edges of the cell it fills. Order as in <see cref="TileDef"/>.</summary>
public readonly record struct TileFit(int Id, int Orientation, string[] Corners, int[] Heights, string[] Edges);

/// <summary>
/// An area's ground as the tiles imply it: a terrain and a level at every corner where cells
/// meet, and what crosses every edge between cells. Rows run from the bottom (south) up; a
/// tile turned by n shows at corner c what its definition has at corner c + n. Measured on
/// the game's own areas: with this reading neighbouring tiles agree at every shared corner.
/// </summary>
public sealed class TileMap
{
    public readonly Tileset Set;
    public readonly int Width, Height;
    public readonly TileCell[] Cells;
    /// <summary>(Width + 1) by (Height + 1); null where no known tile touches.</summary>
    public readonly string?[] Terrain;
    public readonly int[] Level;
    /// <summary>Edges along x: Width by (Height + 1). Edges along y: (Width + 1) by Height. Null: not known.</summary>
    public readonly string?[] Across, Up;

    public TileMap(Tileset set, int width, int height, TileCell[] cells)
    {
        Set = set;
        Width = width;
        Height = height;
        Cells = cells;
        Terrain = new string?[(width + 1) * (height + 1)];
        Level = new int[Terrain.Length];
        Across = new string?[width * (height + 1)];
        Up = new string?[(width + 1) * height];
        for (int i = 0; i < cells.Length; i++) Imprint(i % width, i / width);
    }

    /// <summary>Reads an area's .are; null when it has no whole tile list.</summary>
    public static TileMap? Read(GffDocument are, Tileset set)
    {
        int w = (int)are.Root.GetUInt("Width"), h = (int)are.Root.GetUInt("Height");
        var list = are.Root.GetList("Tile_List");
        if (w <= 0 || h <= 0 || list.Count != w * h) return null;
        var cells = new TileCell[list.Count];
        for (int i = 0; i < cells.Length; i++)
            cells[i] = new TileCell((int)list[i].GetUInt("Tile_ID"), (int)(list[i].GetUInt("Tile_Orientation") & 3), (int)list[i].GetUInt("Tile_Height"));
        return new TileMap(set, w, h, cells);
    }

    public bool Inside(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    /// <summary>The corner grid's index of a cell's corner (0 top left, 1 top right, 2 bottom right, 3 bottom left).</summary>
    public int CornerOf(int x, int y, int corner) => x + (corner is 1 or 2 ? 1 : 0) + (y + (corner < 2 ? 1 : 0)) * (Width + 1);

    public int CornerAt(int cx, int cy) => cx + cy * (Width + 1);

    /// <summary>Where a cell's edge (0 top, 1 right, 2 bottom, 3 left) is kept: in <see cref="Across"/> or <see cref="Up"/>.</summary>
    public (string?[] In, int At) EdgeOf(int x, int y, int edge) => edge switch
    {
        0 => (Across, x + (y + 1) * Width),
        2 => (Across, x + y * Width),
        1 => (Up, x + 1 + y * (Width + 1)),
        _ => (Up, x + y * (Width + 1)),
    };

    /// <summary>A tile turned: what it shows at each corner and edge of its cell.</summary>
    public static TileFit Turned(TileDef def, int orientation)
    {
        var corners = new string[4];
        var heights = new int[4];
        var edges = new string[4];
        for (int c = 0; c < 4; c++)
        {
            int from = (c + orientation) & 3;
            corners[c] = def.Corners[from];
            heights[c] = def.Heights[from];
            edges[c] = def.Edges[from];
        }
        return new TileFit(def.Id, orientation, corners, heights, edges);
    }

    /// <summary>Writes what a cell's tile says about its corners and edges into the grids.</summary>
    public void Imprint(int x, int y)
    {
        var cell = Cells[x + y * Width];
        if (Set.Tile(cell.Id) is not { } def) return;
        var fit = Turned(def, cell.Orientation);
        for (int c = 0; c < 4; c++)
        {
            int at = CornerOf(x, y, c);
            Terrain[at] = fit.Corners[c];
            Level[at] = cell.Height + fit.Heights[c];
            var (edges, e) = EdgeOf(x, y, c);
            edges[e] = fit.Edges[c];
        }
    }

    /// <summary>Whether a cell's tile shows what the grids say at its corners and edges.</summary>
    public bool Fits(int x, int y)
    {
        var cell = Cells[x + y * Width];
        if (Set.Tile(cell.Id) is not { } def) return false;
        var fit = Turned(def, cell.Orientation);
        for (int c = 0; c < 4; c++)
        {
            int at = CornerOf(x, y, c);
            if (Terrain[at] != fit.Corners[c] || Level[at] != cell.Height + fit.Heights[c]) return false;
            var (edges, e) = EdgeOf(x, y, c);
            if (edges[e] != fit.Edges[c]) return false;
        }
        return true;
    }
}

/// <summary>Finds the tiles of a tileset that show given corners and edges.</summary>
public sealed class TileSolver
{
    public readonly Tileset Set;
    readonly List<TileFit> _fits = [];
    readonly Dictionary<string, List<TileFit>> _exact = new(StringComparer.Ordinal);

    public TileSolver(Tileset set)
    {
        Set = set;
        foreach (var def in set.Tiles)
        {
            if (def.Corners.Any(c => c.Length == 0)) continue; // a tile the file does not describe
            for (int o = 0; o < 4; o++)
            {
                var fit = TileMap.Turned(def, o);
                // A tile turned onto itself is one choice, not four.
                int low = fit.Heights.Min();
                string key = Key(fit.Corners, fit.Heights.Select(h => h - low).ToArray(), fit.Edges);
                if (!_exact.TryGetValue(key, out var list)) _exact[key] = list = [];
                if (list.Any(f => f.Id == def.Id)) continue;
                list.Add(fit);
                _fits.Add(fit);
            }
        }
    }

    public IReadOnlyList<TileFit> All => _fits;

    static string Key(string[] corners, int[] heights, string[] edges) =>
        string.Join('|', corners) + "#" + string.Join(',', heights) + "#" + string.Join('|', edges);

    /// <summary>Every tile that shows exactly these corners (levels counted from the lowest) and edges.</summary>
    public IReadOnlyList<TileFit> Exact(string[] corners, int[] heights, string[] edges) =>
        _exact.TryGetValue(Key(corners, heights, edges), out var list) ? list : [];

    /// <summary>What the grids ask of a cell: corners, levels above the lowest corner, edges, and that lowest level.</summary>
    public static (string[] Corners, int[] Heights, string[] Edges, int Base)? Wanted(TileMap map, int x, int y)
    {
        var corners = new string[4];
        var levels = new int[4];
        var edges = new string[4];
        for (int c = 0; c < 4; c++)
        {
            int at = map.CornerOf(x, y, c);
            if (map.Terrain[at] is not { } t) return null;
            corners[c] = t;
            levels[c] = map.Level[at];
            var (list, e) = map.EdgeOf(x, y, c);
            edges[c] = list[e] ?? "";
        }
        int low = levels.Min();
        for (int c = 0; c < 4; c++) levels[c] -= low;
        return (corners, levels, edges, low);
    }

    /// <summary>The tiles that would do for a cell as the grids stand; empty when none does.</summary>
    public IReadOnlyList<TileFit> Choices(TileMap map, int x, int y) =>
        Wanted(map, x, y) is var (corners, heights, edges, _) ? Exact(corners, heights, edges) : [];

    /// <summary>
    /// One of the tiles that would do, the same one each time for the same cell: plain ground
    /// before features, spread over the plain ones by where the cell is.
    /// </summary>
    public static TileFit Pick(IReadOnlyList<TileFit> choices, Tileset set, int x, int y)
    {
        var plain = choices.Where(f => set.Tile(f.Id) is { InGroup: false }).ToList();
        var from = plain.Count > 0 ? plain : choices;
        uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663);
        h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
        return from[(int)(h % (uint)from.Count)];
    }
}
