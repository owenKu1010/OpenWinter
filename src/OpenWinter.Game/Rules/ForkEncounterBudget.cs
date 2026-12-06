using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>What a party can fairly meet: its average level (adjusted for its size), and the encounter levels around it.</summary>
public sealed record EncounterBudget(int PartySize, int AverageLevel, int Adjusted, int Easy, int Fair, int Hard)
{
    /// <summary>Whether an encounter of this level is within what the party is meant to take (up to <see cref="Hard"/>).</summary>
    public bool Allows(int encounterLevel) => encounterLevel <= Hard;
}

/// <summary>
/// Request 497: what the Dungeon Master's Guide says is fair, as queries (tabletop rules; they work under any rules). <see cref="Budget"/> for a party,
/// <see cref="EncounterLevel"/> for a list of challenge ratings, <see cref="WealthCap"/> for a character level. A server-side storyteller (the AI
/// dungeon master) asks these before it makes a fight or gives a reward.
/// <para><b>Wealth</b>: <c>fork_wealth.2da</c> (Level Gold; the Dungeon Master's Guide Table 5-1, "Character Wealth by Level"): the most gold the
/// gear of a character of that level is worth; a level past the table's last row has that row's, and the engine's own 1 to 20 are used without the
/// file.</para>
/// <para><b>Encounter level</b>: creatures of one challenge rating (CR 1 or more): the CR and 2 for every doubling of their number
/// (2 creatures +2, 4 +4, 8 +6, 16 +8; between, rounded), or the row of <c>fork_el.2da</c> (Count Plus) for that number. Creatures under CR 1 count
/// as their CR in creatures of CR 1 (four of CR 1/2 are two of CR 1). Groups of different CR join by their weight, 2 for every +2 levels. <b>This is
/// the book's rule as a formula; the table's own numbers are put into fork_el.2da where they differ.</b></para>
/// <para><b>Party</b>: <c>fork_party.2da</c> (Count Adjust; the Dungeon Master's Guide's party of other than four): the adjustment to the average
/// party level for a party of that many (the row with the highest Count not over the party's; none for fewer rows). Built in: 1 to 3 characters
/// -1, 6 or more +1. The levels asked for are APL - 1 (easy), APL (fair) and APL + 1 (hard).</para>
/// </summary>
public static class ForkEncounterBudget
{
    public const string WealthTable = "fork_wealth", ElTable = "fork_el", PartyTable = "fork_party";

    const string WealthText = """
        2DA V2.0

             Level  Gold
        0    1      0
        1    2      900
        2    3      2700
        3    4      5400
        4    5      9000
        5    6      13000
        6    7      19000
        7    8      27000
        8    9      36000
        9    10     49000
        10   11     66000
        11   12     88000
        12   13     110000
        13   14     150000
        14   15     200000
        15   16     260000
        16   17     340000
        17   18     440000
        18   19     580000
        19   20     760000
        """;
    static readonly TwoDA WealthBuiltIn = TwoDA.Parse(Encoding.ASCII.GetBytes(WealthText));

    const string PartyText = """
        2DA V2.0

             Count  Adjust
        0    1      -1
        1    4      0
        2    6      1
        """;
    static readonly TwoDA PartyBuiltIn = TwoDA.Parse(Encoding.ASCII.GetBytes(PartyText));

    /// <summary>The most gold a character of this level's gear should come to (0 below level 1; the last row's past the table).</summary>
    public static int WealthCap(World w, int level)
    {
        if (level < 1) return 0;
        var t = w.Resources.TwoDA(WealthTable) is { RowCount: > 0 } own ? own : WealthBuiltIn;
        int best = -1, gold = 0, top = -1, topGold = 0;
        for (int r = 0; r < t.RowCount; r++)
        {
            int l = t.GetInt(r, "Level", -1);
            if (l < 0) continue;
            if (l <= level && l > best) { best = l; gold = t.GetInt(r, "Gold", 0); }
            if (l > top) { top = l; topGold = t.GetInt(r, "Gold", 0); }
        }
        return level >= top ? topGold : gold;
    }

    /// <summary>How much more than the challenge rating a number of creatures of that one rating make (CR 1 or more).</summary>
    static double Plus(World w, int count)
    {
        var t = w.Resources.TwoDA(ElTable);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Count", -1) == count && t.Get(r, "Plus") is { Length: > 0 } cell && cell != "****" && double.TryParse(cell, out var plus)) return plus;
        return count <= 1 ? 0 : Math.Round(2 * Math.Log2(count));
    }

    /// <summary>The encounter level of creatures of these challenge ratings, 0 or more (0 for none).</summary>
    public static int EncounterLevel(World w, IEnumerable<float> challengeRatings)
    {
        double weight = 0;
        foreach (var group in challengeRatings.Where(c => c > 0).GroupBy(c => c))
        {
            int n = group.Count();
            double level;
            if (group.Key >= 1) level = group.Key + Plus(w, n);
            else
            {
                double equivalent = n * (double)group.Key;   // in creatures of CR 1
                level = equivalent >= 1 ? 1 + Plus(w, (int)Math.Round(equivalent)) : 1 + 2 * Math.Log2(equivalent);
            }
            weight += Math.Pow(2, level / 2);
        }
        return weight <= 0 ? 0 : Math.Max(0, (int)Math.Round(2 * Math.Log2(weight)));
    }

    /// <summary>The adjustment to the average party level for a party of this many.</summary>
    public static int PartyAdjust(World w, int size)
    {
        var t = w.Resources.TwoDA(PartyTable) is { RowCount: > 0 } own ? own : PartyBuiltIn;
        int best = -1, adjust = 0;
        for (int r = 0; r < t.RowCount; r++)
        {
            int count = t.GetInt(r, "Count", -1);
            if (count >= 0 && count <= size && count > best) { best = count; adjust = t.GetInt(r, "Adjust", 0); }
        }
        return adjust;
    }

    /// <summary>What this party can fairly meet.</summary>
    public static EncounterBudget Budget(World w, IEnumerable<Creature> party) => Budget(w, party.Select(c => c.TotalLevel).ToList());

    /// <summary>What a party of these levels can fairly meet.</summary>
    public static EncounterBudget Budget(World w, IReadOnlyList<int> levels)
    {
        if (levels.Count == 0) return new EncounterBudget(0, 0, 0, 0, 0, 0);
        int average = (int)Math.Round(levels.Average(), MidpointRounding.AwayFromZero);
        int apl = Math.Max(1, average + PartyAdjust(w, levels.Count));
        return new EncounterBudget(levels.Count, average, apl, Math.Max(0, apl - 1), apl, apl + 1);
    }
}
