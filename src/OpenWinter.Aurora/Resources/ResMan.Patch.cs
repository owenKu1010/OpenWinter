using System.Text;
using OpenWinter.Aurora.Formats;

namespace OpenWinter.Aurora.Resources;

/// <summary>
/// Patch haks (a fork addition, NWN:EE's <c>userpatch.ini</c>): the player lists extra haks in
/// <c>用户目录\userpatch.ini</c> and they are loaded <b>before</b> the module's haks, so they win over them.
/// That is how a HD model pack or a server's rule patch is installed once for every module.
/// </summary>
// FORK(zh-content): 整个文件是分叉新增，上游合并时请保留。`grep -rn "FORK(zh" src client` 可找全部分叉点。
public sealed partial class ResMan
{
    /// <summary>The patch haks this manager loaded, in file order.</summary>
    public readonly List<string> PatchHaks = new();

    /// <summary>Patch haks listed in userpatch.ini that could not be found anywhere.</summary>
    public readonly List<string> MissingPatch = new();

    /// <summary>
    /// Resolves a hak name the way the original does: the user's hak folder, the install's data\hak, then the
    /// Steam Workshop subscriptions (steamapps\workshop\content\704450\&lt;item&gt;\hak).
    /// </summary>
    public string? ResolveHak(string name) => FindOptionalHak(name);

    /// <summary>
    /// Where a userpatch.ini entry lives: <c>用户目录\patch\&lt;name&gt;.hak</c> first (the original's patch folder),
    /// then the usual hak folders and the Steam Workshop.
    /// </summary>
    public string? ResolvePatchHak(string name)
    {
        if (!GamePaths.IsPlainName(name)) return null;
        if (GamePaths.Find(Path.Combine(Paths.UserRoot, "patch"), name + ".hak") is { } inPatch) return inPatch;
        return ResolveHak(name);
    }

    /// <summary>
    /// Reads 用户目录\userpatch.ini and adds its [Patch] haks. Added before the module's haks, so they override them;
    /// added after the development folder, which still wins. Does nothing when the file is absent.
    /// </summary>
    public void AddPatchHaks()
    {
        var ini = Path.Combine(Paths.UserRoot, "userpatch.ini");
        if (!File.Exists(ini)) return;
        foreach (var name in ReadPatchList(ini))
        {
            var path = ResolvePatchHak(name);
            if (path is null || path.Length == 0) { MissingPatch.Add(name); continue; }
            Add(new ErfSource(path));
            PatchHaks.Add(name);
        }
    }

    /// <summary>PatchFileNNN=name entries of the [Patch] section, in file order. Comments and blank lines skipped.</summary>
    static List<string> ReadPatchList(string path)
    {
        var names = new List<string>();
        bool inPatch = false;
        foreach (var raw in File.ReadLines(path, Encoding.UTF8))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] is ';' or '#') continue;
            if (line[0] == '[' && line[^1] == ']')
            {
                inPatch = line[1..^1].Trim().Equals("Patch", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (!inPatch) continue;
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            if (!key.StartsWith("PatchFile", StringComparison.OrdinalIgnoreCase)) continue;
            var value = line[(eq + 1)..].Trim().Trim('"');
            if (value.Length > 0 && GamePaths.IsPlainName(value) && !names.Contains(value, StringComparer.OrdinalIgnoreCase))
                names.Add(value);
        }
        return names;
    }
}
