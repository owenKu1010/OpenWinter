using System.Collections.Concurrent;
using OpenWinter.Aurora.Formats;

namespace OpenWinter.Aurora.Resources;

/// <summary>Where a game install and a user's content folder live.</summary>
public sealed record GamePaths(string GameRoot, string UserRoot, string Language = "en")
{
    /// <summary>
    /// The folder under "modules" that holds the copies made to play with the class and race expansion pack.
    /// They keep their originals' names, so a chapter among them looks for the next one beside itself first.
    /// </summary>
    public const string PackEditionFolder = "owpack";

    /// <summary>
    /// One of the user's data folders ("modules", "hak", "override", ...): where nwn.ini's [Alias] moved it, as the
    /// original reads it, otherwise the folder of that name under <see cref="UserRoot"/>.
    /// </summary>
    public string UserFolder(string name) => UserFolders.Alias(UserRoot, name) ?? Path.Combine(UserRoot, name);

    /// <summary>
    /// The hak's file. Names come from modules and servers, so one that is not a plain file name (a path, a drive,
    /// "..") resolves to nothing: the returned path is empty and does not exist.
    /// </summary>
    public string Hak(string name) => !IsPlainName(name) ? "" :
        Find(UserFolder("hak"), name + ".hak")
        ?? Find(Path.Combine(GameRoot, "data", "hak"), name + ".hak")
        ?? Find(Path.Combine(GameRoot, "data", "hk"), name + ".hak") // where the install keeps the premium modules' haks
        ?? Workshop("hak", name + ".hak")
        ?? Path.Combine(GameRoot, "data", "hak", name + ".hak");

    public string? Tlk(string name) => !IsPlainName(name) ? null :
        Find(UserFolder("tlk"), name + ".tlk") ?? Find(Path.Combine(GameRoot, "data", "tlk"), name + ".tlk")
        ?? Workshop("tlk", name + ".tlk");

    /// <summary>
    /// A file in that folder of a Steam Workshop subscription (CEP and the like), which the game loads in place;
    /// null without one, or when the game isn't a Steam install.
    /// </summary>
    string? Workshop(string folder, string file)
    {
        return UseWorkshop ? WorkshopItems().Select(item => Find(Path.Combine(item, folder), file)).FirstOrDefault(f => f != null) : null;
    }

    const string SteamApp = "704450";

    /// <summary>Whether haks and TLKs that aren't in the usual folders are looked for in the Workshop (the player's option).</summary>
    public static bool UseWorkshop = true;

    /// <summary>The folders of the Steam Workshop subscriptions, in a stable order.</summary>
    internal IEnumerable<string> WorkshopItems()
    {
        if (GameRoot.Length == 0) return [];
        var items = Path.GetFullPath(Path.Combine(GameRoot, "..", "..", "workshop", "content", SteamApp));
        return Directory.Exists(items) ? Directory.GetDirectories(items).Order(StringComparer.Ordinal) : [];
    }

    /// <summary>
    /// A file in a folder, matched without regard to case as modules name haks, TLKs and modules by resref
    /// while the files on disk keep whatever case they were made with. Null when missing.
    /// </summary>
    public static string? Find(string folder, string file)
    {
        if (!IsPlainName(file)) return null;
        var exact = Path.Combine(folder, file);
        if (File.Exists(exact)) return exact;
        if (OperatingSystem.IsWindows() || !Directory.Exists(folder)) return null;
        return Directory.EnumerateFiles(folder).FirstOrDefault(f => string.Equals(Path.GetFileName(f), file, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// A name that stays inside the folder it is looked up in: not empty, no directory separators, drive or stream
    /// colon, or characters invalid in file names, and not "." or "..".
    /// </summary>
    public static bool IsPlainName(string name) =>
        name.Length > 0 && name != "." && name != ".." && name.IndexOfAny(Unsafe) < 0 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    static readonly char[] Unsafe = { '/', '\\', ':', '\0' };

    /// <summary>
    /// <paramref name="relative"/> under <paramref name="root"/>, or null when it is rooted or climbs out of it.
    /// </summary>
    public static string? Contained(string root, string relative)
    {
        if (relative.Length == 0 || Path.IsPathRooted(relative) || relative.Contains(':') || relative.Contains('\0')) return null;
        try
        {
            var full = Path.GetFullPath(Path.Combine(root, relative));
            var top = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
            return full.StartsWith(top, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ? full : null;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    public string BaseTlk => Path.Combine(GameRoot, "lang", Language, "data", "dialog.tlk");

    /// <summary>
    /// Whether a module path (a .mod/.nwm file or a module folder) lies in the user's modules folder, the
    /// install's campaign or module folders, or <paramref name="extraFolder"/>. Paths recorded in saves are
    /// only followed when this holds.
    /// </summary>
    public bool IsModulePath(string path, string? extraFolder = null)
    {
        if (path.Length == 0) return false;
        string full;
        try { full = Path.GetFullPath(path); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
        var folders = new[] { UserFolder("modules"), Path.Combine(UserRoot, "modules"), Path.Combine(GameRoot, "data", "nwm"), Path.Combine(GameRoot, "data", "mod"), extraFolder };
        foreach (var folder in folders)
        {
            if (string.IsNullOrEmpty(folder)) continue;
            var relative = Path.GetRelativePath(folder, full);
            if (relative != "." && Contained(folder, relative) != null) return true;
        }
        return false;
    }
}

/// <summary>
/// Resolves resources across sources searched in priority order (first added
/// wins), with typed caches for frequently used tables.
/// </summary>
public sealed partial class ResMan : IDisposable
{
    readonly List<IResourceSource> _sources = new();
    readonly ConcurrentDictionary<string, TwoDA?> _twoDAs = new(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentDictionary<string, Tileset?> _tilesets = new(StringComparer.OrdinalIgnoreCase);

    public GamePaths Paths { get; }
    public IReadOnlyList<IResourceSource> Sources => _sources;
    public TalkTable Talk { get; private set; }
    /// <summary>Server-only module source; client resources are distributed separately.</summary>
    public IResourceSource? ModuleSource { get; private set; }

    public ResMan(GamePaths paths)
    {
        Paths = paths;
        Talk = new TalkTable(File.Exists(paths.BaseTlk) ? File.ReadAllBytes(paths.BaseTlk) : null, null);
    }

    public void Add(IResourceSource source) => _sources.Add(source);

    /// <summary>Adds a source that takes priority over all others (the engine's TEMP: templates).</summary>
    public void AddFirst(IResourceSource source) => _sources.Insert(0, source);

    /// <summary>Removes a source added earlier (a replaced world's TEMP: templates).</summary>
    public bool Remove(IResourceSource source) => _sources.Remove(source);

    /// <summary>Base game sources, lowest priority: user override, EE texture packs, KEY/BIFs.</summary>
    public void AddBaseGame(bool includeUserOverride = true)
    {
        if (includeUserOverride)
        {
            Add(new DirectorySource(Paths.UserFolder("override")));
            AddWorkshopOverrides();
        }
        // nwn_retail.key (data/ovr.bif) patches the base data: newer classes/spells/skills/ruleset 2DAs, damagetypes.2da, ...
        // The original resolves it ahead of the loose ovr folder.
        var retail = Path.Combine(Paths.GameRoot, "data", "nwn_retail.key");
        if (File.Exists(retail)) Add(new KeyBifSource(retail, Paths.GameRoot));
        // The language's own loose overrides (fonts of a translation, e.g. lang/cn/data/ovr/fnt_default.ttf).
        var langOvr = Path.Combine(Paths.GameRoot, "lang", Paths.Language, "data", "ovr");
        if (Directory.Exists(langOvr)) Add(new DirectorySource(langOvr));
        Add(new DirectorySource(Path.Combine(Paths.GameRoot, "ovr")));
        // Loose content folders: user music and portraits, the Workshop items' portraits, then the install's music, ambient and portraits.
        foreach (var dir in new[] { Paths.UserFolder("music") }.Concat(CustomPortraits.Folders(Paths)).Concat(new[] {
                     Path.Combine(Paths.GameRoot, "data", "mus"), Path.Combine(Paths.GameRoot, "data", "amb"), Path.Combine(Paths.GameRoot, "data", "prt") }))
            if (Directory.Exists(dir)) Add(new DirectorySource(dir));
        // The portraits of the NWSync content NWN:EE has downloaded, after the Workshop's.
        if (NwSyncSource.Portraits(Paths) is { } nwsync) Add(nwsync);
        foreach (var pack in new[] { "Textures_Tpa", "Tiles_Tpa", "xp1_tex_tpa", "xp2_tex_tpa", "GUI_32bit", "XP1_GUI", "xp2_gui" })
        {
            var path = Path.Combine(Paths.GameRoot, "data", "txpk", pack + ".erf");
            if (File.Exists(path)) AddArchive(path);
        }
        foreach (var key in new[] { Path.Combine("lang", Paths.Language, "data", "nwn_base_loc.key"), Path.Combine("data", "nwn_base.key") })
        {
            var path = Path.Combine(Paths.GameRoot, key);
            if (File.Exists(path)) Add(new KeyBifSource(path, Paths.GameRoot));
        }
    }

    /// <summary>
    /// Full server-side lookup order for a module: development folder, haks
    /// (in module order, first wins), the module itself, then the base game.
    /// </summary>
    public static ResMan ForModule(GamePaths paths, string modulePath) =>
        ForModule(paths, Directory.Exists(modulePath) ? new DirectorySource(modulePath) : new ErfSource(modulePath));

    /// <summary>
    /// The same lookup order around a module held by any source: one kept in memory (the toolset trying out what is
    /// being edited), a folder, an archive. The source belongs to the manager from here on: it is disposed with it,
    /// and when this throws (no module.ifo in it).
    /// </summary>
    public static ResMan ForModule(GamePaths paths, IResourceSource module)
    {
        var rm = new ResMan(paths);
        try
        {
            var dev = paths.UserFolder("development");
            if (Directory.Exists(dev)) rm.Add(new DirectorySource(dev));
            rm.AddPatchHaks();
            var ifo = Gff.Read(module.Read(ResKey.Of("module", ResType.Ifo)) ?? throw new FileNotFoundException("module.ifo missing", module.Description));
            var synced = rm.AddHaks(ModuleHaks(ifo).ToList(), null);
            rm.Add(module);
            rm.ModuleSource = module;
            rm.AddBaseGame();
            var customTlk = ModuleTlk(ifo);
            if (!string.IsNullOrEmpty(customTlk) && paths.Tlk(customTlk) is { } tlk)
                rm.Talk = new TalkTable(File.Exists(paths.BaseTlk) ? File.ReadAllBytes(paths.BaseTlk) : null, File.ReadAllBytes(tlk));
            else if (!string.IsNullOrEmpty(customTlk) && synced?.Read(ResKey.Of(customTlk, ResType.Tlk)) is { } syncedTlk)
                rm.Talk = new TalkTable(File.Exists(paths.BaseTlk) ? File.ReadAllBytes(paths.BaseTlk) : null, syncedTlk);
            rm.AddOptionalContent();
            return rm;
        }
        catch
        {
            if (module is IDisposable disposable && !rm.Sources.Contains(module)) disposable.Dispose();
            rm.Dispose();
            throw;
        }
    }

    /// <summary>Client-side lookup order: announced haks, verified presentation packages, then base game. No module.</summary>
    /// <param name="downloaded">Downloaded or verified files by "hak:name" / "tlk:name", used before the usual folders.</param>
    public static ResMan ForClient(GamePaths paths, IEnumerable<string> haks, string customTlk, IReadOnlyDictionary<string, string>? downloaded = null, IEnumerable<string>? modulePackages = null)
    {
        var rm = new ResMan(paths);
        rm.AddPatchHaks();
        var synced = rm.AddHaks(haks.ToList(), downloaded);
        foreach (var package in modulePackages ?? Array.Empty<string>())
            if (downloaded != null && downloaded.TryGetValue("module:" + package, out var packagePath))
                rm.Add(new ErfSource(packagePath));
        rm.AddBaseGame();
        var customPath = string.IsNullOrEmpty(customTlk) ? null
            : downloaded != null && downloaded.TryGetValue("tlk:" + customTlk, out var gotTlk) ? gotTlk : paths.Tlk(customTlk);
        if (customPath != null)
            rm.Talk = new TalkTable(File.Exists(paths.BaseTlk) ? File.ReadAllBytes(paths.BaseTlk) : null, File.ReadAllBytes(customPath));
        else if (!string.IsNullOrEmpty(customTlk) && synced?.Read(ResKey.Of(customTlk, ResType.Tlk)) is { } syncedTlk)
            rm.Talk = new TalkTable(File.Exists(paths.BaseTlk) ? File.ReadAllBytes(paths.BaseTlk) : null, syncedTlk);
        rm.AddOptionalContent();
        return rm;
    }

    /// <summary>
    /// Adds the haks in order, first wins. An NWSync manifest among them ("nwsync:&lt;sha1&gt;": an NWN:EE server's,
    /// or a module made from a download) stands for the haks, as in the original: read from the NWSync caches when
    /// one has it, and the haks themselves aren't missing then. Returns the manifests' source, if any.
    /// </summary>
    NwSyncSource? AddHaks(IReadOnlyList<string> haks, IReadOnlyDictionary<string, string>? downloaded)
    {
        var manifests = haks.Select(NwSync.ManifestOfHak).OfType<string>().ToList();
        NwSyncSource? synced = null;
        if (manifests.Count > 0)
        {
            var cached = manifests.Where(m => NwSync.Has(Paths, m)).ToList();
            if (cached.Count > 0) Add(synced = NwSyncSource.ForManifests(Paths, cached));
            foreach (var m in manifests.Except(cached)) MissingHaks.Add(NwSync.HakPrefix + m);
        }
        foreach (var hak in haks.Where(h => NwSync.ManifestOfHak(h) == null))
        {
            var path = downloaded != null && downloaded.TryGetValue("hak:" + hak, out var got) ? got : Paths.Hak(hak);
            if (File.Exists(path)) AddArchive(path);
            else if (synced == null) MissingHaks.Add(hak);
        }
        return synced;
    }

    public static IEnumerable<string> ModuleHaks(GffStruct ifo)
    {
        var list = ifo.GetList("Mod_HakList");
        if (list.Count > 0)
            foreach (var h in list) yield return FileName(h.GetString("Mod_Hak"));
        else if (FileName(ifo.GetString("Mod_Hak")) is { Length: > 0 } single)
            yield return single;
    }

    /// <summary>The custom talk table a module.ifo names (without ".tlk"); empty when it names none.</summary>
    public static string ModuleTlk(GffStruct ifo) => FileName(ifo.GetString("Mod_CustomTlk"));

    /// <summary>
    /// A file name as a module.ifo holds it, up to its first NUL: the original reads these as C strings, and some
    /// tools write the terminator into the field ("ddf_zh\0" in the Chinese editions of the premium modules), which
    /// would otherwise never match a file.
    /// </summary>
    static string FileName(string field) => field.IndexOf('\0') is >= 0 and var end ? field[..end] : field;

    /// <summary>
    /// The haks and the custom TLK (as "name.tlk") a module (a .mod/.nwm file or a module folder) asks for that aren't
    /// installed; empty when there are none or the module can't be read.
    /// </summary>
    public static IReadOnlyList<string> MissingContent(GamePaths paths, string modulePath)
    {
        try
        {
            IResourceSource module = Directory.Exists(modulePath) ? new DirectorySource(modulePath) : new ErfSource(modulePath);
            using var close = module as IDisposable;
            if (module.Read(ResKey.Of("module", ResType.Ifo)) is not { } bytes) return [];
            var ifo = Gff.Read(bytes);
            var haks = ModuleHaks(ifo).ToList();
            var manifests = haks.Select(NwSync.ManifestOfHak).OfType<string>().ToList();
            // A module made from an NWSync download has its haks and talk table in the manifest.
            bool synced = manifests.Count > 0 && manifests.All(m => NwSync.Has(paths, m));
            var missing = synced ? [] : haks.Where(h => h.Length > 0 && (NwSync.ManifestOfHak(h) is { } m ? !NwSync.Has(paths, m) : !File.Exists(paths.Hak(h)))).ToList();
            if (!synced && ModuleTlk(ifo) is { Length: > 0 } tlk && paths.Tlk(tlk) == null) missing.Add(tlk + ".tlk");
            return missing;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException) { return []; }
    }

    /// <summary>Release this manager's archive handles when its owner unloads it.</summary>
    public void Dispose()
    {
        foreach (var source in _sources.OfType<IDisposable>().Distinct()) source.Dispose();
        _sources.Clear();
        _replaced.Clear();
        _twoDAs.Clear();
        _tilesets.Clear();
    }

    public readonly List<string> MissingHaks = new();

    readonly ConcurrentDictionary<ResKey, string> _overrides = new();

    /// <summary>
    /// Makes lookups of <paramref name="oldName"/> read <paramref name="newName"/> instead (an empty new name clears
    /// it). Cached tables of that name are dropped.
    /// </summary>
    public void SetOverride(ushort type, string oldName, string newName)
    {
        var key = ResKey.Of(oldName, type);
        if (newName.Length == 0) _overrides.TryRemove(key, out _);
        else _overrides[key] = newName.ToLowerInvariant();
        if (type == ResType.TwoDA) _twoDAs.TryRemove(oldName, out _);
        if (type == ResType.Set) _tilesets.TryRemove(oldName, out _);
    }

    /// <summary>The name a lookup of <paramref name="name"/> is redirected to, or null.</summary>
    public string? GetOverride(ushort type, string name) => _overrides.TryGetValue(ResKey.Of(name, type), out var to) ? to : null;

    ResKey Redirect(ResKey key) => !_overrides.IsEmpty && _overrides.TryGetValue(key, out var to) ? new ResKey(to, key.Type) : key;

    /// <summary>Forgets cached tables, so they are read again from the sources.</summary>
    public void ClearCaches() { _twoDAs.Clear(); _tilesets.Clear(); }

    public bool Contains(string resref, ushort type) => Contains(ResKey.Of(resref, type));

    public bool Contains(ResKey key)
    {
        key = Redirect(key);
        if (_replaced.ContainsKey(key)) return true;
        foreach (var s in _sources)
            if (s.Contains(key)) return true;
        return false;
    }

    public byte[]? Read(string resref, ushort type) => resref.Length == 0 ? null : Read(ResKey.Of(resref, type));

    public byte[]? Read(ResKey key)
    {
        key = Redirect(key);
        if (_replaced.TryGetValue(key, out var replaced)) return replaced;
        foreach (var s in _sources)
            if (s.Contains(key)) return s.Read(key);
        return null;
    }

    public GffStruct? ReadGff(string resref, ushort type) => Read(resref, type) is { } b ? Gff.Read(b) : null;

    /// <summary>
    /// Cached 2DA lookup. Returns an empty table when missing. A name longer than a V1.0 hak's 16 characters is also
    /// looked for cut to 16, as such a hak stores it (fork_supernatural as fork_supernatura).
    /// </summary>
    public TwoDA TwoDA(string name) => _twoDAs.GetOrAdd(name, n =>
        (Read(n, ResType.TwoDA) ?? (n.Length > MaxShortResRef ? Read(n[..MaxShortResRef], ResType.TwoDA) : null)
            ?? (BuiltInTables.TryGetValue(n, out var make) ? System.Text.Encoding.UTF8.GetBytes(make(this)) : null)) is { } b
            ? Formats.TwoDA.Parse(b) : null) ?? Formats.TwoDA.Empty;

    /// <summary>
    /// Tables the engine supplies where the module has none of that name (a module's own always wins): the text of a 2DA,
    /// made from the other tables on first use (so it can look up spell and feat numbers by name).
    /// </summary>
    public static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Func<ResMan, string>> BuiltInTables = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The longest name a V1.0 hak or key/bif keeps.</summary>
    public const int MaxShortResRef = 16;

    /// <summary>A tileset's .set file as typed data, parsed once; null when there is none of that name.</summary>
    public Tileset? Tileset(string name) =>
        name.Length == 0 ? null : _tilesets.GetOrAdd(name, n => Read(n, ResType.Set) is { } b ? Formats.Tileset.Parse(b, n.ToLowerInvariant()) : null);

    public string TlkString(uint strref) => Talk.Get(strref);

    /// <summary>All resources of a type across sources, highest priority wins per resref.</summary>
    public IEnumerable<ResKey> All(ushort type)
    {
        var seen = new HashSet<ResKey>();
        foreach (var k in _replaced.Keys)
            if (k.Type == type && seen.Add(k)) yield return k;
        foreach (var s in _sources)
            foreach (var k in s.Keys)
                if (k.Type == type && seen.Add(k)) yield return k;
    }
}
