namespace OpenWinter.Game.Rules;

/// <summary>What a PRC8 module switch is in this game.</summary>
public enum PrcSwitchUse
{
    /// <summary>A PRC script that still runs reads it: changing it changes the game. Shown in the options.</summary>
    Live,
    /// <summary>Only for finding faults (PRC's debug messages). Shown in the options, under debugging.</summary>
    Debug,
    /// <summary>A native system does that part of the game now; the PRC script that read it doesn't decide any more. Not shown.</summary>
    Replaced,
    /// <summary>For persistent-world servers, databases, or a builder's areas and creatures; nothing for one game. Not shown.</summary>
    Server,
    /// <summary>A value PRC's scripts keep for themselves (overrides, markers, table ends), not a setting. Not shown.</summary>
    Internal,
    /// <summary>No PRC8 script reads it any more (or PRC8 retired what did). Not shown.</summary>
    Defunct,
}

/// <summary>One PRC8 module switch (prc_inc_switch.nss): its name, where it is shown, its value range and its text (English; cn.tsv translates).</summary>
/// <param name="Values">For a switch with named values: value and English name of each; null for an on/off or a plain number.</param>
/// <param name="Unit">How a number reads: "x100" and "x1000" (a multiplier, the value divided by 100 or 1000), "%", "s", "min", "h", or "".</param>
/// <param name="ZeroIs">What 0 means where it is not a number (PRC reads an unset switch as 0: "Default (×1)", "Off"); "" for a plain 0.</param>
/// <param name="Marks">Other values that mean something of their own (-1 = none, no wait), with their English names.</param>
/// <param name="Book">The value the tabletop rules give it (fork_prcsw_pnp.2da), or null.</param>
public sealed record PrcSwitchInfo(string Name, string Group, PrcSwitchUse Use, int Default, int Min, int Max,
    string Title, string Text, (int Value, string Name)[]? Values = null, string Why = "", string Unit = "", string ZeroIs = "",
    (int Value, string Name)[]? Marks = null, int? Book = null)
{
    /// <summary>An on/off switch: 0 or 1.</summary>
    public bool IsToggle => Values == null && Min == 0 && Max == 1;
    public bool Shown => Use is PrcSwitchUse.Live or PrcSwitchUse.Debug;

    /// <summary>The value the game plays when the host hasn't chosen one: the book's under the tabletop rules, else the default.</summary>
    public int Start(bool tabletop) => tabletop && Book is { } b ? b : Default;

    /// <summary>A number as it reads (English: the caller translates the words): 150 with "x100" is "×1.5", 0 with <see cref="ZeroIs"/> is that.</summary>
    public string Show(int value)
    {
        if (value == 0 && ZeroIs != "") return ZeroIs;
        if (Marks?.FirstOrDefault(m => m.Value == value) is { Name: { } mark }) return mark;
        return Unit switch
        {
            "x100" => "×" + (value / 100.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture),
            "x1000" => "×" + (value / 1000.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
            "%" => value + "%",
            "s" => value + " s",
            "min" => value + " min",
            "h" => value + " h",
            _ => value.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
    }
}

/// <summary>
/// Every PRC8 module switch with what it is here (F8, 2026-12-06; the user: "prc原本的所有開關移植成我們原生的吧 確認都有效").
/// The list is made from prc_inc_switch.nss and the PRC8 scripts that read each switch (專案資料/prc_switches/); the options
/// page shows the <see cref="PrcSwitchInfo.Shown"/> ones, and <see cref="World.PrcSwitchChoices"/> writes what the host chose.
/// </summary>
public static partial class PrcSwitchCatalog
{
    /// <summary>The order groups are shown in.</summary>
    public static readonly string[] Groups =
    [
        // the first eight are the PnP sub-rules page's own headings: there the switches follow that heading's sub-rules
        "Characters and growth", "Combat", "Magic", "Movement", "Senses and surroundings", "Survival and time", "Planes", "Item creation",
        "Epic spells", "Psionics", "Truenaming", "Binding", "Shifter", "Dying and death", "Summons and companions", "Experience", "Poison",
        "Display and convenience", "Debugging",
    ];

    static Dictionary<string, PrcSwitchInfo>? _byName;

    public static IReadOnlyList<PrcSwitchInfo> All => Entries;

    public static PrcSwitchInfo? Find(string name)
    {
        _byName ??= Entries.GroupBy(e => e.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        return _byName.GetValueOrDefault(name);
    }

    /// <summary>The epic spell switches PRC's module load sets (inc_switch_setup DoEpicSpellDefaults) unless <see cref="EpicIgnoreDefaults"/> is on.</summary>
    public static readonly IReadOnlyDictionary<string, int> EpicDefaults = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["PRC_EPIC_XP_COSTS"] = 1, ["PRC_EPIC_BACKLASH_DAMAGE"] = 1, ["PRC_EPIC_FOCI_ADJUST_DC"] = 1, ["PRC_EPIC_GOLD_MULTIPLIER"] = 9000,
        ["PRC_EPIC_XP_FRACTION"] = 25, ["PRC_EPIC_FAILURE_FRACTION_GOLD"] = 2, ["PRC_EPIC_BOOK_DESTRUCTION"] = 50,
    };
    public const string EpicIgnoreDefaults = "PRC_EPIC_INGORE_DEFAULTS";   // PRC8's own spelling

    /// <summary>"NAME=value;NAME=value" (the settings file's form) as a map; names not in the list and values out of range are dropped,
    /// and so is a default value, unless the tabletop rules give the switch another one (then it is a choice against the book).</summary>
    public static Dictionary<string, int> Parse(string? text)
    {
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var part in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0 || !int.TryParse(part[(eq + 1)..], out int v)) continue;
            string name = part[..eq].Trim();
            if (Find(name) is { } e && e.Shown && v >= e.Min && v <= e.Max && (v != e.Default || e.Book is { } b && b != v)) map[name] = v;
        }
        return map;
    }

    public static string Format(IReadOnlyDictionary<string, int> map) =>
        string.Join(";", map.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value));
}
