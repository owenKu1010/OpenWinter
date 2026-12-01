using System.Text;

namespace OpenWinter.Aurora.Resources;

/// <summary>
/// Content the player adds to the game, as NWN:EE reads it (a fork addition): Steam Workshop subscriptions (their
/// override folders under the player's own, their haks where a module's isn't in the hak folders) and the patch haks of
/// userpatch.ini, over the module's haks. Both are off in tests and tools, so what a machine happens to have installed
/// doesn't change their results; the client and the dedicated server turn them on from their settings.
/// </summary>
public sealed partial class ResMan
{
    public static bool UseWorkshop, UsePatchHaks;

    /// <summary>The patch haks in use, in the order of the file (the first wins).</summary>
    public readonly List<string> PatchHaks = new();

    /// <summary>Patch haks the file names that aren't installed.</summary>
    public readonly List<string> MissingPatchHaks = new();

    /// <summary>The file of a module's hak: the usual folders, then the Workshop.</summary>
    string HakPath(string name) => UseWorkshop ? FindOptionalHak(name) ?? Paths.Hak(name) : Paths.Hak(name);

    void AddPatchHaks()
    {
        if (!UsePatchHaks) return;
        var ini = Path.Combine(Paths.UserRoot, "userpatch.ini");
        if (!File.Exists(ini)) return;
        foreach (var name in PatchNames(File.ReadLines(ini, Encoding.UTF8)))
        {
            var path = GamePaths.Find(Path.Combine(Paths.UserRoot, "patch"), name + ".hak") ?? HakPath(name);
            if (!File.Exists(path)) { MissingPatchHaks.Add(name); continue; }
            Add(new ErfSource(path));
            PatchHaks.Add(name);
        }
    }

    /// <summary>The names in the [Patch] section (PatchFile000=name), in the order of their lines.</summary>
    public static List<string> PatchNames(IEnumerable<string> lines)
    {
        var names = new List<string>();
        bool inside = false;
        foreach (var raw in lines)
        {
            string line = raw.Trim('\uFEFF', ' ', '\t', '\r');
            if (line.Length == 0 || line[0] is ';' or '#') continue;
            if (line[0] == '[') { inside = line.Equals("[Patch]", StringComparison.OrdinalIgnoreCase); continue; }
            int eq = line.IndexOf('=');
            if (!inside || eq <= 0 || !line.StartsWith("PatchFile", StringComparison.OrdinalIgnoreCase)) continue;
            string name = line[(eq + 1)..].Trim().Trim('"');
            if (name.EndsWith(".hak", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
            if (GamePaths.IsPlainName(name) && !names.Contains(name, StringComparer.OrdinalIgnoreCase)) names.Add(name);
        }
        return names;
    }

    void AddWorkshopOverrides()
    {
        if (!UseWorkshop) return;
        var root = Path.GetFullPath(Path.Combine(Paths.GameRoot, "..", "..", "workshop", "content", SteamApp));
        if (!Directory.Exists(root)) return;
        foreach (var item in Directory.GetDirectories(root).Order(StringComparer.Ordinal))
            if (Path.Combine(item, "override") is var folder && Directory.Exists(folder)) Add(new DirectorySource(folder));
    }
}
