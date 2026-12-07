using Microsoft.Data.Sqlite;
using OpenWinter.Aurora.Formats;

namespace OpenWinter.Aurora.Resources;

/// <summary>
/// NWSync content on this computer: what NWN:EE has already downloaded, read where the game keeps it (the user's
/// <c>nwsync</c> folder, read-only; the user, 12-05: "nwsync記得要可以讀取原本有在原版下載的nwsync模組"), and what
/// OpenWinter downloads itself (<see cref="OwnFolder"/>, see <see cref="NwSyncDownload"/>), kept the same way.
/// <c>nwsyncmeta.sqlite3</c> lists the manifests (<c>manifests</c>, <c>manifest_metadata</c>: the module's name) and
/// each manifest's resources (<c>manifest_resrefs</c>: resref, restype and the SHA-1 of the data); the data is in the
/// shards <c>nwsyncdata_N.sqlite3</c> (N is the <c>shards</c> id less one), table <c>resrefs</c> (sha1, data), each
/// blob an "NSYC" compressed buffer or the plain bytes. Format as neverwinter.nim (MIT) reads it (resnwsync.nim,
/// compressedbuf.nim). A data blob may sit in either folder: the same file is stored once.
/// </summary>
public static class NwSync
{
    /// <summary>
    /// The hak name a manifest goes by: ahead of an NWN:EE server's haks (the bridge), and in the hak list of a
    /// module made from a downloaded manifest (<see cref="NwSyncModule"/>). It stands for the haks the module names.
    /// </summary>
    public const string HakPrefix = "nwsync:";

    /// <summary>The folder OpenWinter downloads NWSync content into (the client sets it; null: none).</summary>
    public static string? OwnFolder;

    public sealed record Manifest(string Sha1, string ModuleName, string Description, long LastUsed, string Folder);

    /// <summary>NWN:EE's NWSync folder.</summary>
    public static string Folder(GamePaths paths) => paths.UserFolder("nwsync");

    /// <summary>The folders read: OpenWinter's own first, then the game's.</summary>
    public static IReadOnlyList<string> Folders(GamePaths paths)
    {
        var list = new List<string>();
        if (OwnFolder is { Length: > 0 } own) list.Add(own);
        var game = Folder(paths);
        if (!list.Any(f => string.Equals(Path.GetFullPath(f), Path.GetFullPath(game), StringComparison.OrdinalIgnoreCase))) list.Add(game);
        return list;
    }

    /// <summary>The manifest SHA-1 a hak name stands for, or null when it isn't one.</summary>
    public static string? ManifestOfHak(string hak) =>
        hak.StartsWith(HakPrefix, StringComparison.OrdinalIgnoreCase) && hak.Length > HakPrefix.Length ? hak[HakPrefix.Length..].ToLowerInvariant() : null;

    internal static SqliteConnection? Open(string file, bool write = false)
    {
        if (!write && !File.Exists(file)) return null;
        var c = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = file, Mode = write ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadOnly, Pooling = false,
        }.ToString());
        try { c.Open(); return c; }
        catch (SqliteException) { c.Dispose(); if (write) throw; return null; }
    }

    internal static string Meta(string folder) => Path.Combine(folder, "nwsyncmeta.sqlite3");

    /// <summary>The manifests in the caches, the latest used first; empty without any.</summary>
    public static IReadOnlyList<Manifest> Manifests(GamePaths paths) => Folders(paths).SelectMany(Manifests)
        .GroupBy(m => m.Sha1).Select(g => g.First()).OrderByDescending(m => m.LastUsed).ToList();

    public static IReadOnlyList<Manifest> Manifests(string folder)
    {
        var list = new List<Manifest>();
        try
        {
            using var c = Open(Meta(folder));
            if (c == null) return list;
            using var q = c.CreateCommand();
            q.CommandText = "select m.sha1, coalesce(d.module_name, ''), coalesce(d.description, ''), coalesce(m.last_used_at, m.created_at, 0) "
                + "from manifests m left join manifest_metadata d on d.manifest_sha1 = m.sha1 order by 4 desc";
            using var r = q.ExecuteReader();
            while (r.Read()) list.Add(new Manifest(r.GetString(0).ToLowerInvariant(), r.GetString(1), r.GetString(2), r.GetInt64(3), folder));
        }
        catch (SqliteException) { }
        return list;
    }

    /// <summary>Whether a cache holds that manifest whole (a server's or a module's, by its SHA-1).</summary>
    public static bool Has(GamePaths paths, string sha1) => Manifests(paths).Any(m => m.Sha1 == sha1.ToLowerInvariant());

    /// <summary>The portraits in the cached manifests (po_ pictures), as resrefs without the size letter.</summary>
    public static IReadOnlyList<string> Portraits(GamePaths paths) =>
        Folders(paths).SelectMany(Portraits).Distinct().Order(StringComparer.Ordinal).ToList();

    public static IReadOnlyList<string> Portraits(string folder)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        try
        {
            using var c = Open(Meta(folder));
            if (c == null) return [];
            using var q = c.CreateCommand();
            q.CommandText = $"select distinct r.resref, r.restype from manifest_resrefs r join manifests m on m.sha1 = r.manifest_sha1 "
                + $"where r.resref like 'po\\_%' escape '\\' and r.restype in ({ResType.Tga}, {ResType.Dds}, {ResType.Plt})";
            using var r = q.ExecuteReader();
            while (r.Read())
                if (CustomPortraits.ResRef(r.GetString(0) + "." + ResType.Extension((ushort)r.GetInt32(1))) is { } p) found.Add(p);
        }
        catch (SqliteException) { }
        return found.ToList();
    }

    /// <summary>The bytes of a stored blob: an "NSYC" compressed buffer unwrapped, anything else as it is.</summary>
    internal static byte[] Unwrap(byte[] blob) =>
        blob.Length >= 16 && blob[0] == 'N' && blob[1] == 'S' && blob[2] == 'Y' && blob[3] == 'C' ? CompressedBuffer.Unwrap("NSYC", blob) : blob;

    /// <summary>The shard files of a folder, by the shards table (else those there are).</summary>
    internal static List<string> ShardFiles(string folder)
    {
        var ids = new List<long>();
        try
        {
            using var c = Open(Meta(folder));
            if (c != null)
            {
                using var q = c.CreateCommand();
                q.CommandText = "select id from shards order by id";
                using var r = q.ExecuteReader();
                while (r.Read()) ids.Add(r.GetInt64(0));
            }
        }
        catch (SqliteException) { }
        if (ids.Count == 0)
            for (int n = 0; File.Exists(Path.Combine(folder, $"nwsyncdata_{n}.sqlite3")); n++) ids.Add(n + 1);
        return ids.Select(id => Path.Combine(folder, $"nwsyncdata_{id - 1}.sqlite3")).Where(File.Exists).ToList();
    }
}

/// <summary>
/// The resources of NWSync manifests in the caches, the first manifest given winning; optionally only some of them
/// (the portraits of every manifest). Thread-safe: the shards are read under a lock.
/// </summary>
public sealed class NwSyncSource : IResourceSource, IDisposable
{
    readonly IReadOnlyList<string> _folders;
    readonly Dictionary<ResKey, string> _entries = new();
    readonly object _gate = new();
    List<SqliteConnection>? _shards;
    readonly Dictionary<string, SqliteConnection> _shardOf = new(StringComparer.Ordinal);

    public string Description { get; }
    public IReadOnlyList<string> ManifestSha1s { get; }

    public NwSyncSource(IReadOnlyList<string> folders, IReadOnlyList<string> manifests, Func<ResKey, bool>? only = null)
    {
        _folders = folders;
        ManifestSha1s = manifests.Select(m => m.ToLowerInvariant()).ToList();
        Description = $"nwsync:{string.Join(",", ManifestSha1s.Select(m => m[..Math.Min(8, m.Length)]))}";
        foreach (var m in ManifestSha1s)
            foreach (var folder in folders)
            {
                // A manifest's resources come from the first folder that has it.
                if (Load(folder, m, only)) break;
            }
    }

    bool Load(string folder, string manifest, Func<ResKey, bool>? only)
    {
        try
        {
            using var c = NwSync.Open(NwSync.Meta(folder));
            if (c == null) return false;
            using (var has = c.CreateCommand())
            {
                has.CommandText = "select count(*) from manifests where sha1 = $m";
                has.Parameters.AddWithValue("$m", manifest);
                if (Convert.ToInt64(has.ExecuteScalar()) == 0) return false;
            }
            using var q = c.CreateCommand();
            q.CommandText = "select resref, restype, resref_sha1 from manifest_resrefs where manifest_sha1 = $m";
            q.Parameters.AddWithValue("$m", manifest);
            using var r = q.ExecuteReader();
            while (r.Read())
            {
                var key = ResKey.Of(r.GetString(0), (ushort)r.GetInt32(1));
                if (only != null && !only(key)) continue;
                _entries.TryAdd(key, r.GetString(2).ToLowerInvariant());
            }
            return true;
        }
        catch (SqliteException) { return false; }
    }

    /// <summary>A server's or a module's manifest (or several) from the caches.</summary>
    public static NwSyncSource ForManifests(GamePaths paths, IReadOnlyList<string> manifests) => new(NwSync.Folders(paths), manifests);

    /// <summary>The portraits of every cached manifest, the latest used first; null when there are none.</summary>
    public static NwSyncSource? Portraits(GamePaths paths)
    {
        var manifests = NwSync.Manifests(paths);
        if (manifests.Count == 0) return null;
        var source = new NwSyncSource(NwSync.Folders(paths), manifests.Select(m => m.Sha1).ToList(),
            k => k.ResRef.StartsWith("po_", StringComparison.Ordinal) && k.Type is ResType.Tga or ResType.Dds or ResType.Plt);
        if (source.Count > 0) return source;
        source.Dispose();
        return null;
    }

    public int Count => _entries.Count;
    public bool Contains(ResKey key) => _entries.ContainsKey(key);
    public IEnumerable<ResKey> Keys => _entries.Keys;

    public byte[]? Read(ResKey key)
    {
        if (!_entries.TryGetValue(key, out var sha1)) return null;
        lock (_gate)
        {
            _shards ??= _folders.SelectMany(NwSync.ShardFiles).Select(f => NwSync.Open(f)).OfType<SqliteConnection>().ToList();
            if (_shardOf.TryGetValue(sha1, out var known)) return Fetch(known, sha1);
            foreach (var shard in _shards)
                if (Fetch(shard, sha1) is { } data) { _shardOf[sha1] = shard; return data; }
        }
        return null;
    }

    static byte[]? Fetch(SqliteConnection shard, string sha1)
    {
        try
        {
            using var q = shard.CreateCommand();
            q.CommandText = "select data from resrefs where sha1 = $s";
            q.Parameters.AddWithValue("$s", sha1);
            return q.ExecuteScalar() is byte[] blob ? NwSync.Unwrap(blob) : null;
        }
        catch (SqliteException) { return null; }
        catch (InvalidDataException) { return null; }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            foreach (var s in _shards ?? []) s.Dispose();
            _shards = null;
            _shardOf.Clear();
        }
    }
}

/// <summary>
/// The local translation of a repository's module (the user, 12-05: "nwsync 跟 prc那些記得也要和話中文名稱跟中文介紹阿
/// 我的漢化補丁有和話"): the Chinese patch puts translated copies of some of those modules in the modules folder
/// ("Shadowlords 1 - The Message [PRC8][CN]"), and its translated name and description are shown for the repository's.
/// A module matches by its name or its file name, the marks ([PRC8], CN, ACP) and the punctuation left out, roman
/// numbers read as digits; failing that, with the numbers left out too when only one module matches so.
/// </summary>
public static class NwSyncLocal
{
    public sealed record Local(string FileName, string Name, string Description, string Path = "");
    /// <param name="Path">The translated copy's file: the repository module is played from it.</param>
    public sealed record Text(string Title, string Description, string Path);

    static readonly HashSet<string> Marks = ["prc8", "prc8cn", "cn", "acp", "zh"];
    static readonly string[] Roman = ["i", "ii", "iii", "iv", "v", "vi", "vii", "viii", "ix", "x"];

    public static string Key(string s)
    {
        s = System.Text.RegularExpressions.Regex.Replace(s.ToLowerInvariant(), @"\[[^\]]*\]", " ");
        var words = System.Text.RegularExpressions.Regex.Split(s, @"[^a-z0-9]+").Where(w => w.Length > 0 && !Marks.Contains(w))
            .Select(w => Array.IndexOf(Roman, w) is var r and >= 0 ? (r + 1).ToString() : w);
        return string.Concat(words);
    }

    static string NoDigits(string key) => new(key.Where(c => !char.IsDigit(c)).ToArray());

    public static bool HasChinese(string s) => s.Any(c => c is >= '一' and <= '鿿');

    /// <summary>
    /// A campaign's Chinese name from its modules' translated names: what they all start with, before the chapter
    /// ("暗影领主 1 - 讯息" → 暗影领主, "《先知》——序章" → 先知); null when they don't agree or there are none.
    /// </summary>
    public static string? Campaign(IEnumerable<string> titles)
    {
        var heads = titles.Where(HasChinese)
            .Select(t => System.Text.RegularExpressions.Regex.Split(t.Trim(), @"\s+-\s+|——|：|。|\s+")[0].Trim('《', '》', ' ', '-', '—'))
            .Distinct().ToList();
        return heads.Count == 1 && HasChinese(heads[0]) ? heads[0] : null;
    }

    /// <summary>The translated name and description for a repository module, or null without a translated copy.</summary>
    public static Text? For(string name, string campaign, IReadOnlyList<Local> locals)
    {
        var translated = locals.Where(l => HasChinese(l.Name) || HasChinese(l.Description)).ToList();
        var wanted = new[] { Key(name), Key(campaign + " " + name) }.Where(k => k.Length > 0).ToHashSet();
        var hit = translated.FirstOrDefault(l => wanted.Contains(Key(l.Name)) || wanted.Contains(Key(l.FileName)));
        if (hit == null)
        {
            var loose = wanted.Select(NoDigits).Where(k => k.Length > 0).ToHashSet();
            var hits = translated.Where(l => loose.Contains(NoDigits(Key(l.Name))) || loose.Contains(NoDigits(Key(l.FileName)))).ToList();
            if (hits.Select(h => h.FileName).Distinct().Count() == 1) hit = hits[0];
        }
        if (hit == null) return null;
        string? title = HasChinese(hit.Name) ? hit.Name : null;
        if (title == null && hit.Description.Split('\n')[0].Trim() is { Length: > 0 and <= 40 } first && HasChinese(first)) title = first;
        title = title == null ? name : System.Text.RegularExpressions.Regex.Replace(title, @"\s*\[(PRC8|CN|ACP)\]", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim().TrimEnd('。');
        return new Text(title, HasChinese(hit.Description) ? hit.Description : "", hit.Path);
    }
}
