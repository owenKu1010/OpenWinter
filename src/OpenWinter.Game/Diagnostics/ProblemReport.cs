using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenWinter.Game.Diagnostics;

/// <summary>
/// The player's problem report: one zip with the recent logs, the settings and what is installed, for a bug report.
/// Folder paths, the Windows user and computer names and e-mail addresses are masked before anything is written;
/// the player key is never taken. Nothing is sent: the player decides what to do with the file.
/// Developers read the zip with tools/logcheck/logcheck.py.
/// </summary>
public static class ProblemReport
{
    /// <param name="LogFolder">Godot's user logs folder (user://logs).</param>
    /// <param name="Facts">Version, system, graphics card and the like, written to info.txt in this order.</param>
    /// <param name="Masks">Folders to mask, with the name to show instead (e.g. the game folder as &lt;游戏文件夹&gt;).</param>
    public sealed record Input(
        string? LogFolder,
        string? PerfLog,
        string? SettingsFile,
        string? UserFolder,
        string? GameFolder,
        IReadOnlyList<KeyValuePair<string, string>> Facts,
        IReadOnlyList<KeyValuePair<string, string>> Masks);

    public const int Logs = 5;
    public const int PerfLines = 3000;

    /// <summary>Writes the zip and returns the names of the files in it.</summary>
    public static List<string> Build(Input input, string zipPath)
    {
        var mask = Masker(input);
        var entries = new List<(string Name, string Text)>();
        entries.Add(("info.txt", mask(Info(input))));
        if (input.LogFolder is { } folder && Directory.Exists(folder))
            foreach (var log in new DirectoryInfo(folder).GetFiles("*.log").OrderByDescending(f => f.LastWriteTimeUtc).Take(Logs))
                entries.Add(("logs/" + log.Name, mask(ReadShared(log.FullName))));
        if (input.PerfLog is { } perf && File.Exists(perf))
        {
            var rows = ReadShared(perf).Split('\n');
            entries.Add(("perf.log", mask(string.Join('\n', rows.Skip(Math.Max(0, rows.Length - PerfLines))))));
        }
        if (input.SettingsFile is { } settings && File.Exists(settings))
            entries.Add(("settings.json", mask(ReadShared(settings))));
        entries.Add(("说明.txt", Readme));

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(zipPath))!);
        string temp = zipPath + ".part";
        using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            foreach (var (name, text) in entries)
            {
                using var w = new StreamWriter(zip.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
                w.Write(text);
            }
        File.Move(temp, zipPath, overwrite: true);
        return entries.Select(e => e.Name).ToList();
    }

    const string Readme = """
        OpenWinter 问题回报包

        里面是：最近几次的游戏记录（logs/）、性能记录（perf.log 的最后一段）、设置（settings.json）、
        版本和电脑配置、装了哪些 hak / tlk（info.txt，只有文件名）。
        文件夹路径、Windows 用户名、电脑名、邮箱已经换成 <…> 的样子；不含存档、模组和玩家密钥。
        游戏没有把它发给任何人。要不要发、发给谁，你自己决定。
        """;

    /// <summary>A file the game may still be writing.</summary>
    static string ReadShared(string path)
    {
        using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var r = new StreamReader(s, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return r.ReadToEnd();
    }

    static string Info(Input input)
    {
        var sb = new StringBuilder();
        foreach (var (k, v) in input.Facts) sb.Append(k).Append(": ").Append(v).Append('\n');
        sb.Append('\n');
        if (input.UserFolder is { } user && Directory.Exists(user))
        {
            Names(sb, "用户文件夹 hak", Path.Combine(user, "hak"), "*.hak");
            Names(sb, "用户文件夹 tlk", Path.Combine(user, "tlk"), "*.tlk");
            Names(sb, "用户文件夹 erf", Path.Combine(user, "erf"), "*.erf");
            var modules = Path.Combine(user, "modules");
            sb.Append("modules 里的模组: ").Append(Directory.Exists(modules) ? Directory.EnumerateFiles(modules, "*.mod", SearchOption.AllDirectories).Count() : 0).Append('\n');
        }
        else sb.Append("用户文件夹: 没有找到\n");
        if (input.GameFolder is { } game && Directory.Exists(game))
        {
            sb.Append("游戏文件夹: 找到了").Append(File.Exists(Path.Combine(game, "data", "nwn_base.key")) ? "" : "（但没有 data/nwn_base.key）").Append('\n');
            Names(sb, "游戏文件夹 hak", Path.Combine(game, "data", "hk"), "*.hak");
        }
        else sb.Append("游戏文件夹: 没有找到\n");
        return sb.ToString();
    }

    static void Names(StringBuilder sb, string title, string folder, string pattern)
    {
        var names = Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, pattern, SearchOption.AllDirectories).Select(Path.GetFileNameWithoutExtension).Order(StringComparer.OrdinalIgnoreCase).ToList()
            : [];
        sb.Append(title).Append(" (").Append(names.Count).Append("): ").Append(string.Join(", ", names)).Append('\n');
    }

    static readonly Regex Email = new(@"[\w.+-]+@[\w-]+(\.[\w-]+)+", RegexOptions.Compiled);

    /// <summary>Masks the given folders (longest first, either slash, any case), then the home folder, user and computer names and e-mail addresses.</summary>
    public static Func<string, string> Masker(Input input)
    {
        var pairs = new List<(string Path, string Name)>();
        foreach (var (path, name) in input.Masks) Add(path, name);
        Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "<用户目录>");
        void Add(string? path, string name)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            string full = path.TrimEnd('\\', '/');
            if (full.Length < 4) return;   // never a bare drive
            pairs.Add((full.Replace('/', '\\'), name));
            pairs.Add((full.Replace('\\', '/'), name));
            pairs.Add((full.Replace("\\", "\\\\"), name));   // as written inside JSON
        }
        var paths = pairs.DistinctBy(p => p.Path, StringComparer.OrdinalIgnoreCase).OrderByDescending(p => p.Path.Length).ToList();
        var words = new[] { (Environment.UserName, "<用户名>"), (Environment.MachineName, "<电脑名>") }
            .Where(w => w.Item1.Length >= 3).ToList();
        return text =>
        {
            foreach (var (path, name) in paths)
                text = Regex.Replace(text, Regex.Escape(path), name.Replace("$", "$$"), RegexOptions.IgnoreCase);
            text = Email.Replace(text, "<邮箱>");
            foreach (var (word, name) in words)
                // Case kept: a user named like a common word ("user") must not blank that word all over the logs.
                text = Regex.Replace(text, @"(?<![\w])" + Regex.Escape(word) + @"(?![\w])", name);
            return text;
        };
    }
}
