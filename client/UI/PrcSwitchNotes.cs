using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// What each of PRC8's code switches does, and whether it does anything here (the user, 12-07: "prc所有選項調整 都寫點簡介吧
/// …到底有沒有效還是默認"). Read from localization/prc_switches.tsv: Switch, Status, English, Chinese. Status is
/// <c>live</c> (PRC's scripts read it), <c>pnp:V[:V30]</c> (fork_prcsw_pnp fixes it under the tabletop rules),
/// <c>engine:speed</c> / <c>engine:materials</c> (the engine decides under the tabletop rules), or <c>dead:convocc</c> /
/// <c>dead:leto</c> / <c>dead:none</c> (nothing here reads it). Unset, every switch is 0.
/// </summary>
public static class PrcSwitchNotes
{
    public readonly record struct Note(string Status, string English, string Chinese)
    {
        public string Text => UiLanguage.IsChinese && Chinese.Length > 0 ? Chinese : English;
        public bool Dead => Status.StartsWith("dead", StringComparison.Ordinal);
        public bool Fixed => Status.StartsWith("pnp", StringComparison.Ordinal) || Status.StartsWith("engine", StringComparison.Ordinal);
    }

    static Dictionary<string, Note>? _all;

    public static IReadOnlyDictionary<string, Note> All => _all ??= Load();

    public static Note? Of(string name) => All.TryGetValue(name.Trim(), out var n) ? n : null;

    static Dictionary<string, Note> Load()
    {
        var map = new Dictionary<string, Note>(StringComparer.OrdinalIgnoreCase);
        var roots = new[] { System.IO.Path.GetDirectoryName(Godot.OS.GetExecutablePath()), Godot.ProjectSettings.GlobalizePath("res://") + "/.." };
        var file = roots.Where(r => !string.IsNullOrEmpty(r)).Select(r => System.IO.Path.Combine(r!, "localization", "prc_switches.tsv")).FirstOrDefault(System.IO.File.Exists);
        if (file == null) return map;
        foreach (var line in System.IO.File.ReadLines(file))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var f = line.Split('\t');
            if (f.Length >= 3) map[f[0]] = new Note(f[1], f[2], f.Length > 3 ? f[3] : "");
        }
        return map;
    }

    /// <summary>A short tag for the list: does it work, is it fixed by the tabletop rules, or does nothing read it.</summary>
    public static string Tag(Note n) => n.Dead ? "No effect" : n.Fixed ? "Tabletop: fixed" : "Works";

    /// <summary>The sentence on the switch's own page saying whether, and when, changing it does anything.</summary>
    public static string Effect(Note n)
    {
        var p = n.Status.Split(':');
        return p[0] switch
        {
            "pnp" => p.Length > 2 && p[2] != p[1]
                ? UiLanguage.F("Under the tabletop rules this is fixed at {0} (3.0 rules: {1}); what you set here counts only under the classic rules.", p[1], p[2])
                : UiLanguage.F("Under the tabletop rules this is fixed at {0}; what you set here counts only under the classic rules.", p[1]),
            "engine" when p.Length > 1 && p[1] == "speed" => UiLanguage.T("Under the tabletop rules the engine works out this speed itself (the Race speed and Armour speed sub-rules), so this reads as off; it counts under the classic rules."),
            "engine" => UiLanguage.T("Under the tabletop rules the material-cost mode chosen at the bazaar decides; this switch counts only when that mode is PRC's."),
            "dead" when p.Length > 1 && p[1] == "convocc" => UiLanguage.T("No effect: this game's character creation replaces PRC's conversation character creator."),
            "dead" when p.Length > 1 && p[1] == "leto" => UiLanguage.T("No effect: it needs the LetoScript program, which this game doesn't run."),
            "dead" => UiLanguage.T("No effect: no PRC script reads it."),
            _ => UiLanguage.T("Works: PRC's scripts read it."),
        };
    }
}
