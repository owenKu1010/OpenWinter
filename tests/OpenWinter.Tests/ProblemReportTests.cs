using System.IO.Compression;
using OpenWinter.Game.Diagnostics;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The player's problem report zip: what goes in, what is masked, what never goes in.</summary>
public sealed class ProblemReportTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "ow-report-" + Guid.NewGuid().ToString("N"));

    public ProblemReportTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    string Write(string relative, string text, DateTime? when = null)
    {
        string path = Path.Combine(_dir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        if (when is { } w) File.SetLastWriteTimeUtc(path, w);
        return path;
    }

    static Dictionary<string, string> Read(string zip)
    {
        using var z = ZipFile.OpenRead(zip);
        return z.Entries.ToDictionary(e => e.FullName, e => new StreamReader(e.Open()).ReadToEnd());
    }

    ProblemReport.Input Input(string user, string game) => new(
        Path.Combine(_dir, "logs"), Path.Combine(_dir, "perf.log"), Path.Combine(_dir, "settings.json"), user, game,
        [new("版本", "zh.7"), new("显卡", "Test GPU")],
        [new(user, "<用户文件夹>"), new(game, "<游戏文件夹>")]);

    [Fact]
    public void TakesTheNewestLogsAndMasksFoldersAndMail()
    {
        string user = Path.Combine(_dir, "Docs", "Neverwinter Nights"), game = Path.Combine(_dir, "Steam", "nwn");
        Write("Docs/Neverwinter Nights/hak/prc8_2das.hak", "");
        Write("Docs/Neverwinter Nights/hak/cep3_core0.hak", "");
        Write("Docs/Neverwinter Nights/modules/a.mod", "");
        Write("Steam/nwn/data/nwn_base.key", "");
        Write("player_key.txt", "SECRET-KEY");
        for (int i = 0; i < ProblemReport.Logs + 2; i++)
            Write($"logs/godot{i}.log", $"run {i}: loaded {user.Replace('\\', '/')}\\modules and {game}\nmail me@example.com\n", DateTime.UtcNow.AddMinutes(i));
        Write("perf.log", string.Join('\n', Enumerable.Range(0, ProblemReport.PerfLines + 50).Select(i => $"10:00:00.000 [tick] {i} ms")));
        Write("settings.json", $"{{\"gameRoot\": \"{game.Replace("\\", "\\\\")}\"}}");

        string zip = Path.Combine(_dir, "out", "report.zip");
        var names = ProblemReport.Build(Input(user, game), zip);
        var files = Read(zip);

        Assert.Equal(names.Order(), files.Keys.Order());
        Assert.Equal(ProblemReport.Logs, files.Keys.Count(k => k.StartsWith("logs/")));
        Assert.DoesNotContain("logs/godot0.log", files.Keys);          // the oldest ones are left out
        Assert.Contains("logs/godot6.log", files.Keys);
        string all = string.Join("\n", files.Values);
        Assert.DoesNotContain(_dir, all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(_dir.Replace('\\', '/'), all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("me@example.com", all);
        Assert.DoesNotContain("SECRET-KEY", all);
        Assert.Contains("<用户文件夹>", files["logs/godot6.log"]);
        Assert.Contains("<游戏文件夹>", files["settings.json"]);
        Assert.Contains("<邮箱>", files["logs/godot6.log"]);
        Assert.Contains("版本: zh.7", files["info.txt"]);
        Assert.Contains("用户文件夹 hak (2): cep3_core0, prc8_2das", files["info.txt"]);
        Assert.Contains("modules 里的模组: 1", files["info.txt"]);
        Assert.Contains("游戏文件夹: 找到了\n", files["info.txt"]);
        var perf = files["perf.log"].Split('\n');
        Assert.Equal(ProblemReport.PerfLines, perf.Length);
        Assert.EndsWith($"{ProblemReport.PerfLines + 49} ms", perf[^1]);
        Assert.False(File.Exists(zip + ".part"));
    }

    [Fact]
    public void WorksWithNothingThere()
    {
        string zip = Path.Combine(_dir, "empty.zip");
        var names = ProblemReport.Build(Input(Path.Combine(_dir, "none"), Path.Combine(_dir, "none2")), zip);
        Assert.Equal(["info.txt", "说明.txt"], names);
        Assert.Contains("用户文件夹: 没有找到", Read(zip)["info.txt"]);
    }

    [Fact]
    public void ALogTheGameIsStillWritingCanBeRead()
    {
        string log = Write("logs/godot.log", "still running\n");
        using var open = new FileStream(log, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        string zip = Path.Combine(_dir, "busy.zip");
        ProblemReport.Build(Input(_dir, _dir), zip);
        Assert.Contains("still running", Read(zip)["logs/godot.log"]);
    }
}
