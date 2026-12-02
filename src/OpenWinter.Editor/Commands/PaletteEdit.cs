using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>A category of a custom palette: the number blueprints name it by (their PaletteID), and its place in the tree.</summary>
public sealed record PaletteCategory(byte Id, string Path);

/// <summary>
/// The custom palettes (the "…palcus" files): a tree whose leaves are categories, each with a
/// number. A blueprint of the module names its category by that number. The module keeps its
/// own copy of a palette once a category is added to it.
/// </summary>
public static class PaletteEdit
{
    /// <summary>Put after a kind's palette name ("placeablepal") for its custom palette.</summary>
    public const string Custom = "cus";
    public const string PaletteId = "PaletteID";

    /// <summary>Every category, in tree order, with the names of the branches above it.</summary>
    public static List<PaletteCategory> Categories(GffDocument itp, Func<uint, string?>? talk, Func<byte[], string> decode)
    {
        var found = new List<PaletteCategory>();
        Walk(itp.Root.GetList("MAIN"), "", talk, decode, found, 0);
        return found;
    }

    /// <summary>A BYTE field as a number: a file read gives a byte, a field set here a uint.</summary>
    public static uint? Num(GffStruct node, string field) => node.Find(field)?.Value switch
    {
        byte b => b, uint u => u, int i when i >= 0 => (uint)i, ushort h => h, _ => null,
    };

    static string NameOf(GffStruct node, Func<uint, string?>? talk, Func<byte[], string> decode) =>
        node.GetRaw("NAME") is { Length: > 0 } name ? decode(name)
        : node.Find("STRREF")?.Value is uint id && talk?.Invoke(id) is { Length: > 0 } said ? said : "?";

    static void Walk(List<GffStruct> list, string above, Func<uint, string?>? talk, Func<byte[], string> decode, List<PaletteCategory> found, int depth)
    {
        if (depth > 16) return;
        foreach (var node in list)
        {
            string path = above.Length == 0 ? NameOf(node, talk, decode) : above + " / " + NameOf(node, talk, decode);
            if (Num(node, "ID") is uint id && node.Find("RESREF") == null) found.Add(new PaletteCategory((byte)id, path));
            if (node.Find("LIST") != null) Walk(node.GetList("LIST"), path, talk, decode, found, depth + 1);
        }
    }

    static bool Holds(List<GffStruct> list, GffStruct node, out List<GffStruct> owner, int depth = 0)
    {
        owner = list;
        if (list.Contains(node)) return true;
        if (depth > 16) return false;
        foreach (var n in list)
            if (n.Find("LIST") != null && Holds(n.GetList("LIST"), node, out owner, depth + 1)) return true;
        return false;
    }

    static IEnumerable<GffStruct> All(List<GffStruct> list, int depth = 0) =>
        depth > 16 ? [] : list.SelectMany(n => n.Find("LIST") != null ? [n, .. All(n.GetList("LIST"), depth + 1)] : new[] { n });

    /// <summary>
    /// The palette with a new category beside category <paramref name="beside"/>, and the number
    /// it got. Null when that category is not in it or all 256 numbers are taken.
    /// </summary>
    public static (byte[] Data, byte Id)? AddCategory(byte[] palette, byte beside, byte[] name)
    {
        var doc = GffDocument.Load(palette);
        var main = doc.Root.GetList("MAIN");
        var nodes = All(main).ToList();
        var used = nodes.Where(n => Num(n, "ID") is uint && n.Find("RESREF") == null).Select(n => Num(n, "ID")!.Value).ToHashSet();
        var near = nodes.FirstOrDefault(n => n.Find("RESREF") == null && Num(n, "ID") is uint v && v == beside);
        if (near == null || !Holds(main, near, out var owner)) return null;
        int free = Enumerable.Range(0, 256).FirstOrDefault(i => !used.Contains((uint)i), -1);
        if (free < 0) return null;
        var node = new GffStruct { Id = near.Id };
        node.Set("NAME", GffType.String, name);
        node.Set("ID", GffType.Byte, (uint)free);
        owner.Insert(owner.IndexOf(near) + 1, node);
        return (doc.Serialize(), (byte)free);
    }

    static GffStruct? CategoryNode(GffDocument doc, byte id) =>
        All(doc.Root.GetList("MAIN")).FirstOrDefault(n => n.Find("RESREF") == null && Num(n, "ID") is uint v && v == id);

    /// <summary>The palette with category <paramref name="id"/> named anew. Null when it is not there.</summary>
    public static byte[]? RenameCategory(byte[] palette, byte id, byte[] name)
    {
        var doc = GffDocument.Load(palette);
        if (CategoryNode(doc, id) is not { } node) return null;
        node.Fields.RemoveAll(f => f.Label == "STRREF");
        node.Set("NAME", GffType.String, name);
        return doc.Serialize();
    }

    /// <summary>The palette without category <paramref name="id"/>. Null when it is not there or still holds anything.</summary>
    public static byte[]? RemoveCategory(byte[] palette, byte id)
    {
        var doc = GffDocument.Load(palette);
        var main = doc.Root.GetList("MAIN");
        if (CategoryNode(doc, id) is not { } node || node.GetList("LIST").Count > 0 || !Holds(main, node, out var owner)) return null;
        owner.Remove(node);
        return doc.Serialize();
    }

    /// <summary>Puts a blueprint in a category. Null when it is there already.</summary>
    public static IEditCommand? SetCategory(GffStruct blueprint, byte id, string label) =>
        Num(blueprint, PaletteId) is uint now && now == id ? null : new SetFieldCommand(blueprint, PaletteId, GffType.Byte, (uint)id, label);
}
