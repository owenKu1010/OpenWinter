using System.Text;

namespace OpenWinter.Client.UI.Kit;

/// <summary>
/// NWN's inline colour tokens: <c>&lt;cRGB&gt;text&lt;/c&gt;</c>, where R, G and B are single raw bytes
/// (strings arrive decoded as Windows-1252, so each byte is one character). Turned into
/// RichTextLabel BBCode for display, or stripped for plain labels.
/// </summary>
public static class NwnText
{
    /// <summary>The raw byte a Windows-1252-decoded character came from.</summary>
    static int ByteOf(char c)
    {
        if (c <= 0xFF) return c;
        var bytes = OpenWinter.Aurora.Text.Windows1252.GetBytes(new[] { c });
        return bytes.Length == 1 ? bytes[0] : 0xFF;
    }

    static bool IsToken(string s, int i) => i + 5 < s.Length && s[i] == '<' && (s[i + 1] == 'c' || s[i + 1] == 'C') && s[i + 5] == '>';

    /// <summary>
    /// The kind lines of a description ("(基础职业)", "（进阶职业）", "(起始包)", "(模版职业)", "(Prestige Class)"): a short
    /// bracketed line alone, among the first lines (the class step puts hit die and skills above it), whose words end in
    /// 职业, 包 or Class. Returns them and the text without them: the description shows them as tags (the user, 12-04:
    /// the brackets are ugly).
    /// </summary>
    public static (List<string> Tags, string Body) LeadingTags(string text)
    {
        var tags = new List<string>();
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        for (int i = 0; i < Math.Min(lines.Count, 12); i++)
        {
            string line = lines[i].Trim();
            if (line.Length < 4 || line.Length > 24 || line[0] is not ('(' or '（') || line[^1] is not (')' or '）')) continue;
            string word = line[1..^1].Trim();
            if (word.IndexOfAny(['(', ')', '（', '）']) >= 0 || !(word.EndsWith("职业") || word.EndsWith("職業") || word.EndsWith("包") || word.EndsWith("Class", StringComparison.OrdinalIgnoreCase))) continue;
            tags.Add(word);
            lines.RemoveAt(i);
            if (i < lines.Count && lines[i].Trim().Length == 0 && (i == 0 || lines[i - 1].Trim().Length == 0)) lines.RemoveAt(i);
            i--;
        }
        return tags.Count == 0 ? (tags, text) : (tags, string.Join("\n", lines).Trim('\n'));
    }

    /// <summary>Plain text with colour tokens removed.</summary>
    public static string Strip(string s)
    {
        if (s.IndexOf('<') < 0) return s;
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            if (IsToken(s, i)) { i += 5; continue; }
            if (string.CompareOrdinal(s, i, "</c>", 0, 4) == 0 || string.CompareOrdinal(s, i, "</C>", 0, 4) == 0) { i += 3; continue; }
            sb.Append(s[i]);
        }
        return sb.ToString();
    }

    /// <summary>BBCode with colour tokens as [color] tags; '[' escaped. <paramref name="baseColor"/> wraps the whole string.</summary>
    public static string ToBbcode(string s, string? baseColor = null)
    {
        var sb = new StringBuilder(s.Length + 32);
        if (baseColor != null) sb.Append("[color=").Append(baseColor).Append(']');
        int open = 0;
        for (int i = 0; i < s.Length; i++)
        {
            if (IsToken(s, i))
            {
                sb.Append($"[color=#{ByteOf(s[i + 2]):x2}{ByteOf(s[i + 3]):x2}{ByteOf(s[i + 4]):x2}]");
                open++;
                i += 5;
                continue;
            }
            if (string.CompareOrdinal(s, i, "</c>", 0, 4) == 0 || string.CompareOrdinal(s, i, "</C>", 0, 4) == 0)
            {
                if (open > 0) { sb.Append("[/color]"); open--; }
                i += 3;
                continue;
            }
            if (s[i] == '[') sb.Append("[lb]");
            else sb.Append(s[i]);
        }
        while (open-- > 0) sb.Append("[/color]");
        if (baseColor != null) sb.Append("[/color]");
        return sb.ToString();
    }
}
