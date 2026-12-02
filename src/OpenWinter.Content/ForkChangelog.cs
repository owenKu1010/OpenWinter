using System.Text.Json;

namespace OpenWinter.Content;

/// <summary>
/// This fork's changelog, written in changelog_zh.txt and built into the program (no network: GitHub is often out of
/// reach), and the highlights a newer release names in its notes on GitHub.
/// </summary>
public static class ForkChangelog
{
    public sealed record Entry(string Version, string Date, string[] Items);

    /// <summary>The heading in a release's notes under which its highlights stand.</summary>
    const string Heading = "更新重点";

    // The question these go into doesn't scroll, so they must stay short.
    public const int MostHighlights = 6, LongestHighlight = 70;

    static IReadOnlyList<Entry>? _all;

    /// <summary>Every entry written, newest first, those of releases still to come included.</summary>
    public static IReadOnlyList<Entry> All => _all ??= Parse(Text());

    static string Text()
    {
        using var stream = typeof(ForkChangelog).Assembly.GetManifestResourceStream("changelog_zh.txt")!;
        using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>"== version date" starts an entry, "- " lines are its items, anything else is left out; so is an entry without items.</summary>
    public static IReadOnlyList<Entry> Parse(string text)
    {
        var entries = new List<Entry>();
        string? version = null;
        string date = "";
        var items = new List<string>();
        void Close()
        {
            if (version != null && items.Count > 0) entries.Add(new(version, date, items.ToArray()));
            items.Clear();
        }
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("==", StringComparison.Ordinal))
            {
                Close();
                var head = line[2..].Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                version = head.Length > 0 ? head[0] : null;
                date = head.Length > 1 ? head[1] : "";
            }
            else if (line.StartsWith("- ", StringComparison.Ordinal)) items.Add(line[2..].Trim());
        }
        Close();
        return entries;
    }

    /// <summary>The entries of <paramref name="current"/> and the releases before it.</summary>
    public static IEnumerable<Entry> UpTo(IEnumerable<Entry> entries, string current) =>
        entries.Where(e => !ForkRelease.IsNewer(e.Version, current));

    public static Entry? Of(string version) => All.FirstOrDefault(e => e.Version == version);

    /// <summary>
    /// The highlights in a release's GitHub reply: the list items of its notes under "## 更新重点", as plain text, a few
    /// short ones at most; none when the notes have no such part.
    /// </summary>
    public static string[] Highlights(string releaseJson)
    {
        string body;
        try
        {
            using var doc = JsonDocument.Parse(releaseJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("body", out var b)
                || b.ValueKind != JsonValueKind.String) return [];
            body = b.GetString()!;
        }
        catch (JsonException) { return []; }
        var found = new List<string>();
        bool inside = false;
        foreach (var raw in body.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('#')) inside = line.TrimStart('#').Trim() == Heading;
            else if (inside && (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal)))
            {
                var item = line[2..].Replace("**", "").Replace("`", "").Trim();
                if (item.Length > LongestHighlight) item = item[..LongestHighlight] + "…";
                if (item.Length > 0) found.Add(item);
                if (found.Count == MostHighlights) break;
            }
        }
        return found.ToArray();
    }
}
