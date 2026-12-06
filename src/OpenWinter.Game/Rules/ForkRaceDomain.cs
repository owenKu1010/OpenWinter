namespace OpenWinter.Game.Rules;

/// <summary>
/// A race's hold on a cleric's domains (fork_race_domain.2da: Race, Must, Only). Must is a domain one of the
/// two picks has to be (an air genasi takes Air); Only lists, with ';' between, the domains both picks have to
/// come from. A race may have several rows. Tabletop rules only, and only when the domains are picked. A character
/// with a race laid over it counts as both (Races of the Dragon p.10; B2, 2026-12-02): the picks may answer either.
/// </summary>
public static class ForkRaceDomain
{
    public const string Table = "fork_race_domain";

    /// <summary>
    /// A deity's domains (fork_deitydomain.2da: Deity, Domain; request 96): the name as it is on the character, with
    /// '|' between aliases, and one domain a row. A deity the table lists grants only those: both picks have to be
    /// among them, and a domain the race must take has to be one of them too. A deity it doesn't list (or none) holds
    /// nothing back. Tabletop rules only.
    /// </summary>
    public const string DeityTable = "fork_deitydomain";

    /// <summary>The domains the deity grants (empty = the table says nothing, any domain).</summary>
    public static List<int> OfDeity(World w, string deity)
    {
        var list = new List<int>();
        deity = deity.Trim();
        if (deity.Length == 0 || !ForkRaceGaps.Tabletop(w)) return list;
        var t = w.Resources.TwoDA(DeityTable);
        for (int r = 0; r < t.RowCount; r++)
        {
            if (!t.Get(r, "Deity").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Any(n => string.Equals(n, deity, StringComparison.OrdinalIgnoreCase))) continue;
            if (t.GetInt(r, "Domain", -1) is >= 0 and var d && !list.Contains(d)) list.Add(d);
        }
        return list;
    }

    /// <summary>Every deity the table lists, with its domains (for the character screens).</summary>
    public static Dictionary<string, List<int>> AllDeities(World w)
    {
        var map = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        if (!ForkRaceGaps.Tabletop(w)) return map;
        var t = w.Resources.TwoDA(DeityTable);
        for (int r = 0; r < t.RowCount; r++)
        {
            int d = t.GetInt(r, "Domain", -1);
            if (d < 0) continue;
            foreach (var n in t.Get(r, "Deity").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!map.TryGetValue(n, out var l)) map[n] = l = new List<int>();
                if (!l.Contains(d)) l.Add(d);
            }
        }
        return map;
    }

    /// <summary>The domains one of the picks has to be, and the domains every pick has to be among (empty = any).</summary>
    public static (List<int> Must, List<int> Only) For(World w, int race)
    {
        var must = new List<int>();
        var only = new List<int>();
        if (!ForkRaceGaps.Tabletop(w)) return (must, only);
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.Get(r, "Race").Length == 0 || t.GetInt(r, "Race", -1) != race) continue;
            if (t.GetInt(r, "Must", -1) is >= 0 and var m && !must.Contains(m)) must.Add(m);
            foreach (var part in t.Get(r, "Only").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (int.TryParse(part, out int d) && !only.Contains(d)) only.Add(d);
        }
        return (must, only);
    }

    /// <summary>What is wrong with the two picks for the race, or null.</summary>
    public static string? Error(World w, int race, int d1, int d2)
    {
        var (must, only) = For(w, race);
        if (must.Any(m => m != d1 && m != d2)) return "Your race must take its own domain.";
        if (only.Count > 0 && (!only.Contains(d1) || !only.Contains(d2))) return "Your race cannot take that domain.";
        return null;
    }

    /// <summary>What is wrong with the creature's two picks, or null: its race's rows, or those of the race laid over it.</summary>
    public static string? Error(World w, Objects.Creature c, int d1, int d2) =>
        Error(w, c.Race, d1, d2) is { } wrong && !(ForkRaceOverlay.Of(c) is >= 0 and var over && Error(w, over, d1, d2) == null) ? wrong : DeityError(w, c, d1, d2);

    /// <summary>What is wrong with the picks for the creature's deity, or null.</summary>
    static string? DeityError(World w, Objects.Creature c, int d1, int d2)
    {
        var granted = OfDeity(w, c.Deity);
        if (granted.Count == 0) return null;
        if (!granted.Contains(d1) || !granted.Contains(d2)) return "Your deity does not grant that domain.";
        if (For(w, c.Race).Must.Any(m => !granted.Contains(m))) return "Your deity does not grant the domain your race must take.";
        return null;
    }

    /// <summary>
    /// The two domains a package fills in: its own (<paramref name="d1"/>, <paramref name="d2"/>) for a race with no say,
    /// else the race's first, then what the player chose, then the package's, then any the race allows.
    /// </summary>
    public static (int, int) Pick(World w, int race, IReadOnlyList<int> valid, int d1, int d2, int chosen1 = -1, int chosen2 = -1, string deity = "")
    {
        var (must, only) = For(w, race);
        var granted = OfDeity(w, deity);
        if (granted.Count > 0) valid = valid.Where(granted.Contains).ToList();
        if (must.Count == 0 && only.Count == 0 && granted.Count == 0) return (d1, d2);
        var pool = (only.Count > 0 ? valid.Where(only.Contains) : valid).ToList();
        var picks = must.Where(valid.Contains).Take(2).ToList();
        foreach (int d in new[] { chosen1, chosen2, d1, d2 }.Concat(pool))
            if (picks.Count < 2 && pool.Contains(d) && !picks.Contains(d)) picks.Add(d);
        return (picks.Count > 0 ? picks[0] : -1, picks.Count > 1 ? picks[1] : -1);
    }
}
