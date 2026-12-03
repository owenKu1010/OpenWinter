using System.Text;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Browse;

/// <summary>One row of a blueprint palette: a category with rows under it, or a blueprint.</summary>
public sealed class PaletteEntry
{
    public string Name = "";
    /// <summary>The blueprint's resource name; empty for a category.</summary>
    public string ResRef = "";
    public List<PaletteEntry> Children = new();
    public bool IsBlueprint => ResRef.Length > 0;

    public int Count() => IsBlueprint ? 1 : Children.Sum(c => c.Count());
}

/// <summary>A kind of blueprint: its file type and the name its palette files begin with.</summary>
public sealed record BlueprintKind(AreaObjectKind Kind, string Extension, ushort Type, string Palette);

/// <summary>
/// The blueprint palettes (<c>.itp</c>): a tree under <c>MAIN</c>; each node has a name
/// (<c>NAME</c>, or <c>STRREF</c> into the talk table), categories a <c>LIST</c> of nodes,
/// blueprints a <c>RESREF</c>. The game's standard palette of a kind is named with
/// <c>std</c> after the kind's palette name.
/// </summary>
public static class BlueprintPalette
{
    public const ushort Itp = 2030;

    public static readonly BlueprintKind[] Kinds =
    [
        new(AreaObjectKind.Creature, "utc", 2027, "creaturepal"),
        new(AreaObjectKind.Door, "utd", 2042, "doorpal"),
        new(AreaObjectKind.Encounter, "ute", 2040, "encounterpal"),
        new(AreaObjectKind.Item, "uti", 2025, "itempal"),
        new(AreaObjectKind.Placeable, "utp", 2044, "placeablepal"),
        new(AreaObjectKind.Sound, "uts", 2035, "soundpal"),
        new(AreaObjectKind.Store, "utm", 2051, "storepal"),
        new(AreaObjectKind.Trigger, "utt", 2032, "triggerpal"),
        new(AreaObjectKind.Waypoint, "utw", 2058, "waypointpal"),
    ];

    public static BlueprintKind Of(AreaObjectKind kind) => Kinds.First(k => k.Kind == kind);

    /// <summary>
    /// The palette's tree, without the categories that hold no blueprint. Names come from the
    /// node's own text, else the talk table, else the resource name. With <paramref name="exists"/>,
    /// blueprints it does not know are left out: a palette lists what an installation may lack.
    /// </summary>
    public static List<PaletteEntry> Read(GffDocument itp, Func<uint, string?>? talk, Func<byte[], string> decode, Func<string, bool>? exists = null)
    {
        var rows = ReadList(itp.Root.GetList("MAIN"), talk, decode, 0);
        Prune(rows, exists);
        return rows;
    }

    static List<PaletteEntry> ReadList(List<GffStruct> list, Func<uint, string?>? talk, Func<byte[], string> decode, int depth)
    {
        var rows = new List<PaletteEntry>(list.Count);
        if (depth > 16) return rows; // a palette is a few levels deep; more is a damaged file
        foreach (var node in list)
        {
            var row = new PaletteEntry { ResRef = node.GetRaw("RESREF") is { } r ? Encoding.Latin1.GetString(r).ToLowerInvariant() : "" };
            if (node.GetRaw("NAME") is { Length: > 0 } name) row.Name = decode(name);
            else if (node.Find("STRREF")?.Value is uint id && talk?.Invoke(id) is { Length: > 0 } said) row.Name = said;
            if (row.Name.Length == 0) row.Name = row.ResRef;
            if (!row.IsBlueprint) row.Children = ReadList(node.GetList("LIST"), talk, decode, depth + 1);
            rows.Add(row);
        }
        return rows;
    }

    static void Prune(List<PaletteEntry> rows, Func<string, bool>? exists)
    {
        foreach (var row in rows) Prune(row.Children, exists);
        rows.RemoveAll(r => r.IsBlueprint ? exists != null && !exists(r.ResRef) : r.Children.Count == 0);
    }

    /// <summary>Every blueprint named anywhere in the tree.</summary>
    public static IEnumerable<PaletteEntry> Blueprints(IEnumerable<PaletteEntry> rows) =>
        rows.SelectMany(r => r.IsBlueprint ? [r] : Blueprints(r.Children));
}
