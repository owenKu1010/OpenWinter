namespace OpenWinter.Aurora.Resources;

/// <summary>
/// Damaged archives (a fork addition): a hak or texture pack whose copy was cut short can't be read. Starting a module
/// still fails on one, unless the player was told which files are damaged and what goes wrong without them, and chose
/// to play anyway (<see cref="GoWithout"/>): then those files are left out and the rest loads.
/// </summary>
public sealed partial class ResMan
{
    /// <summary>What a damaged file is: decides what the player is told goes wrong without it.</summary>
    public enum DamagedKind { ModuleHak, PatchHak, TexturePack }

    /// <summary>Full paths of damaged files the player agreed to play without; any other damaged file still stops the load.</summary>
    public static readonly HashSet<string> GoWithout = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Damaged files this manager left out (they were in <see cref="GoWithout"/>).</summary>
    public readonly List<string> LeftOut = new();

    /// <summary>The EE texture packs every module reads, under data/txpk.</summary>
    static readonly string[] TexturePacks = { "Textures_Tpa", "Tiles_Tpa", "xp1_tex_tpa", "xp2_tex_tpa", "GUI_32bit", "XP1_GUI", "xp2_gui" };

    /// <summary>Adds an archive; a damaged one the player agreed to go without is left out instead of stopping the load.</summary>
    void AddArchive(string path)
    {
        ErfSource source;
        try { source = new ErfSource(path); }
        catch (InvalidDataException) when (GoWithout.Contains(Path.GetFullPath(path)))
        {
            LeftOut.Add(path);
            return;
        }
        Add(source);
    }

    /// <summary>
    /// The archives starting this module reads that can't be read: its haks, the patch haks (when they are in use) and the
    /// texture packs. The module file itself isn't listed: without it there's nothing to start. Empty when all are fine
    /// or the module can't be read.
    /// </summary>
    public static IReadOnlyList<(string Path, DamagedKind Kind)> DamagedContent(GamePaths paths, string modulePath)
    {
        var files = new List<(string, DamagedKind)>();
        try
        {
            IResourceSource module = Directory.Exists(modulePath) ? new DirectorySource(modulePath) : new ErfSource(modulePath);
            using (module as IDisposable)
                if (module.Read(ResKey.Of("module", ResType.Ifo)) is { } bytes)
                    foreach (var hak in ModuleHaks(Formats.Gff.Read(bytes)))
                        if (hak.Length > 0 && paths.Hak(hak) is { Length: > 0 } p && File.Exists(p)) files.Add((p, DamagedKind.ModuleHak));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { }
        if (UsePatchHaks) files.AddRange(PatchHakPaths(paths).Select(p => (p, DamagedKind.PatchHak)));
        foreach (var pack in TexturePacks)
            if (Path.Combine(paths.GameRoot, "data", "txpk", pack + ".erf") is var p && File.Exists(p)) files.Add((p, DamagedKind.TexturePack));
        return files.Where(f => Damaged(f.Item1)).Select(f => (Path.GetFullPath(f.Item1), f.Item2)).Distinct().ToList();
    }

    static bool Damaged(string path)
    {
        try { using var _ = new ErfSource(path); return false; }
        catch (InvalidDataException) { return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }    // not ours to judge: the load says
    }

    /// <summary>The installed patch haks userpatch.ini names, in its order.</summary>
    static IEnumerable<string> PatchHakPaths(GamePaths paths)
    {
        var ini = Path.Combine(paths.UserRoot, "userpatch.ini");
        if (!File.Exists(ini)) yield break;
        foreach (var name in PatchNames(File.ReadLines(ini, System.Text.Encoding.UTF8)))
            if ((GamePaths.Find(Path.Combine(paths.UserRoot, "patch"), name + ".hak") ?? paths.Hak(name)) is { Length: > 0 } path && File.Exists(path))
                yield return path;
    }
}
