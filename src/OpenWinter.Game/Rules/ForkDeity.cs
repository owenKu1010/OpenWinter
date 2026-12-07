using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Deities and their alignments (request 569; the PHB and FRCS tables), shared by relics, the True Believer feat, a paladin's or cleric's deity
/// rule and anything else that asks how near a character stands to its god. fork_deity.2da: Deity (the name as it is on the character,
/// '|' between aliases, ignoring case, as fork_deitydomain writes it), Align (LG LN LE NG N NE CG CN CE), Pantheon (free text: Core, Faerun…),
/// Name (the name shown). The nine alignments sit on a grid (law to chaos across, good to evil down): <see cref="Distance"/> counts the steps
/// along the grid lines, the diagonal not a step: one step is "within one step of the deity's alignment" (Magic Item Compendium, relics:
/// Moradin, lawful good, is for lawful good, lawful neutral and neutral good). Both rule sets.
/// </summary>
public static class ForkDeity
{
    public const string Table = "fork_deity";

    /// <summary>The row of the deity the name stands for, or -1.</summary>
    public static int Find(World w, string name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) return -1;
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "Deity").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase))) return r;
        return -1;
    }

    /// <summary>Law (0 lawful, 1 neutral, 2 chaotic) and good (0 good, 1 neutral, 2 evil) of an alignment code; null when it is not one of the nine.</summary>
    public static (int Law, int Good)? Parse(string code)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        if (code == "N" || code == "TN") return (1, 1);
        if (code.Length != 2) return null;
        int law = code[0] switch { 'L' => 0, 'N' => 1, 'C' => 2, _ => -1 };
        int good = code[1] switch { 'G' => 0, 'N' => 1, 'E' => 2, _ => -1 };
        return law < 0 || good < 0 ? null : (law, good);
    }

    /// <summary>The deity's alignment code (LG … CE), or "" when the table doesn't have it.</summary>
    public static string AlignmentOf(World w, string deity) => Find(w, deity) is >= 0 and var r ? w.Resources.TwoDA(Table).Get(r, "Align").Trim().ToUpperInvariant() : "";

    /// <summary>The display name, or the name as given when the table has none.</summary>
    public static string NameOf(World w, string deity) =>
        Find(w, deity) is >= 0 and var r && w.Resources.TwoDA(Table).Get(r, "Name") is { Length: > 0 } n && n != "****" ? n : deity;

    /// <summary>The creature's place on the grid.</summary>
    public static (int Law, int Good) Place(Creature c) => (
        CreatureRules.LawChaos(c.LawfulChaotic) switch { NwRules.AlignLawful => 0, NwRules.AlignChaotic => 2, _ => 1 },
        CreatureRules.GoodEvil(c.GoodEvil) switch { NwRules.AlignGood => 0, NwRules.AlignEvil => 2, _ => 1 });

    /// <summary>Steps along the grid between the creature's alignment and the deity's (0 the same); -1 when the table doesn't know the deity.</summary>
    public static int Distance(World w, Creature c, string deity)
    {
        if (Parse(AlignmentOf(w, deity)) is not { } god) return -1;
        var me = Place(c);
        return Math.Abs(me.Law - god.Law) + Math.Abs(me.Good - god.Good);
    }

    /// <summary>Whether the creature's alignment is the deity's or one step from it; false for a deity the table doesn't know.</summary>
    public static bool Near(World w, Creature c, string deity) => Distance(w, c, deity) is >= 0 and <= 1;

    /// <summary>
    /// Whether the creature's alignment is one the list allows (request 576; any of ';'-separated words): an alignment code (LG LN LE NG N NE CG CN CE),
    /// an axis side (GOOD, EVIL, LAWFUL, CHAOTIC), or "not that side" (NONGOOD, NONEVIL, NONLAWFUL, NONCHAOTIC). A word it doesn't know matches nobody.
    /// An empty list allows everyone.
    /// </summary>
    public static bool AlignmentAllowed(Creature c, string list)
    {
        var words = (list ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0) return true;
        var (law, good) = Place(c);
        foreach (var word in words)
        {
            bool ok = word.ToUpperInvariant() switch
            {
                "GOOD" => good == 0, "EVIL" => good == 2, "LAWFUL" => law == 0, "CHAOTIC" => law == 2,
                "NONGOOD" => good != 0, "NONEVIL" => good != 2, "NONLAWFUL" => law != 0, "NONCHAOTIC" => law != 2,
                _ => Parse(word) is { } p && p.Law == law && p.Good == good,
            };
            if (ok) return true;
        }
        return false;
    }

    /// <summary>Every deity of the table (display name, alignment code), for the character screens.</summary>
    public static List<(string Deity, string Name, string Align, string Pantheon)> All(World w)
    {
        var res = new List<(string, string, string, string)>();
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            string first = t.Get(r, "Deity").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";
            if (first.Length > 0) res.Add((first, NameOf(w, first), t.Get(r, "Align").Trim().ToUpperInvariant(), t.Get(r, "Pantheon")));
        }
        return res;
    }
}
