using System.Text;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// Work on the module as a whole: who names a blueprint, the hak list, and moving resources
/// out to an ERF file and in from one (the ERF format as its public description gives it).
/// </summary>
public static class ModuleTools
{
    public const string HakList = "Mod_HakList", Hak = "Mod_Hak", CustomTlk = "Mod_CustomTlk";

    static readonly HashSet<ushort> GffTypes = [2012, 2014, 2023, 2025, 2027, 2029, 2032, 2035, 2038, 2040, 2042, 2044, 2046, 2051, 2056, 2058];

    /// <summary>The bytes of a resource as last edited, unsaved changes included.</summary>
    public static byte[] Current(ModuleFile module, ErfItem item) =>
        module.Opened(item) is { } doc && doc.IsModified() ? doc.ToBytes() : module.Archive.Read(item);

    // ---- who names a blueprint ----

    /// <summary>
    /// The resources of the module, other than the blueprint itself, with a resource name
    /// field that names it: encounters, stores, creatures holding it, objects placed from it.
    /// Each as "name.ext". Files that cannot be read are passed over.
    /// </summary>
    public static List<string> Users(ModuleFile module, string name, ushort type, Func<ushort, string> extension)
    {
        var found = new List<string>();
        foreach (var item in module.Archive.Items)
        {
            if (!GffTypes.Contains(item.Type) || (item.Type == type && item.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
            GffStruct root;
            try { root = module.Gff(item).Root; }
            catch (Exception e) when (e is GffFormatException or IOException or InvalidDataException or EndOfStreamException) { continue; }
            if (Names(root, name)) found.Add(item.Name + "." + extension(item.Type));
        }
        return found;
    }

    static bool Names(GffStruct node, string name)
    {
        foreach (var f in node.Fields)
            switch (f.Value)
            {
                case byte[] raw when f.Type == GffType.ResRef && Encoding.Latin1.GetString(raw).Equals(name, StringComparison.OrdinalIgnoreCase): return true;
                case GffStruct s when Names(s, name): return true;
                case List<GffStruct> list when list.Any(s => Names(s, name)): return true;
            }
        return false;
    }

    // ---- the hak list ----

    public static List<GffStruct> HaksOf(GffStruct ifo) => ifo.GetList(HakList);
    public static string HakName(GffStruct entry) => Encoding.Latin1.GetString(entry.GetRaw(Hak) ?? []);

    /// <summary>A hak name the game can find: 1 to 16 letters, digits, '_' or '-'.</summary>
    public static bool IsHakName(string name) => name.Length is > 0 and <= 16 && name.All(c => c < 0x80 && (char.IsLetterOrDigit(c) || c is '_' or '-'));

    /// <summary>Puts a hak at the end of the list. Null when the list holds it already; throws <see cref="ArgumentException"/> for a name the game cannot find.</summary>
    public static IEditCommand? AddHak(GffStruct ifo, string name, string label)
    {
        if (!IsHakName(name)) throw new ArgumentException(name);
        var list = HaksOf(ifo);
        if (list.Any(e => HakName(e).Equals(name, StringComparison.OrdinalIgnoreCase))) return null;
        var entry = new GffStruct { Id = 8 };
        entry.Set(Hak, GffType.String, Encoding.ASCII.GetBytes(name));
        return new InsertStructCommand(ifo, HakList, list.Count, entry, label);
    }

    public static IEditCommand? RemoveHak(GffStruct ifo, int index, string label)
    {
        var list = HaksOf(ifo);
        return index < 0 || index >= list.Count ? null : new RemoveStructCommand(ifo, HakList, list[index], label);
    }

    /// <summary>Moves a hak one place up the list, where the game looks first. Null for the first.</summary>
    public static IEditCommand? RaiseHak(GffStruct ifo, int index, string label)
    {
        var list = HaksOf(ifo);
        if (index <= 0 || index >= list.Count) return null;
        var entry = list[index];
        return new CompositeCommand(label, [new RemoveStructCommand(ifo, HakList, entry, label), new InsertStructCommand(ifo, HakList, index - 1, entry, label)]);
    }

    // ---- ERF files ----

    /// <summary>An archive with nothing in it, of the type given ("ERF ", "HAK ", "MOD ").</summary>
    public static byte[] Empty(string fileType)
    {
        var header = new byte[160];
        Encoding.ASCII.GetBytes(fileType.PadRight(4)[..4] + "V1.0").CopyTo(header, 0);
        BitConverter.GetBytes(160u).CopyTo(header, 20);
        BitConverter.GetBytes(160u).CopyTo(header, 24);
        BitConverter.GetBytes(160u).CopyTo(header, 28);
        return header;
    }

    /// <summary>Writes the resources, as last edited, to a new ERF file.</summary>
    public static void Export(ModuleFile module, IEnumerable<ErfItem> items, string path)
    {
        var erf = ErfArchive.FromBytes(Empty("ERF "));
        foreach (var item in items) erf.Add(item.Name, item.Type, Current(module, item));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp = path + ".part";
        using (var f = File.Create(temp)) erf.WriteTo(f);
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>What an import would do: the change (null when nothing comes in), and the names it adds, replaces and leaves out.</summary>
    public sealed record ImportPlan(IEditCommand? Command, List<string> Added, List<string> Replaced, List<string> Kept);

    /// <summary>
    /// Brings every resource of an ERF (or hak, or module) file into the module, as one change.
    /// A resource the module has already is replaced when <paramref name="replace"/>, else left
    /// as the module has it.
    /// </summary>
    const ushort Ifo = 2014;

    public static ImportPlan Import(ModuleFile module, string path, bool replace, Func<ushort, string> extension, string label)
    {
        using var erf = ErfArchive.Open(path);
        var parts = new List<IEditCommand>();
        List<string> added = [], replaced = [], kept = [];
        foreach (var item in erf.Items)
        {
            string file = item.Name + "." + extension(item.Type);
            // A module's own description never comes in: the module keeps its own.
            if (item.Type == Ifo) { kept.Add(file); continue; }
            var data = erf.Read(item);
            if (item.Type == JournalEdit.Jrl && module.Archive.Find(item.Name, item.Type) is { } journal)
            {
                // Journals are joined quest by quest rather than one put in place of the other.
                var merged = JournalEdit.Merge(module.Gff(journal), GffDocument.Load(data).Root, replace, label);
                if (merged.Command != null) parts.Add(merged.Command);
                if (merged.Added > 0) added.Add($"{file} +{merged.Added}");
                if (merged.Replaced > 0) replaced.Add($"{file} {merged.Replaced}");
                if (merged.Kept > 0) kept.Add($"{file} {merged.Kept}");
                continue;
            }
            if (module.Archive.Find(item.Name, item.Type) != null)
            {
                if (!replace) { kept.Add(file); continue; }
                parts.Add(new RemoveResourceCommand(module, item.Name, item.Type, label));
                replaced.Add(file);
            }
            else added.Add(file);
            parts.Add(new AddResourceCommand(module, item.Name, item.Type, data, label));
        }
        return new ImportPlan(parts.Count == 0 ? null : new CompositeCommand(label, parts), added, replaced, kept);
    }
}
