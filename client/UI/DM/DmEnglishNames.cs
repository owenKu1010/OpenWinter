using System.Collections.Concurrent;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Client.Views;

namespace OpenWinter.Client.UI.DM;

/// <summary>
/// 藍圖的英文名稱，給創造者的搜尋用：調色盤名稱是目前語言（中文）的 TLK 字串，城主打 "goblin"、"chest"
/// 這類英文關鍵字原本搜不到。英文取自遊戲安裝的 lang/en/data/dialog.tlk；若那份已被中文化（裡面是中文），
/// 改讀同資料夾最新的 dialog.tlk.bak*。找不到英文表就只比對藍圖自帶的英文字串。
/// </summary>
static class DmEnglishNames
{
    static TalkTable? _english;
    static bool _loaded;
    static readonly ConcurrentDictionary<string, string> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>查詢字串裡有英文字母才值得比對英文名稱。</summary>
    public static bool Wanted(string query) => query.Any(ch => ch is >= 'a' and <= 'z' or >= 'A' and <= 'Z');

    public static bool Matches(ClientContent content, string kind, string resref, string query) =>
        Name(content, kind, resref).Contains(query, StringComparison.OrdinalIgnoreCase);

    public static string Name(ClientContent content, string kind, string resref) =>
        Cache.GetOrAdd(kind + "|" + resref, _ => Read(content, kind, resref));

    static string Read(ClientContent content, string kind, string resref)
    {
        try
        {
            (ushort type, string[] fields) = kind switch
            {
                "creature" => (ResType.Utc, new[] { "FirstName", "LastName" }),
                "item" => (ResType.Uti, new[] { "LocalizedName" }),
                "placeable" => (ResType.Utp, new[] { "LocName" }),
                "door" => (ResType.Utd, new[] { "LocName" }),
                "trigger" => (ResType.Utt, new[] { "LocalizedName" }),
                "encounter" => (ResType.Ute, new[] { "LocalizedName" }),
                "store" => (ResType.Utm, new[] { "LocName" }),
                "waypoint" => (ResType.Utw, new[] { "LocalizedName" }),
                "sound" => (ResType.Uts, new[] { "LocName" }),
                _ => ((ushort)0, Array.Empty<string>()),
            };
            if (fields.Length == 0 || content.Resources.ReadGff(resref, type) is not { } gff) return "";
            var english = English(content);
            var parts = fields.Select(f => gff.GetLocString(f))
                .Select(l => l.Strings.TryGetValue(0, out var own) && own.Length > 0 ? own
                    : l.StrRef >= 0 && english != null ? english.Get((uint)l.StrRef) : "")
                .Where(s => s.Length > 0);
            return string.Join(" ", parts);
        }
        catch (Exception)
        {
            return "";
        }
    }

    static TalkTable? English(ClientContent content)
    {
        if (_loaded) return _english;
        _loaded = true;
        try
        {
            var folder = Path.Combine(content.Resources.Paths.GameRoot, "lang", "en", "data");
            if (!Directory.Exists(folder)) return null;
            var candidates = new[] { Path.Combine(folder, "dialog.tlk") }
                .Concat(Directory.GetFiles(folder, "dialog.tlk.bak*").OrderByDescending(File.GetLastWriteTimeUtc));
            foreach (var file in candidates)
            {
                if (!File.Exists(file)) continue;
                var table = new TalkTable(File.ReadAllBytes(file), null);
                // strref 5 是 "Clerics"：讀出來是英文才算英文表。
                string probe = table.Get(5);
                if (probe.Length > 0 && probe.All(ch => ch < 0x2E80)) return _english = table;
            }
        }
        catch (Exception e)
        {
            Godot.GD.PushWarning("[dm] english tlk: " + e.Message);
        }
        return null;
    }
}
