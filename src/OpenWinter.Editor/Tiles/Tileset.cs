using System.Globalization;
using System.Text;

namespace OpenWinter.Editor.Tiles;

/// <summary>
/// One tile of a tileset as its .set file describes it, unturned: the terrain at each corner
/// and how many levels that corner is raised, and what crosses each edge. Corners go top left,
/// top right, bottom right, bottom left; edges top, right, bottom, left. Names are lower case;
/// an edge nothing crosses is "".
/// </summary>
public sealed class TileDef
{
    public int Id;
    public string Model = "";
    public string[] Corners = ["", "", "", ""];
    public int[] Heights = [0, 0, 0, 0];
    public string[] Edges = ["", "", "", ""];
    /// <summary>The groups this tile is a part of: a feature, not plain ground.</summary>
    public bool InGroup;
}

/// <summary>A feature of several tiles (a building, a bridge), or of one. A tile of -1 is a gap.</summary>
public sealed class TileGroup
{
    public int Index;
    public string Name = "";
    public uint StrRef = 0xFFFFFFFF;
    public int Rows, Columns;
    /// <summary>Row by row from the bottom row, left to right.</summary>
    public int[] Tiles = [];
}

/// <summary>A tileset's .set file as data: its terrains, what can cross tiles, its tiles and its groups.</summary>
public sealed class Tileset
{
    public string Name = "";
    public uint DisplayName = 0xFFFFFFFF;
    public List<string> Terrains = [];
    public List<string> Crossers = [];
    /// <summary>The names as the file spells them, for showing; keyed by the lower-case name.</summary>
    public Dictionary<string, string> Spelling = new(StringComparer.Ordinal);
    public List<TileDef> Tiles = [];
    public List<TileGroup> Groups = [];
    /// <summary>The terrain a new area is filled with.</summary>
    public string Default = "";
    public string Border = "", Floor = "";
    /// <summary>How far one level of height is, in metres.</summary>
    public float Transition = 5f;
    public bool HasHeight, Interior;

    public TileDef? Tile(int id) => id >= 0 && id < Tiles.Count ? Tiles[id] : null;

    public string Spell(string name) => Spelling.TryGetValue(name, out var s) ? s : name;

    public static Tileset Parse(byte[] text, string name = "")
    {
        var sections = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string>? section = null;
        foreach (var raw in Encoding.Latin1.GetString(text).Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == ';') continue;
            if (line[0] == '[' && line[^1] == ']')
            {
                section = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                sections[line[1..^1].Trim()] = section;
                continue;
            }
            int eq = line.IndexOf('=');
            if (eq > 0 && section != null) section[line[..eq].Trim()] = line[(eq + 1)..].Trim();
        }
        string Get(string s, string key) => sections.TryGetValue(s, out var d) && d.TryGetValue(key, out var v) ? v : "";
        int Int(string s, string key, int fallback = 0) => int.TryParse(Get(s, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;

        var set = new Tileset { Name = name };
        string Low(string spelled)
        {
            string low = spelled.ToLowerInvariant();
            if (low.Length > 0) set.Spelling.TryAdd(low, spelled);
            return low;
        }
        set.Default = Low(Get("GENERAL", "Default"));
        set.Border = Low(Get("GENERAL", "Border"));
        set.Floor = Low(Get("GENERAL", "Floor"));
        set.Interior = Int("GENERAL", "Interior") != 0;
        set.HasHeight = Int("GENERAL", "HasHeightTransition") != 0;
        set.DisplayName = (uint)Int("GENERAL", "DisplayName", -1);
        if (float.TryParse(Get("GENERAL", "Transition"), NumberStyles.Float, CultureInfo.InvariantCulture, out float step) && step > 0) set.Transition = step;

        for (int i = 0, n = Int("TERRAIN TYPES", "Count"); i < n; i++)
            if (Low(Get("TERRAIN" + i, "Name")) is { Length: > 0 } t) set.Terrains.Add(t);
        for (int i = 0, n = Int("CROSSER TYPES", "Count"); i < n; i++)
            if (Low(Get("CROSSER" + i, "Name")) is { Length: > 0 } c) set.Crossers.Add(c);

        for (int i = 0, n = Int("TILES", "Count"); i < n; i++)
        {
            string s = "TILE" + i;
            set.Tiles.Add(new TileDef
            {
                Id = i,
                Model = Get(s, "Model"),
                Corners = [Low(Get(s, "TopLeft")), Low(Get(s, "TopRight")), Low(Get(s, "BottomRight")), Low(Get(s, "BottomLeft"))],
                Heights = [Int(s, "TopLeftHeight"), Int(s, "TopRightHeight"), Int(s, "BottomRightHeight"), Int(s, "BottomLeftHeight")],
                Edges = [Low(Get(s, "Top")), Low(Get(s, "Right")), Low(Get(s, "Bottom")), Low(Get(s, "Left"))],
            });
        }
        for (int i = 0, n = Int("GROUPS", "Count"); i < n; i++)
        {
            string s = "GROUP" + i;
            int rows = Int(s, "Rows"), columns = Int(s, "Columns");
            if (rows <= 0 || columns <= 0 || rows * columns > 1024) continue;
            var g = new TileGroup { Index = i, Name = Get(s, "Name"), StrRef = (uint)Int(s, "StrRef", -1), Rows = rows, Columns = columns, Tiles = new int[rows * columns] };
            for (int t = 0; t < g.Tiles.Length; t++)
            {
                g.Tiles[t] = Int(s, "Tile" + t, -1);
                if (set.Tile(g.Tiles[t]) is { } def) def.InGroup = true;
            }
            set.Groups.Add(g);
        }
        return set;
    }
}
