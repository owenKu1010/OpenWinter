using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Browse;

/// <summary>One area of a module, as the area list shows it.</summary>
public sealed record AreaEntry(string ResRef, string Name, int Width, int Height, string Tileset, ErfItem? Are, ErfItem? Git);

/// <summary>What a module holds, for the editor's browser: its areas in module order and its resources by type.</summary>
public sealed class ModuleIndex
{
    /// <summary>Resource type numbers the browser needs to know by name.</summary>
    public const ushort Ifo = 2014, Are = 2012, Git = 2023;

    public string Name { get; private set; } = "";
    public string EntryArea { get; private set; } = "";
    public List<string> Haks { get; } = new();
    public List<AreaEntry> Areas { get; } = new();
    /// <summary>Every resource, grouped by type number, names in order.</summary>
    public SortedDictionary<ushort, List<ErfItem>> ByType { get; } = new();
    /// <summary>Resources that look like GFF but could not be read, with the reason.</summary>
    public List<(ErfItem Item, string Reason)> Unreadable { get; } = new();

    /// <summary>
    /// Reads the index. <paramref name="talk"/> resolves a talk-table reference for names that
    /// carry no text of their own; it may return null.
    /// </summary>
    public static ModuleIndex Build(ModuleFile module, Func<uint, string?>? talk = null)
    {
        var index = new ModuleIndex();
        foreach (var item in module.Archive.Items)
        {
            if (!index.ByType.TryGetValue(item.Type, out var list)) index.ByType[item.Type] = list = new();
            list.Add(item);
        }
        foreach (var list in index.ByType.Values) list.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));

        var listed = new List<string>();
        if (module.Archive.Find("module", Ifo) is { } ifoItem && index.Read(module, ifoItem) is { } ifo)
        {
            index.Name = module.Text(ifo.Root.Find("Mod_Name")?.Value as GffLocString, talk);
            index.EntryArea = ResRef(ifo.Root.GetRaw("Mod_Entry_Area"));
            foreach (var hak in ifo.Root.GetList("Mod_HakList")) index.Haks.Add(module.Text(hak.GetRaw("Mod_Hak") ?? []));
            foreach (var a in ifo.Root.GetList("Mod_Area_list"))
                if (ResRef(a.GetRaw("Area_Name")) is { Length: > 0 } resref) listed.Add(resref);
        }
        // Areas the module file does not list are still in the archive; show them after the listed ones.
        var seen = new HashSet<string>(listed, StringComparer.OrdinalIgnoreCase);
        if (index.ByType.TryGetValue(Are, out var ares))
            foreach (var item in ares)
                if (seen.Add(item.Name)) listed.Add(item.Name);

        foreach (var resref in listed)
        {
            ErfItem? are = module.Archive.Find(resref, Are), git = module.Archive.Find(resref, Git);
            var root = are == null ? null : index.Read(module, are)?.Root;
            string name = root == null ? "" : module.Text(root.Find("Name")?.Value as GffLocString, talk);
            index.Areas.Add(new AreaEntry(resref, name.Length > 0 ? name : resref,
                (int)(root?.GetUInt("Width") ?? 0), (int)(root?.GetUInt("Height") ?? 0), ResRef(root?.GetRaw("Tileset")), are, git));
        }
        return index;
    }

    GffDocument? Read(ModuleFile module, ErfItem item)
    {
        try { return module.Gff(item); }
        catch (GffFormatException e)
        {
            Unreadable.Add((item, e.Message));
            return null;
        }
    }

    static string ResRef(byte[]? raw) => raw == null ? "" : System.Text.Encoding.Latin1.GetString(raw).ToLowerInvariant();
}
