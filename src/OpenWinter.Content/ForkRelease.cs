using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenWinter.Content;

/// <summary>Which release of this fork is running, and how it compares with the latest one on GitHub.</summary>
public static class ForkRelease
{
    /// <summary>This build's release tag. Bump it in the commit that gets tagged.</summary>
    public const string Current = "v0.2.0-zh.16-dev.1";

    public const string LatestApi = "https://api.github.com/repos/owenKu1010/OpenWinter/releases/latest";

    /// <summary>Fixed on purpose: the page opened never comes from the reply.</summary>
    public const string DownloadPage = "https://github.com/owenKu1010/OpenWinter/releases/latest";

    /// <summary>The list that includes pre-releases (the latest-release address leaves them out): the dev channel reads it.</summary>
    public const string ReleasesApi = "https://api.github.com/repos/owenKu1010/OpenWinter/releases?per_page=15";

    /// <summary>The settings value of the dev channel; the stable channel is "".</summary>
    public const string DevChannel = "dev";

    static readonly Regex Shape = new(@"^v\d{1,6}\.\d{1,6}\.\d{1,6}-zh\.\d{1,6}(\.\d{1,6})?$", RegexOptions.CultureInvariant);
    // A dev build is a pre-release of the next version: v0.2.0-zh.5-dev.3.
    static readonly Regex DevShape = new(@"^v\d{1,6}\.\d{1,6}\.\d{1,6}-zh\.\d{1,6}(\.\d{1,6})?(-dev\.\d{1,6})?$", RegexOptions.CultureInvariant);

    /// <summary>The codes that switch the update check to the dev channel (the maintainers' main update line).</summary>
    public static bool IsDevCode(string? code) =>
        code?.Trim() is { Length: > 0 } c && (c.Equals("whiteku", StringComparison.OrdinalIgnoreCase) || c == "白古");

    /// <summary>The release tag in GitHub's reply, or null if the reply isn't one of this fork's releases.</summary>
    public static string? TagOf(string json, bool allowDev = false)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("tag_name", out var tag) && tag.ValueKind == JsonValueKind.String
                && tag.GetString() is { } s && (allowDev ? DevShape : Shape).IsMatch(s) ? s : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// The newest release of this fork in GitHub's list, as its own JSON text (so <see cref="TagOf"/> and
    /// <see cref="ForkUpdate.AssetOf"/> read it as they read a single reply). Drafts are skipped; dev builds count only
    /// when <paramref name="includeDev"/>, and a finished release beats the dev builds of the same version.
    /// </summary>
    public static string? PickLatest(string listJson, bool includeDev)
    {
        try
        {
            using var doc = JsonDocument.Parse(listJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
            string? best = null, bestTag = null;
            foreach (var release in doc.RootElement.EnumerateArray())
            {
                if (release.ValueKind != JsonValueKind.Object) continue;
                if (release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) continue;
                var text = release.GetRawText();
                if (TagOf(text, includeDev) is not { } tag) continue;
                if (bestTag == null || IsNewer(tag, bestTag)) { best = text; bestTag = tag; }
            }
            return best;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// Compares the numbers in two tags in order, so zh.10 is newer than zh.9. A dev or test build ("-dev.3",
    /// "-test2") comes before the finished release of the same version: zh.5-dev.9 is older than zh.5, newer than zh.4.
    /// </summary>
    /// <summary>Whether the start-up prompt should offer <paramref name="latest"/>: newer than this build and not already asked about.</summary>
    public static bool ShouldPrompt(string latest, string current, string? lastPrompted) =>
        IsNewer(latest, current) && !string.Equals(latest, lastPrompted, StringComparison.Ordinal);

    public static bool IsNewer(string tag, string than)
    {
        static int[] Numbers(string s)
        {
            var main = Regex.Match(s, @"^v?\d+\.\d+\.\d+-zh\.\d+(\.\d+)?").Value;
            var numbers = Regex.Matches(main.Length > 0 ? main : s, @"\d+").Select(m => int.Parse(m.Value)).ToList();
            // zh.14 is zh.14.0: a point release (zh.14.1) comes after it and before zh.15.
            if (main.Length > 0 && numbers.Count == 4) numbers.Add(0);
            // The pre-release number; a finished release ranks above any of them.
            var pre = Regex.Match(s, @"-(?:dev\.|test)(\d+)$");
            if (main.Length > 0) numbers.Add(pre.Success ? int.Parse(pre.Groups[1].Value) : int.MaxValue);
            return numbers.ToArray();
        }
        var (a, b) = (Numbers(tag), Numbers(than));
        for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
            if (a[i] != b[i]) return a[i] > b[i];
        return a.Length > b.Length;
    }
}
