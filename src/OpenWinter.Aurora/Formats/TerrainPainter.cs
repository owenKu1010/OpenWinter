using System.Globalization;
using System.Runtime.CompilerServices;

namespace OpenWinter.Aurora.Formats;

/// <summary>One tile of an area as the painter chose it.</summary>
public readonly record struct TerrainTile(int Id, int Orientation, int Height);

/// <summary>
/// The terrain of an area by its tile corners: (Width+1) x (Height+1) corners, x to the east and y to the north, each a
/// terrain of the tileset and a height in steps. The tile at (x, y) has the corner (x, y) at its bottom left.
/// </summary>
public sealed class TerrainGrid
{
    public int Width { get; }
    public int Height { get; }
    readonly TileCorner[] _corners;

    public TerrainGrid(int width, int height, TileCorner fill)
    {
        Width = width; Height = height;
        _corners = new TileCorner[(width + 1) * (height + 1)];
        Array.Fill(_corners, fill);
    }

    public bool Has(int x, int y) => x >= 0 && y >= 0 && x <= Width && y <= Height;

    public TileCorner this[int x, int y]
    {
        get => _corners[y * (Width + 1) + x];
        set => _corners[y * (Width + 1) + x] = value;
    }

    /// <summary>The four corners of the tile at (x, y).</summary>
    public TileCorners Of(int x, int y) => new(TopLeft: this[x, y + 1], TopRight: this[x + 1, y + 1], BottomLeft: this[x, y], BottomRight: this[x + 1, y]);

    internal void Put(int x, int y, TileCorners c)
    {
        this[x, y + 1] = c.TopLeft; this[x + 1, y + 1] = c.TopRight; this[x, y] = c.BottomLeft; this[x + 1, y] = c.BottomRight;
    }
}

/// <summary>
/// Paints terrain the way the toolset's terrain brush does: the caller says which terrain each tile corner has and the
/// painter picks, for every tile, a tile of the set whose corners fit, turned as needed. Where no tile joins what was
/// asked (two terrains the set has no transition between, a step of more than one height), the corners around are moved
/// to the nearest combination the set does have. Only plain terrain tiles are used: none with a crosser (road, stream,
/// wall) on a side and none that belongs to a group (features).
/// </summary>
public static class TerrainPainter
{
    sealed class Catalogue
    {
        public readonly Dictionary<string, List<(int Id, int Orientation)>> ByCorners = new(StringComparer.Ordinal);
        public readonly List<TileCorners> Shapes = [];
    }

    static readonly ConditionalWeakTable<Tileset, Catalogue> Catalogues = [];

    static string Key(TileCorners c) => string.Join('|', new[] { c.TopLeft, c.TopRight, c.BottomLeft, c.BottomRight }
        .Select(k => (k.Terrain ?? "").ToLowerInvariant() + "+" + k.Height.ToString(CultureInfo.InvariantCulture)));

    static Catalogue Of(Tileset set) => Catalogues.GetValue(set, s =>
    {
        var c = new Catalogue();
        var grouped = s.Groups.SelectMany(g => g.Tiles).ToHashSet();
        foreach (var tile in s.Tiles)
        {
            if (tile.Model.Length == 0 || grouped.Contains(tile.Id)) continue;
            var e = tile.Edges;
            if (e.Top.Length + e.Right.Length + e.Bottom.Length + e.Left.Length > 0) continue;
            var k = tile.Corners;
            if (new[] { k.TopLeft, k.TopRight, k.BottomLeft, k.BottomRight }.Any(x => string.IsNullOrEmpty(x.Terrain) || x.Height < 0)) continue;
            for (int o = 0; o < 4; o++)
            {
                var turned = tile.Rotated(o).Corners;
                string key = Key(turned);
                if (!c.ByCorners.TryGetValue(key, out var list)) { c.ByCorners[key] = list = []; c.Shapes.Add(turned); }
                if (!list.Any(x => x.Id == tile.Id)) list.Add((tile.Id, o));
            }
        }
        return c;
    });

    static readonly (string Name, string[] Words)[] Common =
    [
        ("water", ["water", "lake", "sea", "river", "stream", "pond", "swamp"]),
        ("rock", ["rock", "stone", "mountain", "cliff", "cobble"]),
        ("sand", ["sand", "desert", "beach", "dune"]),
        ("snow", ["snow", "ice", "frost"]),
    ];

    /// <summary>The set's own terrain every tile has when nothing is said: [GENERAL] Default, else its first terrain.</summary>
    public static string Default(Tileset set) =>
        set.TerrainIndex(set.Default) is var i and >= 0 ? set.Terrains[i].Name : set.Terrains.Count > 0 ? set.Terrains[0].Name : "";

    /// <summary>
    /// A terrain of the set from the name a script gave: one of the set's own names, or a common name (ground, hill,
    /// water, rock, sand, snow) for the nearest the set has. What the set has nothing for is its default terrain.
    /// </summary>
    public static string Terrain(Tileset set, string name)
    {
        if (set.TerrainIndex(name) is var own and >= 0) return set.Terrains[own].Name;
        foreach (var (common, words) in Common)
            if (Tileset.Names.Equals(common, name))
                foreach (var word in words)
                    foreach (var t in set.Terrains)
                        if (t.Name.Contains(word, StringComparison.OrdinalIgnoreCase)) return t.Name;
        return Default(set);
    }

    /// <summary>The corners an area's tiles show now (a tile the set does not know counts as flat default terrain).</summary>
    public static TerrainGrid Read(Tileset set, int width, int height, Func<int, TerrainTile> tile)
    {
        var g = new TerrainGrid(width, height, new TileCorner(Default(set), 0));
        string fallback = Default(set);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var t = tile(y * width + x);
                if (set.Tile(t.Id) is not { } known) continue;
                var c = known.Rotated(t.Orientation).Corners;
                TileCorner Lift(TileCorner k) => new(string.IsNullOrEmpty(k.Terrain) ? fallback : Terrain(set, k.Terrain), t.Height + Math.Max(0, k.Height));
                g.Put(x, y, new TileCorners(Lift(c.TopLeft), Lift(c.TopRight), Lift(c.BottomLeft), Lift(c.BottomRight)));
            }
        return g;
    }

    /// <summary>
    /// Applies a script's painting to the corners. Commands are separated by ';' and run in order:
    /// <c>fill=T</c>, <c>rect=x0,y0,x1,y1,T</c> (corners, both ends included), <c>circle=cx,cy,r,T</c> (corners within r of
    /// the centre; fractions allowed) and <c>at=x,y,T</c>. T is a terrain name (see <see cref="Terrain"/>), optionally
    /// followed by <c>+n</c> for a height in steps; <c>hill</c> is the default terrain one step up. Corners outside the
    /// area are skipped. False (and <paramref name="error"/>) when a command cannot be read; nothing is changed then.
    /// </summary>
    public static bool Paint(Tileset set, TerrainGrid grid, string spec, out string error)
    {
        error = "";
        var work = new List<(int X, int Y, TileCorner To)>();
        foreach (var raw in (spec ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int eq = raw.IndexOf('=');
            if (eq <= 0) { error = raw; return false; }
            string command = raw[..eq].Trim().ToLowerInvariant();
            var args = raw[(eq + 1)..].Split(',', StringSplitOptions.TrimEntries);
            int numbers = command switch { "fill" => 0, "rect" => 4, "circle" => 3, "at" => 2, _ => -1 };
            if (numbers < 0 || args.Length != numbers + 1 || args[^1].Length == 0) { error = raw; return false; }
            var n = new float[numbers];
            for (int i = 0; i < numbers; i++)
                if (!float.TryParse(args[i], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i])) { error = raw; return false; }
            string name = args[^1]; int height = 0;
            int plus = name.IndexOf('+');
            if (plus >= 0)
            {
                if (!int.TryParse(name[(plus + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out height) || height is < 0 or > 30) { error = raw; return false; }
                name = name[..plus].Trim();
            }
            if (Tileset.Names.Equals(name, "hill")) height++;
            var to = new TileCorner(Terrain(set, name), height);
            int x0 = 0, y0 = 0, x1 = grid.Width, y1 = grid.Height;
            if (command == "rect") { x0 = (int)MathF.Min(n[0], n[2]); x1 = (int)MathF.Max(n[0], n[2]); y0 = (int)MathF.Min(n[1], n[3]); y1 = (int)MathF.Max(n[1], n[3]); }
            else if (command == "at") { x0 = x1 = (int)n[0]; y0 = y1 = (int)n[1]; }
            else if (command == "circle")
            {
                x0 = (int)MathF.Floor(n[0] - n[2]); x1 = (int)MathF.Ceiling(n[0] + n[2]);
                y0 = (int)MathF.Floor(n[1] - n[2]); y1 = (int)MathF.Ceiling(n[1] + n[2]);
            }
            for (int y = Math.Max(0, y0); y <= Math.Min(grid.Height, y1); y++)
                for (int x = Math.Max(0, x0); x <= Math.Min(grid.Width, x1); x++)
                {
                    if (command == "circle" && (x - n[0]) * (x - n[0]) + (y - n[1]) * (y - n[1]) > n[2] * n[2] + 0.0001f) continue;
                    work.Add((x, y, to));
                }
        }
        foreach (var (x, y, to) in work) grid[x, y] = to;
        return true;
    }

    /// <summary>
    /// A tile for every tile of the grid (index y * Width + x), or null when the set has no plain tile for its own
    /// default terrain or the corners cannot be brought to rest. The grid is left as the tiles show it: corners that had
    /// to move to make things join are moved in it.
    /// </summary>
    public static TerrainTile[]? Solve(Tileset set, TerrainGrid grid)
    {
        var catalogue = Of(set);
        if (catalogue.Shapes.Count == 0) return null;
        var tiles = new TerrainTile[grid.Width * grid.Height];

        bool Fit(int x, int y, out TerrainTile tile)
        {
            var c = grid.Of(x, y);
            int low = Math.Min(Math.Min(c.TopLeft.Height, c.TopRight.Height), Math.Min(c.BottomLeft.Height, c.BottomRight.Height));
            TileCorner Drop(TileCorner k) => new(k.Terrain, k.Height - low);
            if (catalogue.ByCorners.TryGetValue(Key(new TileCorners(Drop(c.TopLeft), Drop(c.TopRight), Drop(c.BottomLeft), Drop(c.BottomRight))), out var list))
            {
                // Several tiles of one shape: a steady pick by place, so the ground is not one tile repeated.
                var (id, orientation) = list[(int)((uint)(x * 73856093 ^ y * 19349663) % (uint)list.Count)];
                tile = new TerrainTile(id, orientation, low);
                return true;
            }
            tile = default;
            return false;
        }

        static int Cost(TileCorner a, TileCorner b) =>
            (Tileset.Names.Equals(a.Terrain ?? "", b.Terrain ?? "") ? 0 : 2) + Math.Min(3, Math.Abs(a.Height - b.Height));

        int rounds = 4 * (grid.Width + grid.Height) + 16;
        for (int round = 0; round <= rounds; round++)
        {
            bool moved = false;
            for (int y = 0; y < grid.Height; y++)
                for (int x = 0; x < grid.Width; x++)
                {
                    if (Fit(x, y, out tiles[y * grid.Width + x])) continue;
                    if (round == rounds) return null;
                    // The nearest shape the set has, at the lower or the upper of the heights asked.
                    var c = grid.Of(x, y);
                    var heights = new[] { c.TopLeft.Height, c.TopRight.Height, c.BottomLeft.Height, c.BottomRight.Height };
                    TileCorners best = default; int bestCost = int.MaxValue;
                    foreach (int floor in new[] { heights.Min(), heights.Max() - 1, heights.Max() }.Where(h => h >= 0).Distinct())
                        foreach (var shape in catalogue.Shapes)
                        {
                            TileCorner Lift(TileCorner k) => new(k.Terrain, k.Height + floor);
                            var at = new TileCorners(Lift(shape.TopLeft), Lift(shape.TopRight), Lift(shape.BottomLeft), Lift(shape.BottomRight));
                            int cost = Cost(at.TopLeft, c.TopLeft) + Cost(at.TopRight, c.TopRight) + Cost(at.BottomLeft, c.BottomLeft) + Cost(at.BottomRight, c.BottomRight);
                            if (cost < bestCost) { bestCost = cost; best = at; }
                        }
                    grid.Put(x, y, best);
                    moved = true;
                }
            if (!moved) return tiles;
        }
        return null;
    }
}
