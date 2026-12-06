using System.Numerics;
using OpenWinter.Aurora.Resources;

namespace OpenWinter.Aurora.Formats;

/// <summary>
/// A tileset's .set file as typed data: its terrains and crossers, the paint rules, every tile with what stands on
/// its four corners and four sides and where its doors go, and the groups. Values are read as <see cref="Ini"/>
/// reads them (names without regard to case, the last of a repeated section or key), and whatever the model leaves
/// out is still in <see cref="Raw"/>. Terrain and crosser names are written with uneven case in the files, so
/// compare them with <see cref="Names"/>.
/// </summary>
public sealed class Tileset
{
    /// <summary>How terrain, crosser and group names compare: without regard to case.</summary>
    public static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    /// <summary>The tileset of that name among the resources, parsed once per <see cref="ResMan"/>; null when there is none.</summary>
    public static Tileset? Load(ResMan resources, string name) => resources.Tileset(name);

    public static Tileset Parse(byte[] bytes, string resRef) => new(Ini.Parse(bytes), resRef);

    /// <summary>The resource name it was read under.</summary>
    public string ResRef { get; }
    /// <summary>[GENERAL] Name, the file's own name for itself.</summary>
    public string Name { get; }
    public string Version { get; }
    public string UnlocalizedName { get; }
    /// <summary>The talk table entry of the name shown to people; -1 when the file gives none.</summary>
    public int DisplayNameStrRef { get; }
    public bool Interior { get; }
    public bool HasHeightTransition { get; }
    /// <summary>Metres one height level raises a tile; 5 when the file gives none.</summary>
    public float Transition { get; }
    public string EnvMap { get; }
    /// <summary>The terrain outside the area's edge.</summary>
    public string Border { get; }
    /// <summary>The terrain a new area is filled with.</summary>
    public string Default { get; }
    public string Floor { get; }
    public TilesetGrass Grass { get; }
    public IReadOnlyList<TilesetTerrain> Terrains { get; }
    public IReadOnlyList<TilesetTerrain> Crossers { get; }
    public IReadOnlyList<TilesetRule> PrimaryRules { get; }
    /// <summary>Every tile, at the index that is its id ([TILES] Count of them; one the file leaves out is empty).</summary>
    public IReadOnlyList<TilesetTile> Tiles { get; }
    public IReadOnlyList<TilesetGroup> Groups { get; }
    /// <summary>The file as read, for keys the model does not carry.</summary>
    public Ini Raw { get; }

    Tileset(Ini ini, string resRef)
    {
        const string G = "GENERAL";
        Raw = ini;
        ResRef = resRef;
        Name = ini.Get(G, "Name");
        Version = ini.Get(G, "Version");
        UnlocalizedName = ini.Get(G, "UnlocalizedName");
        DisplayNameStrRef = ini.GetInt(G, "DisplayName", -1);
        Interior = ini.GetInt(G, "Interior") != 0;
        HasHeightTransition = ini.GetInt(G, "HasHeightTransition") != 0;
        Transition = ini.GetFloat(G, "Transition", 5f);
        EnvMap = ini.Get(G, "EnvMap");
        Border = ini.Get(G, "Border");
        Default = ini.Get(G, "Default");
        Floor = ini.Get(G, "Floor");
        Grass = new TilesetGrass(ini.GetInt("GRASS", "Grass") != 0, ini.GetFloat("GRASS", "Density"), ini.GetFloat("GRASS", "Height"),
            Color(ini, "Ambient"), Color(ini, "Diffuse"));
        // A count can't be more than the file has sections (some downloaded tilesets hold garbage there: request 235).
        int Count(string section) => Math.Min(ini.GetInt(section, "Count"), ini.SectionCount);
        Terrains = Each(Count("TERRAIN TYPES"), i => Named(ini, "TERRAIN" + i));
        Crossers = Each(Count("CROSSER TYPES"), i => Named(ini, "CROSSER" + i));
        PrimaryRules = Each(Count("PRIMARY RULES"), i =>
        {
            string s = "PRIMARY RULE" + i;
            return new TilesetRule(new TileCorner(ini.Get(s, "Placed"), ini.GetInt(s, "PlacedHeight")),
                new TileCorner(ini.Get(s, "Adjacent"), ini.GetInt(s, "AdjacentHeight")),
                new TileCorner(ini.Get(s, "Changed"), ini.GetInt(s, "ChangedHeight")));
        });
        Tiles = Each(Count("TILES"), i => new TilesetTile(ini, i));
        Groups = Each(Count("GROUPS"), i =>
        {
            string s = "GROUP" + i;
            int rows = ini.GetInt(s, "Rows"), columns = ini.GetInt(s, "Columns");
            return new TilesetGroup(ini.Get(s, "Name"), ini.GetInt(s, "StrRef", -1), rows, columns,
                Each((int)Math.Min((long)Math.Max(0, rows) * Math.Max(0, columns), ini.Section(s).Count), t => ini.GetInt(s, "Tile" + t, -1)));
        });
    }

    static TilesetTerrain Named(Ini ini, string section) => new(ini.Get(section, "Name"), ini.GetInt(section, "StrRef", -1));

    static Vector3 Color(Ini ini, string name) =>
        new(ini.GetFloat("GRASS", name + "Red"), ini.GetFloat("GRASS", name + "Green"), ini.GetFloat("GRASS", name + "Blue"));

    internal static T[] Each<T>(int count, Func<int, T> make)
    {
        var all = new T[Math.Max(0, count)];
        for (int i = 0; i < all.Length; i++) all[i] = make(i);
        return all;
    }

    /// <summary>The terrain's index in <see cref="Terrains"/>, or -1.</summary>
    public int TerrainIndex(string name) => IndexOf(Terrains, name);
    /// <summary>The crosser's index in <see cref="Crossers"/>, or -1.</summary>
    public int CrosserIndex(string name) => IndexOf(Crossers, name);

    static int IndexOf(IReadOnlyList<TilesetTerrain> list, string name)
    {
        for (int i = 0; i < list.Count; i++)
            if (Names.Equals(list[i].Name, name)) return i;
        return -1;
    }

    /// <summary>The tile of that id, or null when the tileset has none.</summary>
    public TilesetTile? Tile(int id) => id >= 0 && id < Tiles.Count ? Tiles[id] : null;

    /// <summary>
    /// The model of the tile of that id, "" when it names none. An area asks by the id alone, so a [TILEn] section
    /// past the count [TILES] declares still answers, as it does in the original.
    /// </summary>
    public string ModelOf(int id) => Tile(id)?.Model ?? (id >= 0 ? Raw.Get("TILE" + id, "Model") : "");
}

/// <summary>A terrain or a crosser: its name in the file and the talk table entry of the name shown (-1 for none).</summary>
public sealed record TilesetTerrain(string Name, int StrRef);

/// <summary>The [GRASS] section.</summary>
public sealed record TilesetGrass(bool Enabled, float Density, float Height, Vector3 Ambient, Vector3 Diffuse);

/// <summary>A paint rule: placing <see cref="Placed"/> next to <see cref="Adjacent"/> turns the neighbour into <see cref="Changed"/>.</summary>
public sealed record TilesetRule(TileCorner Placed, TileCorner Adjacent, TileCorner Changed);

/// <summary>A group of tiles laid as one piece. <see cref="Tiles"/> has Rows x Columns ids in the file's order, -1 for an empty cell.</summary>
public sealed record TilesetGroup(string Name, int StrRef, int Rows, int Columns, IReadOnlyList<int> Tiles);

/// <summary>What stands on a corner: the terrain and how many height levels up.</summary>
public readonly record struct TileCorner(string Terrain, int Height)
{
    /// <summary>The terrain with a "+" per height level ("Grass+"), as NWNX_Tileset writes it; "" for no terrain.</summary>
    public string Label => string.IsNullOrEmpty(Terrain) ? "" : Terrain + new string('+', Math.Max(0, Height));

    /// <summary>Same terrain (without regard to case) at the same height.</summary>
    public bool Matches(TileCorner other) => Height == other.Height && Tileset.Names.Equals(Terrain ?? "", other.Terrain ?? "");
}

/// <summary>A tile's four corners. Top is the area's +Y side, right its +X side.</summary>
public readonly record struct TileCorners(TileCorner TopLeft, TileCorner TopRight, TileCorner BottomLeft, TileCorner BottomRight)
{
    public bool Matches(TileCorners o) =>
        TopLeft.Matches(o.TopLeft) && TopRight.Matches(o.TopRight) && BottomLeft.Matches(o.BottomLeft) && BottomRight.Matches(o.BottomRight);
}

/// <summary>The crosser on each of a tile's four sides, "" for none.</summary>
public readonly record struct TileEdges(string Top, string Right, string Bottom, string Left)
{
    public bool Matches(TileEdges o) =>
        Tileset.Names.Equals(Top ?? "", o.Top ?? "") && Tileset.Names.Equals(Right ?? "", o.Right ?? "")
        && Tileset.Names.Equals(Bottom ?? "", o.Bottom ?? "") && Tileset.Names.Equals(Left ?? "", o.Left ?? "");
}

/// <summary>A door position of a tile, in the tile's own space. A position the file counts but does not describe has type -1.</summary>
public sealed record TileDoor(int Type, float X, float Y, float Z, float Orientation);

/// <summary>One tile of a tileset.</summary>
public sealed class TilesetTile
{
    public int Id { get; }
    public string Model { get; }
    public string WalkMesh { get; }
    public string ImageMap2D { get; }
    /// <summary>The corners as the tile is modelled, before an area turns it.</summary>
    public TileCorners Corners { get; }
    /// <summary>The sides as the tile is modelled, before an area turns it.</summary>
    public TileEdges Edges { get; }
    public IReadOnlyList<TileDoor> Doors { get; }
    public int MainLight1 { get; }
    public int MainLight2 { get; }
    public int SourceLight1 { get; }
    public int SourceLight2 { get; }
    public bool AnimLoop1 { get; }
    public bool AnimLoop2 { get; }
    public bool AnimLoop3 { get; }
    public int Sounds { get; }
    public string PathNode { get; }
    public int Orientation { get; }
    public string VisibilityNode { get; }
    public int VisibilityOrientation { get; }
    public string DoorVisibilityNode { get; }
    public int DoorVisibilityOrientation { get; }

    /// <summary>
    /// A tile's doors: its Doors= count (a door without a section stays, Type -1: the game's own tilesets have some), unless
    /// it is more than <see cref="DoorSlack"/> past the TILEnDOOR0, TILEnDOOR1, ... sections the file has in a row: then
    /// that run (downloaded tilesets with Doors=1597059170, request 235).
    /// </summary>
    public static int DoorCount(Ini ini, int id)
    {
        int doors = ini.GetInt("TILE" + id, "Doors");
        int run = ini.Run("TILE" + id + "DOOR", doors);
        return doors - run > DoorSlack ? run : Math.Max(0, doors);
    }

    public const int DoorSlack = 8;

    internal TilesetTile(Ini ini, int id)
    {
        string s = "TILE" + id;
        Id = id;
        Model = ini.Get(s, "Model");
        WalkMesh = ini.Get(s, "WalkMesh");
        ImageMap2D = ini.Get(s, "ImageMap2D");
        TileCorner Corner(string key) => new(ini.Get(s, key), ini.GetInt(s, key + "Height"));
        Corners = new TileCorners(Corner("TopLeft"), Corner("TopRight"), Corner("BottomLeft"), Corner("BottomRight"));
        Edges = new TileEdges(ini.Get(s, "Top"), ini.Get(s, "Right"), ini.Get(s, "Bottom"), ini.Get(s, "Left"));
        Doors = Tileset.Each(DoorCount(ini, id), i =>
        {
            string d = s + "DOOR" + i;
            return ini.HasSection(d)
                ? new TileDoor(ini.GetInt(d, "Type"), ini.GetFloat(d, "X"), ini.GetFloat(d, "Y"), ini.GetFloat(d, "Z"), ini.GetFloat(d, "Orientation"))
                : new TileDoor(-1, 0, 0, 0, 0);
        });
        MainLight1 = ini.GetInt(s, "MainLight1");
        MainLight2 = ini.GetInt(s, "MainLight2");
        SourceLight1 = ini.GetInt(s, "SourceLight1");
        SourceLight2 = ini.GetInt(s, "SourceLight2");
        AnimLoop1 = ini.GetInt(s, "AnimLoop1") != 0;
        AnimLoop2 = ini.GetInt(s, "AnimLoop2") != 0;
        AnimLoop3 = ini.GetInt(s, "AnimLoop3") != 0;
        Sounds = ini.GetInt(s, "Sounds");
        PathNode = ini.Get(s, "PathNode");
        Orientation = ini.GetInt(s, "Orientation");
        VisibilityNode = ini.Get(s, "VisibilityNode");
        VisibilityOrientation = ini.GetInt(s, "VisibilityOrientation");
        DoorVisibilityNode = ini.Get(s, "DoorVisibilityNode");
        DoorVisibilityOrientation = ini.GetInt(s, "DoorVisibilityOrientation");
    }

    /// <summary>
    /// The corners and sides as they lie in an area once the tile is turned: <paramref name="orientation"/> is the
    /// area's Tile_Orientation, quarter turns counter-clockwise seen from above (what was on the right comes to the
    /// top), the way the area loader turns the model.
    /// </summary>
    public (TileCorners Corners, TileEdges Edges) Rotated(int orientation)
    {
        var c = Corners; var e = Edges;
        for (int i = orientation & 3; i > 0; i--)
        {
            c = new TileCorners(TopLeft: c.TopRight, TopRight: c.BottomRight, BottomLeft: c.TopLeft, BottomRight: c.BottomLeft);
            e = new TileEdges(Top: e.Right, Right: e.Bottom, Bottom: e.Left, Left: e.Top);
        }
        return (c, e);
    }
}
