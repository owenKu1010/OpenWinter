using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Data.Sqlite;
using OpenWinter.Aurora.Formats;

namespace OpenWinter.Aurora.Resources;

/// <summary>
/// An NWSync repository as NWN:EE's module browser reads it (the user, 12-05: "Nsyncc 預設 +這個倉庫來源
/// https://nwsync.click/prc 劇本 玩家可正常下載 遊玩"): <c>repository.json</c> (its name, campaigns and modules, each
/// module's versions by manifest SHA-1), <c>manifests/&lt;sha1&gt;</c> (binary "NSYM" manifest) with its
/// <c>.json</c> (name, sizes), <c>data/sha1/ab/cd/&lt;sha1&gt;</c> (each file, an "NSYC" compressed buffer), and
/// <c>assets/…</c> (pictures). Layout as neverwinter.nim (MIT) writes it.
/// </summary>
public sealed class NwSyncRepository
{
    public const string Default = "https://nwsync.click/prc";

    public sealed record Version(string Manifest, string Label, long CreatedAt, string Alias);
    public sealed record Module(string Uuid, string Name, string Author, string Description, string HeaderImage, bool Multiplayer, IReadOnlyList<Version> Versions);
    public sealed record Campaign(string Uuid, string Name, string Author, string Description, string HeaderImage, IReadOnlyList<string> Modules);

    public required string Url { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string HeaderImage { get; init; } = "";
    public IReadOnlyList<Campaign> Campaigns { get; init; } = [];
    public IReadOnlyList<Module> Modules { get; init; } = [];

    /// <summary>A repository's address without the trailing slash.</summary>
    public static string Normalize(string url) => url.Trim().TrimEnd('/');

    public string Asset(string relative) => relative.Length == 0 ? "" : $"{Url}/{relative.TrimStart('/')}";

    public static async Task<NwSyncRepository> Load(HttpClient http, string url, CancellationToken ct = default)
    {
        url = Normalize(url);
        using var doc = JsonDocument.Parse(await http.GetByteArrayAsync(url + "/repository.json", ct));
        var root = doc.RootElement;
        static string S(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        static long L(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.ValueKind == JsonValueKind.Number ? v.GetInt64() : long.TryParse(v.GetString(), out var n) ? n : 0 : 0;
        static IEnumerable<JsonElement> A(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];
        var modules = A(root, "modules")
            .Where(m => !(m.TryGetProperty("hidden", out var h) && h.ValueKind == JsonValueKind.True))
            .Select(m => new Module(S(m, "uuid"), S(m, "name"), S(m, "author"), S(m, "description"), S(m, "header_image"),
                m.TryGetProperty("multiplayer", out var mp) && mp.ValueKind == JsonValueKind.True,
                A(m, "versions").Select(v => new Version(S(v, "identifier").ToLowerInvariant(), S(v, "version"), L(v, "created_at"), S(v, "localalias")))
                    .Where(v => v.Manifest.Length == 40).ToList()))
            .Where(m => m.Versions.Count > 0).ToList();
        var campaigns = A(root, "campaigns")
            .Select(c => new Campaign(S(c, "uuid"), S(c, "name"), S(c, "author"), S(c, "description"), S(c, "header_image"),
                A(c, "modules").Select(x => x.GetString() ?? "").ToList()))
            .Where(c => c.Name.Length > 0).ToList();
        return new NwSyncRepository
        {
            Url = url, Name = S(root, "name"), Description = S(root, "description"), HeaderImage = S(root, "header_image"),
            Campaigns = campaigns, Modules = modules,
        };
    }

    /// <summary>A manifest's description: the module's name and how big it is.</summary>
    public sealed record ManifestInfo(string ModuleName, long TotalBytes, int TotalFiles, bool ModuleContents);

    public static async Task<ManifestInfo?> Info(HttpClient http, string url, string manifest, CancellationToken ct = default)
    {
        try
        {
            using var doc = JsonDocument.Parse(await http.GetByteArrayAsync($"{Normalize(url)}/manifests/{manifest}.json", ct));
            var r = doc.RootElement;
            return new ManifestInfo(
                r.TryGetProperty("module_name", out var n) ? n.GetString() ?? "" : "",
                r.TryGetProperty("total_bytes", out var b) && b.ValueKind == JsonValueKind.Number ? b.GetInt64() : 0,
                r.TryGetProperty("total_files", out var f) && f.ValueKind == JsonValueKind.Number ? f.GetInt32() : 0,
                r.TryGetProperty("includes_module_contents", out var m) && m.ValueKind == JsonValueKind.True);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException) { return null; }
    }
}

/// <summary>One file of a binary manifest: the SHA-1 of its data, its size, resref and type.</summary>
public readonly record struct NwSyncEntry(string Sha1, uint Size, string ResRef, ushort Type);

/// <summary>
/// Downloads a manifest into OpenWinter's own NWSync folder, in the same layout NWN:EE keeps (so
/// <see cref="NwSyncSource"/> reads both): only the files no cache holds yet, each checked against its SHA-1, several
/// at a time. The manifest is listed only once every file is in, so a stopped download resumes where it was.
/// </summary>
public static class NwSyncDownload
{
    public readonly record struct Progress(long Bytes, long TotalBytes, int Files, int TotalFiles);

    /// <summary>The largest a shard grows before the next one starts.</summary>
    public static long ShardLimit = 1L << 31;

    /// <summary>Reads a binary manifest ("NSYM" version 3): the entries, then the mappings (more names for an entry's data).</summary>
    public static List<NwSyncEntry> ParseManifest(byte[] b)
    {
        if (b.Length < 16 || Encoding.ASCII.GetString(b, 0, 4) != "NSYM") throw new InvalidDataException("not an NWSync manifest");
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(4));
        if (version != 3) throw new InvalidDataException($"NWSync manifest version {version} is not supported");
        int entries = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(8)));
        int mappings = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(12)));
        if (16L + entries * 42L + mappings * 22L > b.Length) throw new InvalidDataException("NWSync manifest is cut short");
        var list = new List<NwSyncEntry>(entries + mappings);
        int o = 16;
        static string Ref(ReadOnlySpan<byte> s) { int n = s.IndexOf((byte)0); return Encoding.ASCII.GetString(n < 0 ? s : s[..n]).ToLowerInvariant(); }
        for (int i = 0; i < entries; i++, o += 42)
            list.Add(new NwSyncEntry(Convert.ToHexString(b, o, 20).ToLowerInvariant(), BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(o + 20)),
                Ref(b.AsSpan(o + 24, 16)), BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(o + 40))));
        for (int i = 0; i < mappings; i++, o += 22)
        {
            int index = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(o)));
            if (index >= entries) throw new InvalidDataException("NWSync manifest maps past its entries");
            var to = list[index];
            list.Add(to with { ResRef = Ref(b.AsSpan(o + 4, 16)), Type = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(o + 20)) });
        }
        return list;
    }

    /// <summary>Downloads the manifest of a repository into <paramref name="folder"/>; the other folders' files are not fetched again.</summary>
    public static async Task Run(HttpClient http, string repository, string manifest, string folder, IReadOnlyList<string> otherFolders,
        IProgress<Progress>? progress = null, CancellationToken ct = default, int parallel = 8)
    {
        repository = NwSyncRepository.Normalize(repository);
        manifest = manifest.ToLowerInvariant();
        Directory.CreateDirectory(folder);
        var raw = await http.GetByteArrayAsync($"{repository}/manifests/{manifest}", ct);
        if (Convert.ToHexString(SHA1.HashData(raw)).ToLowerInvariant() != manifest) throw new InvalidDataException("the manifest's SHA-1 does not match");
        var entries = ParseManifest(raw);
        string moduleName = "", description = "", uuid = "";
        bool moduleContents = true, clientContents = true;
        try
        {
            using var doc = JsonDocument.Parse(await http.GetByteArrayAsync($"{repository}/manifests/{manifest}.json", ct));
            var r = doc.RootElement;
            string S(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            (moduleName, description, uuid) = (S("module_name"), S("description"), S("uuid"));
            if (r.TryGetProperty("includes_module_contents", out var m)) moduleContents = m.ValueKind == JsonValueKind.True;
            if (r.TryGetProperty("includes_client_contents", out var c)) clientContents = c.ValueKind == JsonValueKind.True;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException) { }

        using var meta = NwSync.Open(NwSync.Meta(folder), write: true)!;
        CreateMeta(meta);

        // What is stored already, in this folder or another.
        var have = new HashSet<string>(StringComparer.Ordinal);
        foreach (var shardFile in new[] { folder }.Concat(otherFolders).Distinct().SelectMany(NwSync.ShardFiles))
        {
            try
            {
                using var c = NwSync.Open(shardFile);
                if (c == null) continue;
                using var q = c.CreateCommand();
                q.CommandText = "select sha1 from resrefs";
                using var r = q.ExecuteReader();
                while (r.Read()) have.Add(r.GetString(0).ToLowerInvariant());
            }
            catch (SqliteException) { }
        }
        var wanted = entries.GroupBy(e => e.Sha1).Select(g => g.First()).Where(e => !have.Contains(e.Sha1)).ToList();
        long totalBytes = wanted.Sum(e => (long)e.Size), doneBytes = 0;
        int doneFiles = 0;
        progress?.Report(new Progress(0, totalBytes, 0, wanted.Count));

        var fetched = Channel.CreateBounded<(string Sha1, byte[] Blob, uint Size)>(parallel * 4);
        var queue = new Queue<NwSyncEntry>(wanted);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        async Task Fetch()
        {
            while (true)
            {
                NwSyncEntry e;
                lock (queue) { if (queue.Count == 0) return; e = queue.Dequeue(); }
                var blob = await Get(http, $"{repository}/data/sha1/{e.Sha1[..2]}/{e.Sha1[2..4]}/{e.Sha1}", e.Sha1, cancel.Token);
                await fetched.Writer.WriteAsync((e.Sha1, blob, e.Size), cancel.Token);
            }
        }
        var workers = Enumerable.Range(0, Math.Max(1, parallel)).Select(_ => Task.Run(Fetch, cancel.Token)).ToList();
        var all = Task.WhenAll(workers).ContinueWith(t => fetched.Writer.TryComplete(t.Exception?.GetBaseException()), TaskScheduler.Default);

        // One writer: the current shard, a transaction every so many files.
        var (shard, shardId) = OpenShard(meta, folder);
        try
        {
            var batch = new List<(string, byte[])>();
            void Flush()
            {
                if (batch.Count == 0) return;
                using var tx = shard.BeginTransaction();
                foreach (var (sha1, blob) in batch)
                {
                    using var q = shard.CreateCommand();
                    q.Transaction = tx;
                    q.CommandText = "insert or ignore into resrefs (sha1, data) values ($s, $d)";
                    q.Parameters.AddWithValue("$s", sha1);
                    q.Parameters.AddWithValue("$d", blob);
                    q.ExecuteNonQuery();
                }
                tx.Commit();
                batch.Clear();
                if (new FileInfo(Path.Combine(folder, $"nwsyncdata_{shardId - 1}.sqlite3")).Length > ShardLimit)
                {
                    shard.Dispose();
                    (shard, shardId) = OpenShard(meta, folder, next: true);
                }
            }
            try
            {
                await foreach (var (sha1, blob, size) in fetched.Reader.ReadAllAsync(ct))
                {
                    batch.Add((sha1, blob));
                    doneBytes += size;
                    doneFiles++;
                    if (batch.Count >= 200) Flush();
                    if (doneFiles % 25 == 0 || doneFiles == wanted.Count) progress?.Report(new Progress(doneBytes, totalBytes, doneFiles, wanted.Count));
                }
            }
            finally
            {
                // What arrived is kept, also when stopped: the next try fetches only the rest.
                Flush();
                cancel.Cancel();
            }
            await all;
            if (doneFiles != wanted.Count) throw new InvalidDataException("the download stopped short");
        }
        finally { shard.Dispose(); }

        // Every file is in: list the manifest.
        using (var tx = meta.BeginTransaction())
        {
            void Exec(string sql, params (string, object)[] args)
            {
                using var q = meta.CreateCommand();
                q.Transaction = tx;
                q.CommandText = sql;
                foreach (var (n, v) in args) q.Parameters.AddWithValue(n, v);
                q.ExecuteNonQuery();
            }
            Exec("delete from manifest_resrefs where manifest_sha1 = $m", ("$m", manifest));
            foreach (var e in entries)
                Exec("insert or ignore into manifest_resrefs (manifest_sha1, resref_sha1, resref, restype) values ($m, $s, $r, $t)",
                    ("$m", manifest), ("$s", e.Sha1), ("$r", e.ResRef), ("$t", (int)e.Type));
            Exec("insert or replace into manifest_metadata (manifest_sha1, module_name, description, includes_module_contents, includes_client_contents, uuid) values ($m, $n, $d, $mc, $cc, $u)",
                ("$m", manifest), ("$n", moduleName), ("$d", description), ("$mc", moduleContents), ("$cc", clientContents), ("$u", uuid));
            Exec("insert or replace into manifests (sha1, origin_url, last_used_at) values ($m, $o, $t)",
                ("$m", manifest), ("$o", repository), ("$t", DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
            tx.Commit();
        }
        progress?.Report(new Progress(totalBytes, totalBytes, wanted.Count, wanted.Count));
    }

    /// <summary>One data file: fetched (tried again twice), unwrapped and checked against its SHA-1, kept as it came.</summary>
    static async Task<byte[]> Get(HttpClient http, string url, string sha1, CancellationToken ct)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                var blob = await http.GetByteArrayAsync(url, ct);
                if (Convert.ToHexString(SHA1.HashData(NwSync.Unwrap(blob))).ToLowerInvariant() != sha1)
                    throw new InvalidDataException($"{sha1}: the file's SHA-1 does not match");
                return blob;
            }
            catch (Exception e) when (attempt < 3 && !ct.IsCancellationRequested && e is HttpRequestException or InvalidDataException or IOException
                                      or TaskCanceledException { InnerException: TimeoutException })
            {
                await Task.Delay(500 * attempt, ct);
            }
        }
    }

    /// <summary>The tables NWN:EE's nwsyncmeta.sqlite3 has, made when missing.</summary>
    static void CreateMeta(SqliteConnection c)
    {
        using var q = c.CreateCommand();
        q.CommandText = """
            create table if not exists manifests (sha1 text not null, origin_url text not null default "", created_at int not null default (strftime('%s','now')), last_used_at int, pinned bool not null default false, primary key (sha1));
            create table if not exists manifest_resrefs (manifest_sha1 text not null, resref_sha1 text not null, resref text not null, restype int not null, created_at int not null default (strftime('%s','now')));
            create unique index if not exists manifest_resrefs_resref_unique_idx on manifest_resrefs (manifest_sha1, resref, restype);
            create table if not exists manifest_metadata (manifest_sha1 text not null, module_name text not null default "", description text not null default "", includes_module_contents int not null default false, includes_client_contents int not null default true, uuid text not null default "", group_id int not null default 0, created_at int not null default (strftime('%s','now')), primary key (manifest_sha1));
            create table if not exists shards (id int not null, serial int not null default 0, primary key (id));
            """;
        q.ExecuteNonQuery();
    }

    /// <summary>The newest shard (or a new one after it), registered in the shards table.</summary>
    static (SqliteConnection, long) OpenShard(SqliteConnection meta, string folder, bool next = false)
    {
        long id;
        using (var q = meta.CreateCommand())
        {
            q.CommandText = "select coalesce(max(id), 0) from shards";
            id = Convert.ToInt64(q.ExecuteScalar());
        }
        if (id == 0 || next)
        {
            id++;
            using var q = meta.CreateCommand();
            q.CommandText = "insert or ignore into shards (id) values ($i)";
            q.Parameters.AddWithValue("$i", id);
            q.ExecuteNonQuery();
        }
        var shard = NwSync.Open(Path.Combine(folder, $"nwsyncdata_{id - 1}.sqlite3"), write: true)!;
        using (var q = shard.CreateCommand())
        {
            q.CommandText = "create table if not exists resrefs (sha1 text not null primary key, data blob not null)";
            q.ExecuteNonQuery();
        }
        return (shard, id);
    }
}

/// <summary>
/// The module file a downloaded manifest is played from: its module.ifo with the manifest put first in the hak list
/// ("nwsync:&lt;sha1&gt;", standing for the haks it names), and its areas, so New Game lists it and starts it as any
/// other module (the expansion pack box and the Dungeon Master box included).
/// </summary>
public static class NwSyncModule
{
    /// <summary>The folder under "modules" the module files go in.</summary>
    public const string FolderName = "nwsync";

    static readonly HashSet<ushort> Kept = [ResType.Ifo, ResType.Are, ResType.Git, ResType.Gic, 2056 /* jrl */, 2038 /* fac */];

    /// <summary>PRC8's haks, highest priority first: the same as the editor's Prc8Install.Haks (a test holds them so).</summary>
    public static readonly string[] Prc8Haks =
    [
        "prc8_2das", "prc8_scripts", "prc8_nsb", "prc8_spells", "prc8_epicspells",
        "prc8_psionics", "prc8_race", "prc8_textures", "prc8_misc", "prc8_craft2das",
    ];

    public const string Prc8Tlk = "prc8_consortium";

    /// <summary>Whether a manifest carries PRC8: its talk table, or its scripts in number.</summary>
    public static bool HasPrc8(NwSyncSource source) =>
        source.Keys.Any(k => k.Type == ResType.Tlk && k.ResRef.StartsWith("prc", StringComparison.Ordinal) && k.ResRef.Contains("consortium"))
        || source.Keys.Count(k => k.ResRef.StartsWith("prc_", StringComparison.Ordinal)) >= 500;

    /// <summary>The file name of a module: its name, made safe for a file, and the start of its manifest.</summary>
    public static string FileName(string moduleName, string manifest)
    {
        var safe = new string(moduleName.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) || ch is '\'' ? '_' : ch).ToArray()).Trim(' ', '.');
        return $"{(safe.Length == 0 ? "nwsync" : safe)} [{manifest[..8]}].mod";
    }

    /// <summary>Writes the module file of a cached manifest; false when the manifest has no module.ifo.</summary>
    public static bool Write(GamePaths paths, string manifest, string target)
    {
        manifest = manifest.ToLowerInvariant();
        using var source = NwSyncSource.ForManifests(paths, [manifest]);
        if (source.Read(ResKey.Of("module", ResType.Ifo)) is not { } ifoBytes) return false;
        var ifo = Gff.Read(ifoBytes);
        var haks = ifo.GetList("Mod_HakList");
        if (haks.Count == 0 && ifo.GetString("Mod_Hak") is { Length: > 0 } single)
            haks.Add(new GffStruct(8).SetString("Mod_Hak", single));
        haks.RemoveAll(h => NwSync.ManifestOfHak(h.GetString("Mod_Hak")) != null);
        haks.Insert(0, new GffStruct(8).SetString("Mod_Hak", NwSync.HakPrefix + manifest));
        if (HasPrc8(source) && Prc8Haks.All(h => File.Exists(paths.Hak(h))))
        {
            // The manifest carries a PRC8 of its own (the server's, flattened in); ours is changed (the user, 12-05:
            // "所有模組+自己下的都能不能兼容我們的改動 prc8有改動"), so our PRC8 haks go on top, as in a module
            // PRC8 is installed into, and our talk table with them: what is the module's own still comes from the
            // manifest, below them.
            haks.RemoveAll(h => Prc8Haks.Contains(h.GetString("Mod_Hak"), StringComparer.OrdinalIgnoreCase));
            haks.InsertRange(0, Prc8Haks.Select(h => new GffStruct(8).SetString("Mod_Hak", h)));
            if (paths.Tlk(Prc8Tlk) is { } tlk && File.Exists(tlk)) ifo.SetString("Mod_CustomTlk", Prc8Tlk);
        }
        ifo.SetList("Mod_HakList", haks);
        var entries = new List<ErfEntry> { new("module", ResType.Ifo, Gff.Write(ifo, "IFO ")) };
        foreach (var key in source.Keys.Where(k => Kept.Contains(k.Type) && k.Type != ResType.Ifo).OrderBy(k => k.ResRef, StringComparer.Ordinal).ThenBy(k => k.Type))
            if (source.Read(key) is { } data) entries.Add(new ErfEntry(key.ResRef, key.Type, data));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temp = target + ".new";
        File.WriteAllBytes(temp, Erf.Write(entries, "MOD "));
        File.Move(temp, target, overwrite: true);
        return true;
    }

    /// <summary>
    /// Writes the module file again when our PRC8 should now go on top of it and doesn't, or the other way round
    /// (PRC8 installed or taken away since, or a file made before); true when it was written.
    /// </summary>
    public static bool Refresh(GamePaths paths, string manifest, string target)
    {
        bool want;
        using (var source = NwSyncSource.ForManifests(paths, [manifest.ToLowerInvariant()]))
            want = HasPrc8(source) && Prc8Haks.All(h => File.Exists(paths.Hak(h)));
        bool has;
        try
        {
            using var erf = new ErfSource(target);
            has = erf.Read(ResKey.Of("module", ResType.Ifo)) is { } ifo
                && ResMan.ModuleHaks(Gff.Read(ifo)).FirstOrDefault() is { } first && Prc8Haks.Contains(first, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or InvalidDataException) { has = !want; }
        return want != has && Write(paths, manifest, target);
    }

    /// <summary>The module files made so far, by manifest.</summary>
    public static IReadOnlyDictionary<string, string> Made(GamePaths paths)
    {
        var folder = Path.Combine(paths.UserFolder("modules"), FolderName);
        var made = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(folder)) return made;
        foreach (var file in Directory.EnumerateFiles(folder, "*.mod"))
            if (System.Text.RegularExpressions.Regex.Match(Path.GetFileName(file), @"\[([0-9a-f]{8})\]\.mod$") is { Success: true } m)
                made[m.Groups[1].Value] = file;
        return made;
    }
}
