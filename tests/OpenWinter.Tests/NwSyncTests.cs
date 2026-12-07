using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>NWN:EE's NWSync cache, built here with the game's own table layout (nwsyncmeta.sqlite3 and one shard).</summary>
public class NwSyncTests
{
    const string Server = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", Other = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    static void Exec(SqliteConnection c, string sql, params (string, object)[] args)
    {
        using var q = c.CreateCommand();
        q.CommandText = sql;
        foreach (var (n, v) in args) q.Parameters.AddWithValue(n, v);
        q.ExecuteNonQuery();
    }

    static SqliteConnection Db(string file)
    {
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        c.Open();
        return c;
    }

    /// <summary>A user folder whose nwsync folder holds two manifests: the server's (a 2DA, a portrait) and another (a portrait).</summary>
    static GamePaths Cache(string root)
    {
        var user = Path.Combine(root, "user");
        var folder = Path.Combine(user, "nwsync");
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(Path.Combine(root, "game"));
        using (var meta = Db(Path.Combine(folder, "nwsyncmeta.sqlite3")))
        {
            Exec(meta, "CREATE TABLE manifests (sha1 text not null, origin_url text not null default \"\", created_at int not null default (strftime('%s','now')), last_used_at int, pinned bool not null default false, primary key (sha1))");
            Exec(meta, "CREATE TABLE manifest_resrefs (manifest_sha1 text not null, resref_sha1 text not null, resref text not null, restype int not null, created_at int not null default (strftime('%s','now')))");
            Exec(meta, "CREATE TABLE manifest_metadata (manifest_sha1 text not null, module_name text not null default \"\", description text not null default \"\", includes_module_contents int not null default false, includes_client_contents int not null default true, uuid text not null default \"\", group_id int not null default 0, created_at int not null default (strftime('%s','now')), primary key (manifest_sha1))");
            Exec(meta, "CREATE TABLE shards (id int not null, serial int not null default 0, primary key (id))");
            Exec(meta, "insert into manifests (sha1, last_used_at) values ($a, 200), ($b, 100)", ("$a", Server), ("$b", Other));
            Exec(meta, "insert into manifest_metadata (manifest_sha1, module_name) values ($a, 'Server World')", ("$a", Server));
            Exec(meta, "insert into shards (id) values (1)");
            void Res(string manifest, string sha1, string resref, ushort type) =>
                Exec(meta, "insert into manifest_resrefs (manifest_sha1, resref_sha1, resref, restype) values ($m, $s, $r, $t)", ("$m", manifest), ("$s", sha1), ("$r", resref), ("$t", (int)type));
            Res(Server, "1111", "myclasses", ResType.TwoDA);
            Res(Server, "2222", "po_srv_m", ResType.Tga);
            Res(Server, "3333", "t_wall_m", ResType.Tga);
            Res(Other, "4444", "po_other_h", ResType.Dds);
        }
        using (var shard = Db(Path.Combine(folder, "nwsyncdata_0.sqlite3")))
        {
            Exec(shard, "CREATE TABLE resrefs (sha1 text not null, data blob not null)");
            void Blob(string sha1, byte[] data) => Exec(shard, "insert into resrefs (sha1, data) values ($s, $d)", ("$s", sha1), ("$d", data));
            Blob("1111", CompressedBuffer.Wrap("NSYC", Encoding.ASCII.GetBytes("2DA V2.0\n\nLABEL\n0 synced\n")));
            Blob("2222", CompressedBuffer.Wrap("NSYC", [1, 2, 3], CompressedBuffer.AlgorithmNone));
            Blob("3333", [9, 9]);
            Blob("4444", [7, 7, 7]); // stored plain
        }
        return new GamePaths(Path.Combine(root, "game"), user);
    }

    [Fact]
    public void ManifestsAreListedLatestUsedFirstWithTheirModuleNames()
    {
        var root = Directory.CreateTempSubdirectory("ownws").FullName;
        try
        {
            var paths = Cache(root);
            var list = NwSync.Manifests(paths);
            Assert.Equal(new[] { Server, Other }, list.Select(m => m.Sha1));
            Assert.Equal("Server World", list[0].ModuleName);
            Assert.True(NwSync.Has(paths, Server.ToUpperInvariant()));
            Assert.False(NwSync.Has(paths, "cccc"));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void AManifestsResourcesReadFromTheShardsUnwrapped()
    {
        var root = Directory.CreateTempSubdirectory("ownws").FullName;
        try
        {
            var paths = Cache(root);
            using var source = NwSyncSource.ForManifests(paths, [Server]);
            Assert.Equal(3, source.Count);
            Assert.StartsWith("2DA V2.0", Encoding.ASCII.GetString(source.Read(ResKey.Of("MyClasses", ResType.TwoDA))!));
            Assert.Equal(new byte[] { 1, 2, 3 }, source.Read(ResKey.Of("po_srv_m", ResType.Tga)));
            Assert.Equal(new byte[] { 9, 9 }, source.Read(ResKey.Of("t_wall_m", ResType.Tga)));
            Assert.Null(source.Read(ResKey.Of("po_other_h", ResType.Dds))); // the other manifest's
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void EveryManifestsPortraitsJoinTheCustomPortraits()
    {
        var root = Directory.CreateTempSubdirectory("ownws").FullName;
        try
        {
            var paths = Cache(root);
            Assert.Equal(new[] { "po_other_", "po_srv_" }, NwSync.Portraits(paths));
            Assert.Equal(new[] { "po_other_", "po_srv_" }, CustomPortraits.List(paths));
            using var portraits = NwSyncSource.Portraits(paths)!;
            Assert.Equal(2, portraits.Count); // not t_wall_m
            Assert.Equal(new byte[] { 7, 7, 7 }, portraits.Read(ResKey.Of("po_other_h", ResType.Dds)));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void AServersManifestStandsForItsHaks()
    {
        var root = Directory.CreateTempSubdirectory("ownws").FullName;
        try
        {
            var paths = Cache(root);
            using (var rm = ResMan.ForClient(paths, [NwSync.HakPrefix + Server, "server_hak"], ""))
            {
                Assert.Empty(rm.MissingHaks);
                Assert.Equal("synced", rm.TwoDA("myclasses").Get(0, "LABEL"));
            }
            using (var rm = ResMan.ForClient(paths, [NwSync.HakPrefix + "cccc", "server_hak"], ""))
                Assert.Equal(new[] { NwSync.HakPrefix + "cccc", "server_hak" }, rm.MissingHaks);
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>A repository served from memory: path → bytes; counts the data files fetched.</summary>
    sealed class FakeRepo(Dictionary<string, byte[]> files) : HttpMessageHandler
    {
        public int DataFetches;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath.TrimStart('/');
            if (path.StartsWith("repo/data/")) Interlocked.Increment(ref DataFetches);
            return Task.FromResult(files.TryGetValue(path, out var b)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(b) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    static string Sha(byte[] b) => Convert.ToHexString(SHA1.HashData(b)).ToLowerInvariant();

    /// <summary>A repository with one manifest: module.ifo (one hak, a custom talk table), an area, a 2DA, a second name for the 2DA.</summary>
    static (Dictionary<string, byte[]> Files, string Manifest) Repo(bool prc8 = false)
    {
        var ifo = new OpenWinter.Aurora.Formats.GffStruct();
        ifo.SetList("Mod_HakList", [new OpenWinter.Aurora.Formats.GffStruct(8).SetString("Mod_Hak", "prc8_top")]);
        ifo.SetString("Mod_CustomTlk", "");
        ifo.SetList("Mod_Area_list", [new OpenWinter.Aurora.Formats.GffStruct(6).SetResRef("Area_Name", "start")]);
        var res = new (string ResRef, ushort Type, byte[] Data)[]
        {
            ("module", ResType.Ifo, OpenWinter.Aurora.Formats.Gff.Write(ifo, "IFO ")),
            ("start", ResType.Are, OpenWinter.Aurora.Formats.Gff.Write(new OpenWinter.Aurora.Formats.GffStruct(), "ARE ")),
            ("myclasses", ResType.TwoDA, Encoding.ASCII.GetBytes("2DA V2.0\n\nLABEL\n0 downloaded\n")),
        };
        if (prc8) res = [.. res, ("prc8_consortium", ResType.Tlk, Encoding.ASCII.GetBytes("TLK V3.0 the server's"))];
        var files = new Dictionary<string, byte[]>();
        var m = new MemoryStream();
        var w = new BinaryWriter(m);
        w.Write(Encoding.ASCII.GetBytes("NSYM")); w.Write(3u); w.Write((uint)res.Length); w.Write(1u);
        foreach (var (r, t, d) in res.OrderBy(x => Sha(x.Data)))
        {
            var sha = Sha(d);
            w.Write(Convert.FromHexString(sha)); w.Write((uint)d.Length);
            var name = new byte[16]; Encoding.ASCII.GetBytes(r).CopyTo(name, 0); w.Write(name); w.Write(t);
            files[$"repo/data/sha1/{sha[..2]}/{sha[2..4]}/{sha}"] = CompressedBuffer.Wrap("NSYC", d);
        }
        // A second name for the 2DA's data.
        int index = res.OrderBy(x => Sha(x.Data)).Select((x, i) => (x, i)).First(p => p.x.ResRef == "myclasses").i;
        w.Write((uint)index); var alias = new byte[16]; Encoding.ASCII.GetBytes("myclasses2").CopyTo(alias, 0); w.Write(alias); w.Write(ResType.TwoDA);
        w.Flush();
        var manifest = Sha(m.ToArray());
        files[$"repo/manifests/{manifest}"] = m.ToArray();
        files[$"repo/manifests/{manifest}.json"] = Encoding.UTF8.GetBytes("{\"module_name\":\"Test Tale\",\"total_bytes\":10,\"total_files\":4,\"includes_module_contents\":true}");
        files["repo/repository.json"] = Encoding.UTF8.GetBytes("{\"name\":\"Repo\",\"campaigns\":[{\"name\":\"Saga\",\"modules\":[\"u1\"]}],\"modules\":[{\"uuid\":\"u1\",\"name\":\"Test Tale\",\"versions\":[{\"identifier\":\"" + manifest + "\",\"version\":\"1.0\"}]},{\"uuid\":\"u2\",\"hidden\":true,\"name\":\"Hidden\",\"versions\":[{\"identifier\":\"" + manifest + "\"}]}]}");
        return (files, manifest);
    }

    [Fact]
    public async Task ARepositoryDownloadsIntoTheOwnCacheAndPlaysAsAModule()
    {
        var root = Directory.CreateTempSubdirectory("ownws").FullName;
        var own = NwSync.OwnFolder;
        try
        {
            var paths = Cache(root);
            NwSync.OwnFolder = Path.Combine(root, "own");
            var (files, manifest) = Repo();
            var handler = new FakeRepo(files);
            using var http = new HttpClient(handler);

            var repo = await NwSyncRepository.Load(http, "http://x/repo/");
            Assert.Equal("Repo", repo.Name);
            Assert.Equal("Test Tale", Assert.Single(repo.Modules).Name); // the hidden one is left out
            Assert.Equal(manifest, repo.Modules[0].Versions[0].Manifest);
            Assert.Equal(new[] { "u1" }, Assert.Single(repo.Campaigns).Modules);

            var reports = new List<NwSyncDownload.Progress>();
            await NwSyncDownload.Run(http, repo.Url, manifest, NwSync.OwnFolder, NwSync.Folders(paths), new Progress<NwSyncDownload.Progress>(reports.Add));
            Assert.Equal(3, handler.DataFetches);
            Assert.True(NwSync.Has(paths, manifest));
            Assert.Equal("Test Tale", NwSync.Manifests(paths).First(m => m.Sha1 == manifest).ModuleName);
            using (var source = NwSyncSource.ForManifests(paths, [manifest]))
            {
                Assert.Equal(4, source.Count);
                Assert.Equal(source.Read(ResKey.Of("myclasses", ResType.TwoDA)), source.Read(ResKey.Of("myclasses2", ResType.TwoDA)));
            }

            // Again: nothing to fetch.
            await NwSyncDownload.Run(http, repo.Url, manifest, NwSync.OwnFolder, NwSync.Folders(paths));
            Assert.Equal(3, handler.DataFetches);

            var mod = Path.Combine(root, "user", "modules", NwSyncModule.FolderName, NwSyncModule.FileName("Test: Tale", manifest));
            Assert.True(NwSyncModule.Write(paths, manifest, mod));
            Assert.EndsWith($"Test_ Tale [{manifest[..8]}].mod", mod);
            Assert.Equal(mod, NwSyncModule.Made(paths)[manifest[..8]]);
            Assert.Empty(ResMan.MissingContent(paths, mod));
            using var rm = ResMan.ForModule(paths, mod);
            Assert.Empty(rm.MissingHaks); // prc8_top is in the manifest
            Assert.Equal("downloaded", rm.TwoDA("myclasses").Get(0, "LABEL"));
            Assert.Equal(new[] { NwSync.HakPrefix + manifest, "prc8_top" }, ResMan.ModuleHaks(OpenWinter.Aurora.Formats.Gff.Read(rm.ModuleSource!.Read(ResKey.Of("module", ResType.Ifo))!)));
            Assert.True(rm.ModuleSource!.Contains(ResKey.Of("start", ResType.Are)));
        }
        finally
        {
            NwSync.OwnFolder = own;
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void ThePrc8HaksAreTheEditorsPrc8Haks() =>
        Assert.Equal(OpenWinter.Editor.Conversion.Prc8Install.Haks, NwSyncModule.Prc8Haks);

    [Fact]
    public async Task AManifestWithItsOwnPrc8PlaysWithOursOnTop()
    {
        var root = Directory.CreateTempSubdirectory("ownws").FullName;
        var own = NwSync.OwnFolder;
        try
        {
            var paths = Cache(root);
            NwSync.OwnFolder = Path.Combine(root, "own");
            var (files, manifest) = Repo(prc8: true);
            using var http = new HttpClient(new FakeRepo(files));
            await NwSyncDownload.Run(http, "http://x/repo/", manifest, NwSync.OwnFolder, NwSync.Folders(paths));
            var mod = Path.Combine(root, "user", "modules", NwSyncModule.FolderName, NwSyncModule.FileName("Prc Tale", manifest));

            // Without our PRC8 installed the manifest's own stays.
            Assert.True(NwSyncModule.Write(paths, manifest, mod));
            Assert.Equal(new[] { NwSync.HakPrefix + manifest, "prc8_top" }, ResMan.ModuleHaks(Ifo(mod)));

            // With it, ours goes on top, and our talk table.
            Directory.CreateDirectory(Path.Combine(root, "user", "hak"));
            Directory.CreateDirectory(Path.Combine(root, "user", "tlk"));
            foreach (var h in NwSyncModule.Prc8Haks) File.WriteAllBytes(Path.Combine(root, "user", "hak", h + ".hak"), []);
            File.WriteAllBytes(Path.Combine(root, "user", "tlk", NwSyncModule.Prc8Tlk + ".tlk"), []);
            Assert.True(NwSyncModule.Refresh(paths, manifest, mod)); // made before PRC8 was there: made again
            Assert.False(NwSyncModule.Refresh(paths, manifest, mod));
            var ifo = Ifo(mod);
            Assert.Equal(NwSyncModule.Prc8Haks.Append(NwSync.HakPrefix + manifest).Append("prc8_top"), ResMan.ModuleHaks(ifo));
            Assert.Equal(NwSyncModule.Prc8Tlk, ifo.GetString("Mod_CustomTlk"));
        }
        finally
        {
            NwSync.OwnFolder = own;
            Directory.Delete(root, true);
        }

        static OpenWinter.Aurora.Formats.GffStruct Ifo(string mod)
        {
            using var erf = new ErfSource(mod);
            return OpenWinter.Aurora.Formats.Gff.Read(erf.Read(ResKey.Of("module", ResType.Ifo))!);
        }
    }

    [Fact]
    public async Task AFileWhoseSha1DoesNotMatchStopsTheDownloadAndTheManifestIsNotListed()
    {
        var root = Directory.CreateTempSubdirectory("ownws").FullName;
        try
        {
            var paths = Cache(root);
            var (files, manifest) = Repo();
            var bad = files.Keys.First(k => k.StartsWith("repo/data/"));
            files[bad] = CompressedBuffer.Wrap("NSYC", [1, 2, 3]);
            using var http = new HttpClient(new FakeRepo(files));
            var own = Path.Combine(root, "own");
            await Assert.ThrowsAnyAsync<Exception>(() => NwSyncDownload.Run(http, "http://x/repo", manifest, own, []));
            Assert.DoesNotContain(NwSync.Manifests(own), m => m.Sha1 == manifest);
        }
        finally { Directory.Delete(root, true); }
    }
}
