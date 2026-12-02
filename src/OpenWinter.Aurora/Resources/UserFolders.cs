using System.Collections.Concurrent;
using System.Text;

namespace OpenWinter.Aurora.Resources;

/// <summary>
/// 玩家用 nwn.ini 的 [Alias] 把用户数据文件夹（模组、hak 等）搬到别处时的位置，和原版读同一份文件。
/// 只读，从不改它；写的不是绝对路径、或那个文件夹不存在时不采用。
/// </summary>
static class UserFolders
{
    static readonly ConcurrentDictionary<string, (DateTime Stamp, Dictionary<string, string> Aliases)> Cache = new(StringComparer.OrdinalIgnoreCase);

    // 路径有中文时，nwn.ini 可能是 UTF-8，也可能是系统代码页；哪种读出来的文件夹真的存在就用哪种。
    static readonly Lazy<Encoding[]> Encodings = new(() =>
    [
        new UTF8Encoding(false, throwOnInvalidBytes: true),
        .. new[] { 936, 950, 1252 }.Select(cp => CodePagesEncodingProvider.Instance.GetEncoding(cp, EncoderFallback.ReplacementFallback, DecoderFallback.ExceptionFallback)!),
    ]);

    /// <summary>别名指到的文件夹；没写或不能用时是 null。</summary>
    public static string? Alias(string userRoot, string name)
    {
        if (userRoot.Length == 0) return null;
        try
        {
            var ini = new FileInfo(Path.Combine(userRoot, "nwn.ini"));
            if (!ini.Exists) return null;
            if (!Cache.TryGetValue(ini.FullName, out var known) || known.Stamp != ini.LastWriteTimeUtc)
                Cache[ini.FullName] = known = (ini.LastWriteTimeUtc, Read(File.ReadAllBytes(ini.FullName)));
            if (known.Aliases.TryGetValue(name, out var path)) return Directory.Exists(path) ? path : null;
            if (!known.Aliases.TryGetValue("HD0", out var root)) return null;
            var under = Path.Combine(root, name.ToLowerInvariant());
            return Directory.Exists(under) ? under : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    static Dictionary<string, string> Read(byte[] bytes)
    {
        var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool inAlias = false;
        foreach (var line in Lines(bytes))
        {
            var ascii = Encoding.Latin1.GetString(line).Trim();
            if (ascii.StartsWith('['))
            {
                inAlias = ascii.Equals("[Alias]", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            int eq = Array.IndexOf(line, (byte)'=');
            if (!inAlias || eq <= 0) continue;
            if (Folder(line[(eq + 1)..]) is { } folder) aliases.TryAdd(Encoding.Latin1.GetString(line[..eq]).Trim(), folder);
        }
        return aliases;
    }

    static IEnumerable<byte[]> Lines(byte[] bytes)
    {
        int start = bytes is [0xEF, 0xBB, 0xBF, ..] ? 3 : 0;
        for (int i = start; i <= bytes.Length; i++)
            if (i == bytes.Length || bytes[i] is (byte)'\n' or (byte)'\r')
            {
                if (i > start) yield return bytes[start..i];
                start = i + 1;
            }
    }

    static string? Folder(byte[] value)
    {
        foreach (var encoding in Encodings.Value)
        {
            string path;
            try { path = encoding.GetString(value).Trim().Trim('"'); }
            catch (DecoderFallbackException) { continue; }
            if (Path.IsPathFullyQualified(path) && Directory.Exists(path)) return Path.TrimEndingDirectorySeparator(path);
        }
        return null;
    }
}
