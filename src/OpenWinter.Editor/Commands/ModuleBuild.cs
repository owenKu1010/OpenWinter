using System.Text;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// Building the module: which scripts to compile, and the resources its files name that
/// neither the module nor the game has (event scripts, conversations, the starting area).
/// </summary>
public static class ModuleBuild
{
    public const ushort Are = 2012, Dlg = 2029, Uti = 2025, Utc = 2027, Wav = 4, Git = 2023, Ute = 2040, Uts = 2035, Ifo = 2014;

    static readonly HashSet<ushort> GffTypes = [2012, 2014, 2023, 2025, 2027, 2029, 2032, 2035, 2038, 2040, 2042, 2044, 2046, 2051, 2056, 2058];
    static readonly HashSet<string> ScriptFields = new(StringComparer.OrdinalIgnoreCase) { "Active", "Script", "EndConversation", "EndConverAbort" };

    public readonly record struct Missing(string From, string Field, string Name, ushort Type);

    /// <summary>
    /// The kind of resource a ResRef field names, by its label and the kind of file it is in;
    /// 0 when it is none this check knows. Items held, sold or worn name item blueprints; an
    /// encounter's creatures name creature blueprints; a sound object's sounds name wave files.
    /// </summary>
    public static ushort Wants(string label, ushort file = 0) =>
        label.Equals("InventoryRes", StringComparison.OrdinalIgnoreCase) || label.Equals("EquippedRes", StringComparison.OrdinalIgnoreCase) ? Uti
        : label.Equals("ResRef", StringComparison.OrdinalIgnoreCase) && file is Ute or Git ? Utc
        : label.Equals("Sound", StringComparison.OrdinalIgnoreCase) && file is Uts or Git ? Wav
        : label.Equals("Conversation", StringComparison.OrdinalIgnoreCase) ? Dlg
        : label.Equals("Mod_Entry_Area", StringComparison.OrdinalIgnoreCase) ? Are
        : ScriptFields.Contains(label) || label.StartsWith("On", StringComparison.Ordinal) || label.StartsWith("Mod_On", StringComparison.Ordinal)
            || label.StartsWith("Script", StringComparison.Ordinal) ? ScriptEdit.Ncs
        : (ushort)0;

    /// <summary>
    /// What the module's files name that is nowhere: a script counts as there when the module
    /// has its source or its compiled file, or the game has the compiled file.
    /// </summary>
    public static List<Missing> MissingResources(ModuleFile module, Func<string, ushort, bool> gameHas, Func<ushort, string> extension)
    {
        bool Has(string name, ushort type) =>
            module.Archive.Find(name, type) != null || type == ScriptEdit.Ncs && module.Archive.Find(name, ScriptEdit.Nss) != null || gameHas(name, type);
        var missing = new List<Missing>();
        var seen = new HashSet<(string, string, string)>();
        foreach (var item in module.Archive.Items)
        {
            if (!GffTypes.Contains(item.Type)) continue;
            GffStruct root;
            try { root = (module.Opened(item) ?? module.Gff(item)).Root; }
            catch (Exception e) when (e is GffFormatException or IOException or InvalidDataException or EndOfStreamException) { continue; }
            string from = item.Name + "." + extension(item.Type);
            void Walk(GffStruct node)
            {
                foreach (var f in node.Fields)
                    switch (f.Value)
                    {
                        case byte[] raw when f.Type == GffType.ResRef && raw.Length > 0:
                            string name = Encoding.Latin1.GetString(raw).TrimEnd('\0');
                            ushort type = Wants(f.Label, item.Type);
                            if (name.Length > 0 && type != 0 && !Has(name, type) && seen.Add((from, f.Label, name.ToLowerInvariant()))) missing.Add(new(from, f.Label, name, type));
                            break;
                        case GffStruct s: Walk(s); break;
                        case List<GffStruct> list: foreach (var s in list) Walk(s); break;
                    }
            }
            Walk(root);
        }
        return missing;
    }

    /// <summary>
    /// What is wrong with where the module starts: no starting area, a starting area the
    /// module does not have, or a starting point outside that area's tiles (10 m each).
    /// Texts in English for the caller to translate, with {0}-style places filled.
    /// </summary>
    public static List<(string Text, object[] Args)> StartProblems(ModuleFile module)
    {
        var problems = new List<(string, object[])>();
        if (module.Archive.Find("module", Ifo) is not { } ifoItem) { problems.Add(("The module has no module.ifo.", [])); return problems; }
        GffStruct ifo;
        try { ifo = (module.Opened(ifoItem) ?? module.Gff(ifoItem)).Root; }
        catch (Exception e) when (e is GffFormatException or IOException or InvalidDataException or EndOfStreamException) { problems.Add(("module.ifo cannot be read.", [])); return problems; }
        string area = Encoding.Latin1.GetString(ifo.GetRaw("Mod_Entry_Area") ?? []).TrimEnd('\0');
        if (area.Length == 0) { problems.Add(("No starting area is chosen.", [])); return problems; }
        if (module.Archive.Find(area, Are) is not { } are) { problems.Add(("The starting area {0} is not in the module.", [area])); return problems; }
        GffStruct root;
        try { root = (module.Opened(are) ?? module.Gff(are)).Root; }
        catch (Exception e) when (e is GffFormatException or IOException or InvalidDataException or EndOfStreamException) { return problems; }
        double width = Number(root.Find("Width")?.Value) * 10.0, height = Number(root.Find("Height")?.Value) * 10.0;
        double x = Number(ifo.Find("Mod_Entry_X")?.Value), y = Number(ifo.Find("Mod_Entry_Y")?.Value);
        if (x < 0 || y < 0 || x > width || y > height)
            problems.Add(("The starting point ({0}, {1}) is outside the starting area {2}, which is {3} by {4} m.", [Math.Round(x, 1), Math.Round(y, 1), area, width, height]));
        return problems;
    }

    static double Number(object? value) => value switch { float f => f, double d => d, uint u => u, int i => i, _ => 0 };
}
