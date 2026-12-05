using OpenWinter.Aurora.Resources;
using OpenWinter.Client.UI.Kit;
using Godot;

namespace OpenWinter.Client.UI.FrontEnd;

/// <summary>
/// New Game's NWSync module library (the user, 12-05: "Nsyncc 預設 +這個倉庫來源 https://nwsync.click/prc 劇本 玩家可正常下載
/// 遊玩 而且一樣玩可以勾選拓展包跟dm模式"): the modules of the NWSync repositories in the settings (PRC Presents by
/// default), by campaign. Play on one not downloaded downloads it into OpenWinter's own NWSync folder (the files any
/// cache, NWN:EE's included, holds already are not fetched again) and makes its module file (modules/nwsync); from then
/// on it starts as any other module, with the expansion pack box and the Dungeon Master box.
/// </summary>
public partial class ModuleBrowser
{
    static readonly System.Net.Http.HttpClient Http = MakeHttp();

    static System.Net.Http.HttpClient MakeHttp()
    {
        var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("OpenWinter");
        return http;
    }

    /// <summary>The repositories read this run (or why one could not be), by address.</summary>
    static readonly Dictionary<string, NwSyncRepository?> NwRepos = new(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, string> NwProblems = new(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, NwSyncRepository.ManifestInfo?> NwInfos = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The download under way (one at a time), kept while New Game is closed and opened again.</summary>
    sealed class NwJob
    {
        public required string Manifest, Repo, Name;
        public NwSyncDownload.Progress Progress;
        public string Stage = "";
        public string? Problem;
        public bool Done;
        public readonly CancellationTokenSource Cancel = new();
    }
    static NwJob? _nwJob;

    Godot.Timer? _nwTimer;
    static bool _nwLoading;

    static IReadOnlyList<string> NwRepoUrls() =>
        Settings.Current.Gameplay.NwSyncRepositories.Select(NwSyncRepository.Normalize).Where(u => u.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>From _Ready: reads the repositories not read yet, and follows the download.</summary>
    void NwSyncStart()
    {
        _nwTimer = new Godot.Timer { WaitTime = 0.25, Autostart = true };
        _nwTimer.Timeout += NwSyncTick;
        AddChild(_nwTimer);
        if (OfferPack) { _ = NwSyncLoad(); _ = NwLocalLoad(); }
    }

    /// <summary>
    /// The modules on this computer by name and description (the user's modules, the game's data/mod), read once a run:
    /// a translated copy gives a repository module its Chinese name and description (<see cref="NwSyncLocal"/>).
    /// </summary>
    static IReadOnlyList<NwSyncLocal.Local>? NwLocals;
    /// <summary>
    /// The Chinese patch's translations of the repositories' text (the user, 12-05: "我的漢化早就做介面和話了"):
    /// localization/nwsync/cn/*.json, its tools/curated_zh files as they are ("repo.name", "repo.description",
    /// "&lt;uuid&gt;.name", "&lt;uuid&gt;.description" of the campaigns and modules). Read once; empty when not Chinese.
    /// </summary>
    static List<Dictionary<string, string>>? NwTexts;

    static List<Dictionary<string, string>> NwTranslations()
    {
        if (NwTexts != null) return NwTexts;
        NwTexts = new();
        if (!UiLanguage.IsChinese) return NwTexts;
        var roots = new[] { System.IO.Path.GetDirectoryName(OS.GetExecutablePath()), ProjectSettings.GlobalizePath("res://") + "/.." };
        var folder = roots.Where(r => !string.IsNullOrEmpty(r)).Select(r => System.IO.Path.Combine(r!, "localization", "nwsync", "cn"))
            .FirstOrDefault(System.IO.Directory.Exists);
        if (folder == null) return NwTexts;
        foreach (var file in System.IO.Directory.EnumerateFiles(folder, "*.json").Order(StringComparer.Ordinal))
            try { if (System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(System.IO.File.ReadAllText(file)) is { } d) NwTexts.Add(d); }
            catch (Exception e) when (e is System.Text.Json.JsonException or System.IO.IOException) { GD.PrintErr($"[nwsync] {file}: {e.Message}"); }
        return NwTexts;
    }

    /// <summary>The translation for a repository: the file that knows most of its modules; null without one.</summary>
    static Dictionary<string, string>? NwTranslation(NwSyncRepository repo) =>
        NwTranslations().Select(d => (d, n: repo.Modules.Count(m => d.ContainsKey(m.Uuid + ".name")))).Where(x => x.n > 0).MaxBy(x => x.n).d;

    /// <summary>The library entries played from a translated copy, by its file (read once).</summary>
    static readonly Dictionary<string, FrontEndContent.ModuleInfo> NwChinese = new(StringComparer.OrdinalIgnoreCase);
    static bool _nwLocalReading;

    async Task NwLocalLoad()
    {
        if (NwLocals != null || _nwLocalReading) return;
        _nwLocalReading = true;
        var paths = Paths.Paths;
        try
        {
            NwLocals = await Task.Run(() =>
            {
                var talk = FrontEndContent.BaseTalk(paths);
                var files = FrontEndContent.FindModules(paths).Where(m => !m.Official && !IsNwSyncFile(m)).ToList();
                var dataMod = System.IO.Path.Combine(paths.GameRoot, "data", "mod");
                if (System.IO.Directory.Exists(dataMod))
                    files.AddRange(System.IO.Directory.EnumerateFiles(dataMod, "*.mod").Select(f => new FrontEndContent.ModuleInfo { Path = f, Group = "" }));
                var list = new List<NwSyncLocal.Local>();
                foreach (var m in files)
                {
                    FrontEndContent.Describe(m, paths, talk);
                    if (m.Readable) list.Add(new NwSyncLocal.Local(m.FileName, m.Name, m.Description, m.Path));
                }
                return (IReadOnlyList<NwSyncLocal.Local>)list;
            });
        }
        catch (Exception e) { GD.PrintErr("[nwsync] local names: " + e.Message); NwLocals = []; }
        finally { _nwLocalReading = false; }
        if (IsInstanceValid(this) && NwRepos.Count > 0) Rebuild();
    }

    async Task NwSyncLoad()
    {
        if (_nwLoading) return;
        var wanted = NwRepoUrls().Where(u => !NwRepos.ContainsKey(u)).ToList();
        if (wanted.Count == 0) return;
        _nwLoading = true;
        try
        {
            foreach (var url in wanted)
            {
                try
                {
                    var repo = await NwSyncRepository.Load(Http, url);
                    NwRepos[url] = repo;
                    NwProblems.Remove(url);
                    // The pictures, kept beside the downloads.
                    _ = NwSyncAsset(repo, repo.HeaderImage);
                }
                catch (Exception e) when (e is System.Net.Http.HttpRequestException or System.Text.Json.JsonException or TaskCanceledException or InvalidOperationException)
                {
                    NwRepos[url] = null;
                    NwProblems[url] = e.Message;
                }
            }
        }
        finally { _nwLoading = false; }
        if (IsInstanceValid(this)) Rebuild();
    }

    static string NwAssetFolder => System.IO.Path.Combine(NwSync.OwnFolder ?? ProjectSettings.GlobalizePath("user://nwsync"), "assets");

    /// <summary>A repository picture on disk (fetched once); null until it is.</summary>
    static string? NwAssetPath(string relative) =>
        relative.Length == 0 ? null : System.IO.Path.Combine(NwAssetFolder, System.IO.Path.GetFileName(relative));

    static readonly HashSet<string> NwAssetsFetching = new(StringComparer.OrdinalIgnoreCase);

    static async Task<string?> NwSyncAsset(NwSyncRepository repo, string relative)
    {
        if (NwAssetPath(relative) is not { } path) return null;
        if (System.IO.File.Exists(path)) return path;
        if (!NwAssetsFetching.Add(path)) return null;
        try
        {
            var bytes = await Http.GetByteArrayAsync(repo.Asset(relative));
            System.IO.Directory.CreateDirectory(NwAssetFolder);
            await System.IO.File.WriteAllBytesAsync(path + ".part", bytes);
            System.IO.File.Move(path + ".part", path, overwrite: true);
            return path;
        }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or System.IO.IOException or TaskCanceledException or UnauthorizedAccessException)
        {
            return null;
        }
        finally { NwAssetsFetching.Remove(path); }
    }

    /// <summary>A module's newest version.</summary>
    static NwSyncRepository.Version Latest(NwSyncRepository.Module m) => m.Versions.MaxBy(v => v.CreatedAt) ?? m.Versions[0];

    /// <summary>Whether a module file in the nwsync folder is one the library lists (it shows there, not under local modules).</summary>
    static bool IsNwSyncFile(FrontEndContent.ModuleInfo m) =>
        m.RelPath.StartsWith(NwSyncModule.FolderName + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
        || m.RelPath.StartsWith(NwSyncModule.FolderName + "/", StringComparison.OrdinalIgnoreCase);

    /// <summary>From BuildCards: the library's groups, after the local modules.</summary>
    void NwSyncGroups(Action<FrontEndContent.ModuleInfo, Container> addCard, Func<string, string, VBoxContainer, int, bool, bool, Button> fold)
    {
        if (!OfferPack) return;
        var body = Ui.VBox(Palette.Space2);
        body.Visible = false;
        _list.AddChild(new Control { CustomMinimumSize = new Vector2(0, 10) });
        _list.AddChild(fold("nwsync", UiLanguage.T("NWSync module library"), body, Palette.FontBody + 3, true, false));
        _list.AddChild(body);

        var made = NwSyncModule.Made(Paths.Paths);
        var byPath = _modules.ToDictionary(m => System.IO.Path.GetFullPath(m.Path), m => m, StringComparer.OrdinalIgnoreCase);
        var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        FrontEndContent.ModuleInfo Entry(NwSyncRepository repo, NwSyncRepository.Module rm, string campaign, Dictionary<string, string>? tr)
        {
            var v = Latest(rm);
            var zh = UiLanguage.IsChinese && NwLocals != null ? NwSyncLocal.For(rm.Name, campaign, NwLocals) : null;
            FrontEndContent.ModuleInfo m;
            if (zh is { Path.Length: > 0 } && System.IO.File.Exists(zh.Path))
            {
                // Translated by the Chinese patch (the user, 12-05: "先接已漢化的"): played from that copy, nothing downloaded.
                m = NwChinese.TryGetValue(zh.Path, out var known) ? known : NwChinese[zh.Path] = new FrontEndContent.ModuleInfo { Path = zh.Path, Group = "NWSync" };
                FrontEndContent.Describe(m, Paths.Paths, null);
                m.NwSyncChinese = true;
            }
            else if (made.TryGetValue(v.Manifest[..8], out var file) && byPath.TryGetValue(System.IO.Path.GetFullPath(file), out var local))
            {
                m = local;
                listed.Add(m.Path);
            }
            else m = new FrontEndContent.ModuleInfo { Path = "", Group = "NWSync", Read = true, Readable = false };
            m.NwSyncRepo = repo.Url;
            if (!m.NwSyncChinese)
            {
                m.NwSyncManifest = v.Manifest;
                m.NwSyncVersion = v.Label;
            }
            m.NwSyncName = rm.Name;
            // The patch's translation first, then the translated copy's own name and description.
            var trName = tr?.GetValueOrDefault(rm.Uuid + ".name");
            var trDesc = tr?.GetValueOrDefault(rm.Uuid + ".description");
            m.DisplayTitle = trName is { Length: > 0 } ? trName : zh?.Title ?? rm.Name;
            m.DisplayDesc = (rm.Author.Length > 0 ? UiLanguage.F("Author: {0}", rm.Author) + "\n\n" : "")
                + (trDesc is { Length: > 0 } ? trDesc.Trim() : zh is { Description.Length: > 0 } ? zh.Description.Trim() : rm.Description.Trim());
            _nwEntries[rm.Name] = m;
            m.CoverPath = NwAssetPath(rm.HeaderImage) is { } p && System.IO.File.Exists(p) ? p : null;
            if (m.CoverPath == null) _ = NwCoverLater(repo, rm.HeaderImage, m);
            return m;
        }

        _nwFolds.Clear();
        _nwEntries.Clear();
        foreach (var url in NwRepoUrls())
        {
            if (!NwRepos.TryGetValue(url, out var repo))
            {
                body.AddChild(Ui.Pad(Ui.Text(UiLanguage.F("Reading {0}…", url), Ui.TextStyle.Caption, Palette.TextMuted), 28, 0, 0, 0));
                continue;
            }
            if (repo == null)
            {
                body.AddChild(Ui.Pad(Ui.Text(UiLanguage.F("{0} could not be read: {1}", url, NwProblems.GetValueOrDefault(url, "")), Ui.TextStyle.Caption, Palette.Danger), 28, 0, 0, 0));
                continue;
            }
            var repoBody = Ui.VBox(Palette.Space2);
            repoBody.Visible = false;
            var tr = NwTranslation(repo);
            var repoTitle = tr?.GetValueOrDefault("repo.name") is { Length: > 0 } rn ? rn : repo.Name.Length > 0 ? repo.Name : url;
            body.AddChild(Ui.Pad(fold("nwsync/" + url, repoTitle, repoBody, Palette.FontBody + 1, false, true), 28, 0, 0, 0));
            body.AddChild(Ui.Pad(repoBody, 42, 0, 0, 0));
            var byUuid = repo.Modules.ToDictionary(m => m.Uuid, m => m);
            var inCampaign = new HashSet<string>();
            foreach (var camp in repo.Campaigns)
            {
                var mods = camp.Modules.Select(id => byUuid.GetValueOrDefault(id)).OfType<NwSyncRepository.Module>().ToList();
                if (mods.Count == 0) continue;
                var campBody = Ui.VBox(Palette.Space2);
                campBody.Visible = false;
                var entries = mods.Select(rm => Entry(repo, rm, camp.Name, tr)).ToList();
                var campTitle = tr?.GetValueOrDefault(camp.Uuid + ".name") is { Length: > 0 } cn ? cn
                    : UiLanguage.IsChinese ? NwSyncLocal.Campaign(entries.Select(e => e.Title)) ?? camp.Name : camp.Name;
                repoBody.AddChild(fold("nwsync/" + url + "/" + camp.Uuid, campTitle, campBody, Palette.FontBody, false, false));
                repoBody.AddChild(Ui.Pad(campBody, 14, 0, 0, 0));
                foreach (var (rm, e) in mods.Zip(entries)) { inCampaign.Add(rm.Uuid); addCard(e, campBody); _nwFolds[rm.Name] = ["nwsync", "nwsync/" + url, "nwsync/" + url + "/" + camp.Uuid]; }
            }
            var loose = repo.Modules.Where(m => !inCampaign.Contains(m.Uuid)).OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (loose.Count > 0)
            {
                var looseBody = Ui.VBox(Palette.Space2);
                looseBody.Visible = false;
                repoBody.AddChild(fold("nwsync/" + url + "/*", UiLanguage.T("Single modules"), looseBody, Palette.FontBody, false, false));
                repoBody.AddChild(Ui.Pad(looseBody, 14, 0, 0, 0));
                foreach (var rm in loose) { addCard(Entry(repo, rm, "", tr), looseBody); _nwFolds[rm.Name] = ["nwsync", "nwsync/" + url, "nwsync/" + url + "/*"]; }
            }
        }

        // Module files of the library no repository lists now (another version, a repository taken off): still playable.
        var older = _modules.Where(m => IsNwSyncFile(m) && !listed.Contains(m.Path)).ToList();
        if (older.Count > 0)
        {
            var olderBody = Ui.VBox(Palette.Space2);
            olderBody.Visible = false;
            body.AddChild(Ui.Pad(fold("nwsync/older", UiLanguage.T("Downloaded earlier"), olderBody, Palette.FontBody + 1, false, false), 28, 0, 0, 0));
            body.AddChild(Ui.Pad(olderBody, 42, 0, 0, 0));
            foreach (var m in older) addCard(m, olderBody);
        }

        // More repositories: an address added here is kept in the settings.
        var add = Ui.HBox(6);
        var address = new LineEdit { PlaceholderText = UiLanguage.T("Add an NWSync repository address"), SizeFlagsHorizontal = SizeFlags.ExpandFill, ClearButtonEnabled = true };
        void AddRepo()
        {
            var url = NwSyncRepository.Normalize(address.Text);
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return;
            Settings.Update(s => { if (!s.Gameplay.NwSyncRepositories.Contains(url, StringComparer.OrdinalIgnoreCase)) s.Gameplay.NwSyncRepositories.Add(url); });
            _foldOpen["nwsync"] = true;
            _ = NwSyncLoad();
            Rebuild();
        }
        address.TextSubmitted += _ => AddRepo();
        add.AddChild(address);
        add.AddChild(Ui.Button(UiLanguage.T("Add"), AddRepo, "GhostButton"));
        body.AddChild(Ui.Pad(add, 28, 0, 0, 0));
    }

    /// <summary>The folds a library module sits in, by its name (for <see cref="NwSyncShow"/>).</summary>
    readonly Dictionary<string, string[]> _nwFolds = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, FrontEndContent.ModuleInfo> _nwEntries = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>For captures: whether the repositories are read.</summary>
    public bool NwSyncListed => NwRepoUrls().All(NwRepos.ContainsKey) && !_nwLoading;

    /// <summary>For captures: a download is under way; and what went wrong with the last.</summary>
    public static bool NwSyncDownloading => _nwJob is { Done: false };
    public static string? NwSyncProblem => _nwJob?.Problem;

    /// <summary>For captures: opens the folds down to a library module and chooses it; false when no repository lists it.</summary>
    public async Task<bool> NwSyncShow(string name)
    {
        var key = _nwFolds.Keys.FirstOrDefault(k => k.Contains(name, StringComparison.OrdinalIgnoreCase));
        if (key == null) return false;
        foreach (var fold in _nwFolds[key]) _foldOpen[fold] = true;
        Rebuild();
        // The list may be built again meanwhile (names read, local translations read): wait for the card.
        for (int i = 0; i < 300; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (i < 2 || NwLocals == null) continue;
            if (_nwEntries.TryGetValue(key, out var entry) && _cards.FirstOrDefault(c => c.Module == entry) is { Module: { } m, Card: { } card })
            {
                Select(m);
                card.GrabFocus();
                return true;
            }
        }
        return false;
    }

    /// <summary>For captures: presses Play (Download, Stop, Play) on the chosen module.</summary>
    public void PressPlay() { if (_selected != null) Launch(_selected); }
    /// <summary>For captures: the chosen module is still to be downloaded.</summary>
    public bool NwSyncPending => _selected is { } m && NwPending(m);
    /// <summary>For captures: the play button is waiting (an edition being made).</summary>
    public bool PlayBusy => _play is { } b && IsInstanceValid(b) && b.Disabled;

    async Task NwCoverLater(NwSyncRepository repo, string relative, FrontEndContent.ModuleInfo m)
    {
        if (await NwSyncAsset(repo, relative) is not { } path || !IsInstanceValid(this)) return;
        m.CoverPath = path;
        var card = _cards.FirstOrDefault(c => c.Module == m);
        if (card.Thumb != null && Cover(path) is { } tex) { card.Thumb.Texture = tex; FrontEndUi.FadeIn(card.Thumb, 0.3); }
        if (_selected == m) Select(m);
    }

    /// <summary>A library entry whose module file is not made yet.</summary>
    static bool NwPending(FrontEndContent.ModuleInfo m) => m.NwSyncManifest != null && m.Path.Length == 0;

    /// <summary>From Select: the library's chips, the size, and Play or Download.</summary>
    void NwSyncSelected(FrontEndContent.ModuleInfo m)
    {
        if (_play == null) return;
        if (m.NwSyncManifest == null) { _play.Text = UiLanguage.T(PlayText); _play.Disabled = _making; return; }
        _chips.AddChild(FrontEndUi.Chip("NWSync", Palette.Info));
        if (m.NwSyncVersion is { Length: > 0 } version) _chips.AddChild(FrontEndUi.Chip(version));
        if (!NwPending(m)) { _play.Text = UiLanguage.T(PlayText); return; }
        if (NwInfos.TryGetValue(m.NwSyncManifest, out var info))
        {
            if (info != null) _chips.AddChild(FrontEndUi.Chip(UiLanguage.F("{0} to download (at most)", FrontEndContent.FormatSize(info.TotalBytes))));
        }
        else _ = NwInfoLater(m);
        bool mine = _nwJob is { Done: false } job && job.Manifest == m.NwSyncManifest;
        _play.Text = mine ? UiLanguage.T("Stop downloading") : UiLanguage.T("Download");
        _play.Disabled = _nwJob is { Done: false } && !mine;
        if (!mine) _description.Text = UiLanguage.T("Not downloaded yet. Download fetches it from the NWSync repository; files already on this computer are not fetched again.") + "\n\n" + _description.Text;
    }

    async Task NwInfoLater(FrontEndContent.ModuleInfo m)
    {
        var manifest = m.NwSyncManifest!;
        NwInfos[manifest] = null;
        NwInfos[manifest] = await NwSyncRepository.Info(Http, m.NwSyncRepo!, manifest);
        if (IsInstanceValid(this) && _selected == m) Select(m);
    }

    /// <summary>From Launch: Download (or Stop) on an entry not made yet. True when it was one.</summary>
    bool NwSyncLaunch(FrontEndContent.ModuleInfo m)
    {
        if (!NwPending(m))
        {
            // Made before: our PRC8 on top of a manifest that carries its own, if that changed since.
            if (m.NwSyncManifest is { } sha && m.Path.Length > 0 && System.IO.File.Exists(m.Path))
                try { NwSyncModule.Refresh(Paths.Paths, sha, m.Path); }
                catch (Exception e) { GD.PrintErr("[nwsync] " + e.Message); }
            return false;
        }
        if (_nwJob is { Done: false } running)
        {
            if (running.Manifest == m.NwSyncManifest) running.Cancel.Cancel();
            return true;
        }
        var job = new NwJob { Manifest = m.NwSyncManifest!, Repo = m.NwSyncRepo!, Name = m.NwSyncName ?? m.Title };
        _nwJob = job;
        var paths = Paths.Paths;
        _ = Task.Run(async () =>
        {
            try
            {
                var own = NwSync.OwnFolder ?? throw new InvalidOperationException("no NWSync folder");
                if (!NwSync.Has(paths, job.Manifest))
                {
                    job.Stage = "download";
                    await NwSyncDownload.Run(Http, job.Repo, job.Manifest, own, NwSync.Folders(paths).Where(f => f != own).ToList(),
                        new SyncProgress(p => job.Progress = p), job.Cancel.Token);
                }
                job.Stage = "module";
                var target = System.IO.Path.Combine(paths.UserFolder("modules"), NwSyncModule.FolderName, NwSyncModule.FileName(job.Name, job.Manifest));
                if (!NwSyncModule.Write(paths, job.Manifest, target)) job.Problem = UiLanguage.T("This NWSync content has no module in it: it can't be played on its own.");
            }
            catch (OperationCanceledException) { job.Problem = UiLanguage.T("Download stopped. Download again to go on from where it stopped."); }
            catch (Exception e)
            {
                GD.PrintErr("[nwsync] " + e);
                job.Problem = UiLanguage.F("Download failed: {0}", e.Message);
            }
            finally { job.Done = true; }
        });
        NwSyncTick();
        return true;
    }

    /// <summary>Calls back on the reporting thread (the job is read by the timer).</summary>
    sealed class SyncProgress(Action<NwSyncDownload.Progress> report) : IProgress<NwSyncDownload.Progress>
    {
        public void Report(NwSyncDownload.Progress value) => report(value);
    }

    bool _nwShownDone;

    void NwSyncTick()
    {
        if (_nwJob is not { } job || _play == null) return;
        bool shown = _selected is { } s && s.NwSyncManifest == job.Manifest;
        if (!job.Done)
        {
            _nwShownDone = false;
            var p = job.Progress;
            string line = job.Stage == "module" ? UiLanguage.T("Making the module file…")
                : p.TotalFiles == 0 ? UiLanguage.T("Reading the manifest…")
                : UiLanguage.F("Downloading: {0} of {1} files, {2} / {3}", p.Files, p.TotalFiles, FrontEndContent.FormatSize(p.Bytes), FrontEndContent.FormatSize(p.TotalBytes));
            if (shown)
            {
                _description.Text = job.Name + "\n" + line;
                _play.Text = UiLanguage.T("Stop downloading");
            }
            return;
        }
        if (_nwShownDone) return;
        _nwShownDone = true;
        if (job.Problem != null)
        {
            if (shown) { _description.Text = job.Problem; _play.Text = UiLanguage.T("Download"); _play.Disabled = false; }
            return;
        }
        // Made: list it again, the new module file chosen.
        var manifest = job.Manifest;
        _modules.Clear();
        foreach (var m in FrontEndContent.FindModules(Paths.Paths)) _modules.Add(m);
        _foldOpen["nwsync"] = true;
        foreach (var c in _list.GetChildren()) c.QueueFree();
        _cards.Clear();
        Callable.From(() =>
        {
            if (!IsInstanceValid(this)) return;
            BuildCards();
            if (_cards.FirstOrDefault(c => c.Module.NwSyncManifest == manifest && !NwPending(c.Module)).Module is { } ready) Select(ready);
            _ = DescribeAll();
        }).CallDeferred();
    }
}
