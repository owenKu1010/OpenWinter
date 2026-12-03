using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Primary and secondary mantles (request 356; Complete Psionic, the ardent: a mantle is a feat, and the class's power list
/// ties a power to it with its Discipline column). Tabletop rules, for a class whose fork_psionics.2da row has MantlePrimary N
/// (the ardent 2): the first N mantles it holds are primary, the others secondary. A new power may come from a secondary
/// mantle only while that would not give it more powers known than a primary mantle has, unless nothing else is left to
/// choose; and once a primary mantle has fewer powers than a secondary one (after the swap at levels 8 and 15) only a power
/// of such a mantle may be taken. The primary mantles are kept in the creature local string <see cref="PrimaryLocalPrefix"/> + the class
/// (comma separated feats); without it they are the first held mantle feats in the order the creature took them.
/// A power every held mantle of which is secondary is the only kind the rule limits; a power with no mantle is free.
/// </summary>
public static class ForkMantles
{
    public const string PrimaryLocalPrefix = "OW_MANTLE_PRIMARY_";
    public const string Column = "MantlePrimary";

    /// <summary>How many of the class's mantles are primary; 0 when the class has no such rule.</summary>
    public static int PrimaryCount(World w, int cls)
    {
        if (!ForkPsionics.On(w) || ForkPsionics.BookOf(w, cls) == null) return 0;
        var t = w.Resources.TwoDA("fork_psionics");
        for (int row = 0; row < t.RowCount; row++)
            if (t.GetInt(row, "Class", -1) == cls) return Math.Max(0, t.GetInt(row, Column, 0));
        return 0;
    }

    /// <summary>The mantle feats of the class's power list (the Discipline values of its rows).</summary>
    public static HashSet<int> Mantles(World w, int cls)
    {
        var set = new HashSet<int>();
        if (ForkPsionics.BookOf(w, cls) is not { } book) return set;
        var list = w.Resources.TwoDA(book.Powers);
        for (int i = 0; i < list.RowCount; i++)
            if (list.GetInt(i, "Discipline", -1) is >= 0 and var feat) set.Add(feat);
        return set;
    }

    /// <summary>The creature's primary mantles for the class.</summary>
    public static List<int> Primary(World w, Creature c, int cls)
    {
        int n = PrimaryCount(w, cls);
        if (n == 0) return new List<int>();
        var mantles = Mantles(w, cls);
        var held = c.Feats.Where(mantles.Contains).Distinct().ToList();
        if (c.Locals.Strings.GetValueOrDefault(PrimaryLocalPrefix + cls) is { Length: > 0 } text)
        {
            var kept = text.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => int.TryParse(s, out int f) ? f : -1).Where(held.Contains).Distinct().ToList();
            if (kept.Count > 0) return kept;
        }
        return held.Take(n).ToList();
    }

    /// <summary>The held mantles a power comes from.</summary>
    static HashSet<int> Sources(World w, Creature c, int cls, int spell, IReadOnlyCollection<int> held)
    {
        var set = new HashSet<int>();
        if (ForkPsionics.BookOf(w, cls) is not { } book) return set;
        var list = w.Resources.TwoDA(book.Powers);
        for (int i = 0; i < list.RowCount; i++)
            if (list.GetInt(i, "RealSpellID", -1) == spell && list.GetInt(i, "Discipline", -1) is >= 0 and var feat && held.Contains(feat)) set.Add(feat);
        return set;
    }

    /// <summary>
    /// Whether the secondary-mantle rule lets the class take this power now, given the powers it knows (and the ones
    /// picked so far): a power from a primary mantle, or without a mantle, is free unless a primary mantle trails a secondary
    /// one (then only a power of a trailing primary mantle will do); a power from secondary mantles only counts while each of
    /// them would still have no more powers than the lowest primary mantle.
    /// </summary>
    public static bool May(World w, Creature c, int cls, int spell, IReadOnlyCollection<int> known)
    {
        var primary = Primary(w, c, cls);
        if (primary.Count == 0) return true;
        var held = Mantles(w, cls).Where(c.Feats.Contains).ToList();
        var from = Sources(w, c, cls, spell, held);
        if (from.Count == 0) return true;
        int Count(int mantle) => known.Count(k => Sources(w, c, cls, k, held).Contains(mantle));
        var secondary = held.Where(m => !primary.Contains(m)).ToList();
        int mostSecondary = secondary.Count == 0 ? 0 : secondary.Max(Count);
        var trailing = primary.Where(m => Count(m) < mostSecondary).ToList();               // a mantle just swapped in
        if (trailing.Count > 0) return from.Any(trailing.Contains);
        if (from.Any(primary.Contains)) return true;
        int lowestPrimary = primary.Min(Count);
        return from.All(m => Count(m) < lowestPrimary);
    }

    /// <summary>The class levels at which a primary and a secondary mantle can trade places (fork_psionics MantleSwap, "8,15").</summary>
    public static List<int> SwapLevels(World w, int cls)
    {
        var t = w.Resources.TwoDA("fork_psionics");
        for (int row = 0; row < t.RowCount; row++)
            if (t.GetInt(row, "Class", -1) == cls)
                return t.Get(row, "MantleSwap").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(x => int.TryParse(x, out int l) ? l : -1).Where(l => l > 0).ToList();
        return new List<int>();
    }

    /// <summary>Whether a class level offers the swap (the creature must hold a secondary mantle).</summary>
    public static bool CanSwap(World w, Creature c, int cls, int classLevel) =>
        PrimaryCount(w, cls) > 0 && SwapLevels(w, cls).Contains(classLevel) && Mantles(w, cls).Any(m => c.Feats.Contains(m) && !Primary(w, c, cls).Contains(m));

    /// <summary>The held mantles that are not primary.</summary>
    public static List<int> Secondary(World w, Creature c, int cls)
    {
        var primary = Primary(w, c, cls);
        return Mantles(w, cls).Where(m => c.Feats.Contains(m) && !primary.Contains(m)).OrderBy(m => m).ToList();
    }

    /// <summary>Trades a primary mantle for a secondary one; the error text, or null when it was done.</summary>
    public static string? Swap(World w, Creature c, int cls, int primary, int secondary)
    {
        var now = Primary(w, c, cls);
        if (!now.Contains(primary)) return "That is not a primary mantle of yours.";
        if (!Secondary(w, c, cls).Contains(secondary)) return "That is not a secondary mantle of yours.";
        c.Locals.Strings[PrimaryLocalPrefix + cls] = string.Join(",", now.Select(m => m == primary ? secondary : m));
        return null;
    }

    // Deity mantles (request 356: a divine mind takes the mantles of its deity). fork_deitymantle.2da: Deity (the name as it
    // is on the character), Feat (a mantle feat of that deity). A class whose fork_psionics row says MantleDeity 1 is offered
    // only those; a table without rows leaves the rule off.
    public const string DeityTable = "fork_deitymantle";

    /// <summary>Whether the class's mantles come only from its deity.</summary>
    public static bool ByDeity(World w, int cls)
    {
        var t = w.Resources.TwoDA("fork_psionics");
        for (int row = 0; row < t.RowCount; row++)
            if (t.GetInt(row, "Class", -1) == cls) return t.GetInt(row, "MantleDeity", 0) != 0 && w.Resources.TwoDA(DeityTable).RowCount > 0;
        return false;
    }

    /// <summary>The mantles of a deity (none for one the table does not list).</summary>
    public static HashSet<int> OfDeity(World w, string deity)
    {
        var set = new HashSet<int>();
        if (deity.Trim().Length == 0) return set;
        var t = w.Resources.TwoDA(DeityTable);
        for (int row = 0; row < t.RowCount; row++)
            if (string.Equals(t.Get(row, "Deity").Trim(), deity.Trim(), StringComparison.OrdinalIgnoreCase) && t.GetInt(row, "Feat", -1) is >= 0 and var f) set.Add(f);
        return set;
    }

    /// <summary>Whether the creature may take the feat as a mantle of the class: always unless the class follows its deity.</summary>
    public static bool DeityAllows(World w, Creature c, int cls, int feat) =>
        !ByDeity(w, cls) || !Mantles(w, cls).Contains(feat) || OfDeity(w, c.Deity).Contains(feat);

    /// <summary>
    /// Takes out of the offered powers the ones the rule bars; when that would leave nothing at all, everything stays
    /// (a power from a secondary mantle is allowed when it is all she can choose).
    /// </summary>
    public static Dictionary<int, List<int>> Filter(World w, Creature c, int cls, Dictionary<int, List<int>> choices, IReadOnlyCollection<int> known)
    {
        if (PrimaryCount(w, cls) == 0) return choices;
        var kept = choices.ToDictionary(p => p.Key, p => p.Value.Where(s => May(w, c, cls, s, known)).ToList())
            .Where(p => p.Value.Count > 0).ToDictionary(p => p.Key, p => p.Value);
        return kept.Count > 0 ? kept : choices;
    }
}
