using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Primary and secondary mantles (request 356; Complete Psionic, the ardent: a mantle is a feat, and the class's power list
/// ties a power to it with its Discipline column). Tabletop rules, for a class whose fork_psionics.2da row has MantlePrimary N
/// (the ardent 2): the first N mantles it holds are primary, the others secondary. A new power may come from a secondary
/// mantle only while each secondary mantle gives fewer powers known than any primary mantle does, unless nothing else is
/// left to choose. The primary mantles are kept in the creature local string <see cref="PrimaryLocalPrefix"/> + the class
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
    /// picked so far): true for a power from a primary mantle, for one without a mantle, and for one from secondary
    /// mantles only while each secondary mantle has fewer known powers than every primary one.
    /// </summary>
    public static bool May(World w, Creature c, int cls, int spell, IReadOnlyCollection<int> known)
    {
        var primary = Primary(w, c, cls);
        if (primary.Count == 0) return true;
        var held = Mantles(w, cls).Where(c.Feats.Contains).ToList();
        var from = Sources(w, c, cls, spell, held);
        if (from.Count == 0 || from.Any(primary.Contains)) return true;
        int Count(int mantle) => known.Count(k => Sources(w, c, cls, k, held).Contains(mantle));
        int lowestPrimary = primary.Min(Count);
        return held.Where(m => !primary.Contains(m)).All(m => Count(m) < lowestPrimary);
    }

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
