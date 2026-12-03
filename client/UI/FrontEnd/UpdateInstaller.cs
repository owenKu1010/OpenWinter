using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Content;
using Godot;

namespace OpenWinter.Client.UI.FrontEnd;

/// <summary>
/// The update check and install shared by the Updates page and the prompt at start-up: asks GitHub for the latest release,
/// downloads the zip, and installs it beside this copy (<see cref="ForkUpdate"/>).
/// </summary>
public static class UpdateInstaller
{
    static bool _checkedThisRun;

    public static System.Net.Http.HttpClient Client(TimeSpan timeout)
    {
        var http = new System.Net.Http.HttpClient { Timeout = timeout, MaxResponseContentBufferSize = 1 << 20 };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("OpenWinter-ZH");
        return http;
    }

    public static string ProgramFolder() => System.IO.Path.GetFullPath(System.IO.Path.GetDirectoryName(OS.GetExecutablePath())!);

    /// <summary>Installing needs the packaged Windows program; anywhere else the download page is the way.</summary>
    public static bool CanInstall => OperatingSystem.IsWindows()
        && System.IO.Path.GetFileName(OS.GetExecutablePath()).Equals("OpenWinter.exe", StringComparison.OrdinalIgnoreCase);

    /// <summary>The release JSON of the channel's newest release, or null when GitHub can't be reached.</summary>
    public static async Task<string?> FetchLatest(bool dev)
    {
        try
        {
            using var http = Client(TimeSpan.FromSeconds(10));
            // The dev channel reads the whole release list (pre-releases included) and takes the newest of it.
            return dev ? ForkRelease.PickLatest(await http.GetStringAsync(ForkRelease.ReleasesApi), includeDev: true)
                : await http.GetStringAsync(ForkRelease.LatestApi);
        }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            GD.Print("[update] check failed: " + e.Message);
            return null;
        }
    }

    /// <summary>Downloads, verifies and installs, then starts the new copy and quits. Returns false (with the reason in <paramref name="status"/>)
    /// when it failed; also false, silently, once <paramref name="alive"/> says the screen is gone.</summary>
    public static async Task<bool> DownloadAndInstall(ForkUpdate.Asset asset, Action<string> status, Func<bool> alive, SceneTree tree)
    {
        string zip = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "openwinter-update-" + Guid.NewGuid().ToString("N") + ".zip");
        string? exe = null;
        try
        {
            using (var http = Client(TimeSpan.FromMinutes(30)))
            using (var response = await http.GetAsync(asset.Url, System.Net.Http.HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                await using var source = await response.Content.ReadAsStreamAsync();
                await using var file = System.IO.File.Create(zip);
                var buffer = new byte[1 << 17];
                long done = 0;
                int shown = -1, read;
                // A stalled connection gives up after a minute without data.
                using var idle = new CancellationTokenSource();
                while (true)
                {
                    idle.CancelAfter(TimeSpan.FromMinutes(1));
                    if ((read = await source.ReadAsync(buffer, idle.Token)) == 0) break;
                    if (!alive()) return false; // the screen closed: give up and clean up
                    if ((done += read) > asset.Size) throw new System.IO.InvalidDataException(UiLanguage.T("The download is larger than announced."));
                    await file.WriteAsync(buffer.AsMemory(0, read));
                    int percent = (int)(done * 100 / asset.Size);
                    if (percent != shown) status(UiLanguage.F("Downloading… {0}%", shown = percent));
                }
            }
            if (!alive()) return false;
            status(UiLanguage.T("Verifying and installing…"));
            string folder = ProgramFolder();
            exe = await Task.Run(() => ForkUpdate.Install(zip, asset, folder));
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe)
                { WorkingDirectory = System.IO.Path.GetDirectoryName(exe)!, UseShellExecute = true });
            tree.Quit();
            return true;
        }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or OperationCanceledException or System.IO.IOException
            or System.IO.InvalidDataException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            GD.PrintErr("[update] install failed: " + e);
            if (alive())
                status(exe != null
                    ? UiLanguage.F("Installed, but it could not be started. Run it from: {0}", exe)
                    : UiLanguage.F("Update failed; this version is unchanged. {0}", e.Message));
            return false;
        }
        finally
        {
            try { System.IO.File.Delete(zip); }
            catch (System.IO.IOException) { }
        }
    }

    /// <summary>
    /// Once per run, from the main menu: if the switch is on and a newer release (not yet asked about) exists, asks whether to install it.
    /// "Later" and closing remember the version so the same release is not asked about again; the Updates page still offers it.
    /// </summary>
    public static async void PromptOnce(Control host)
    {
        var s = Settings.Current.Interface;
        if (_checkedThisRun || !s.AutoCheckUpdates || !CanInstall || Settings.Locked) return;
        _checkedThisRun = true;
        bool dev = s.UpdateChannel == ForkRelease.DevChannel;
        string? reply = await FetchLatest(dev);
        if (reply == null || !GodotObject.IsInstanceValid(host)) return;
        string? latest = ForkRelease.TagOf(reply, allowDev: dev);
        if (latest == null || !ForkRelease.ShouldPrompt(latest, ForkRelease.Current, s.LastPromptedUpdate)) return;
        if (ForkUpdate.AssetOf(reply, allowDev: dev) is not { } asset) return;

        void Remember()
        {
            var next = Settings.Current.Clone();
            next.Interface.LastPromptedUpdate = latest;
            Settings.Commit(next);
        }
        var note = Ui.Text("", Ui.TextStyle.Secondary);
        // Top centre, above the logo: the bottom of the screen is the menu list and the footer.
        note.AnchorLeft = note.AnchorRight = 0.5f; note.AnchorTop = note.AnchorBottom = 0;
        note.OffsetLeft = -300; note.OffsetRight = 300; note.OffsetTop = 24; note.OffsetBottom = 56;
        note.HorizontalAlignment = HorizontalAlignment.Center;
        string target = ForkUpdate.TargetFolder(ProgramFolder(), asset.Tag);
        string text = UiLanguage.F("Download {0:0} MB from GitHub and install {1} to:\n{2}\n\nSaves and settings are copied there, then the new version starts. This version is kept. Progress you haven't saved is lost.",
            asset.Size / 1048576.0, asset.Tag, target);
        // What the new release says it brings (the "## 更新重点" part of its notes), above the question.
        if (ForkChangelog.Highlights(reply) is { Length: > 0 } news)
            text = $"{UiLanguage.T("Highlights:")}\n{string.Join('\n', news.Select(n => "• " + n))}\n\n{text}";
        Dialogs.Confirm(host, UiLanguage.F("New version available: {0}.", latest), text,
            UiLanguage.T("Download and install"),
            () =>
            {
                Remember();
                host.AddChild(note);
                _ = DownloadAndInstall(asset, t => { if (GodotObject.IsInstanceValid(note)) note.Text = t; },
                    () => GodotObject.IsInstanceValid(note), host.GetTree());
            },
            cancel: UiLanguage.T("Later"), onCancel: Remember);
    }
}
