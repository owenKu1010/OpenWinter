using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>How hard an encounter is for a party (DMG Table 3-2).</summary>
public enum EncounterDifficulty { Easy, Challenging, VeryDifficult, Overpowering }

/// <summary>
/// What a party can meet (DMG Table 3-2): its average level (<see cref="Adjusted"/> if a table of the module moves it for the party's size), and the
/// encounter levels that count as easy (below it, up to <see cref="Easy"/>), challenging (<see cref="Fair"/>, the party's level) and very difficult
/// (1 to 4 over, up to <see cref="Hard"/>); from 5 over is overpowering.
/// </summary>
public sealed record EncounterBudget(int PartySize, int AverageLevel, int Adjusted, int Easy, int Fair, int Hard)
{
    /// <summary>Whether an encounter of this level is within what the book has a party meet (not overpowering).</summary>
    public bool Allows(int encounterLevel) => encounterLevel <= Hard;

    /// <summary>The book's name for an encounter of this level against this party.</summary>
    public EncounterDifficulty Classify(int encounterLevel) =>
        encounterLevel < Fair ? EncounterDifficulty.Easy : encounterLevel == Fair ? EncounterDifficulty.Challenging
        : encounterLevel <= Hard ? EncounterDifficulty.VeryDifficult : EncounterDifficulty.Overpowering;
}

/// <summary>
/// Request 497: what the Dungeon Master's Guide says is fair, as queries (tabletop rules; they work under any rules). <see cref="Budget"/> for a party,
/// <see cref="EncounterLevel"/> for a list of challenge ratings, <see cref="WealthCap"/> for a character level, <see cref="TreasureCap"/> for an
/// encounter level. A server-side storyteller (the AI dungeon master) asks these before it makes a fight or gives a reward. The built-in numbers are
/// the book's (checked against the Chinese edition: Tables 3-1, 3-2, 3-3 and 5-1).
/// <para><b>Wealth</b>: <c>fork_wealth.2da</c> (Level Gold; Table 5-1, the average wealth of a character of each level from 2 to 20; the book has
/// none for level 1, which has the class's starting gold): a level past the table's last row has that row's.</para>
/// <para><b>Treasure</b>: <c>fork_treasure.2da</c> (Level Gold; Table 3-3, the treasure one encounter of that level gives, 1 to 20).</para>
/// <para><b>Encounter level</b>: Table 3-1 as <c>fork_el.2da</c> (Level, then Two Three Four Five Seven Ten: the CRs that many creatures (2, 3, 4, 5 to 6,
/// 7 to 9, 10 to 12) make that encounter level, several joined by |, fractions written 1/2). A single creature is its CR; a group is the highest level
/// whose row has its CR in its count's column (the book's rows overlap at the low levels and the higher one is the book's own "two CR 2 less" rule);
/// past the table (CR 20 and up, more than 12) it is the CR and 2 for every doubling of the number. Groups of different ratings join by their
/// weight (the book's mixed column: a CR 7 with a CR 5 make EL 8).</para>
/// <para><b>Party</b>: the book gives no number for a party of other than four (only that a large party can take a harder area and a small one an
/// easier); <c>fork_party.2da</c> (Count Adjust) is for a module that has its own: the row with the highest Count not over the party's gives the adjustment
/// to the average party level. Without it the party's level is its average.</para>
/// </summary>
public static class ForkEncounterBudget
{
    public const string WealthTable = "fork_wealth", TreasureTable = "fork_treasure", ElTable = "fork_el", PartyTable = "fork_party";

    const string WealthText = """
        2DA V2.0

             Level  Gold
        0    2      900
        1    3      2700
        2    4      5400
        3    5      9000
        4    6      13000
        5    7      19000
        6    8      27000
        7    9      36000
        8    10     49000
        9    11     66000
        10   12     88000
        11   13     110000
        12   14     150000
        13   15     200000
        14   16     260000
        15   17     340000
        16   18     440000
        17   19     580000
        18   20     760000
        """;
    static readonly TwoDA WealthBuiltIn = TwoDA.Parse(Encoding.ASCII.GetBytes(WealthText));

    const string TreasureText = """
        2DA V2.0

             Level  Gold
        0    1      300
        1    2      600
        2    3      900
        3    4      1200
        4    5      1600
        5    6      2000
        6    7      2600
        7    8      3400
        8    9      4500
        9    10     5800
        10   11     7500
        11   12     9800
        12   13     13000
        13   14     17000
        14   15     22000
        15   16     28000
        16   17     36000
        17   18     47000
        18   19     61000
        19   20     80000
        """;
    static readonly TwoDA TreasureBuiltIn = TwoDA.Parse(Encoding.ASCII.GetBytes(TreasureText));

    // DMG Table 3-1 (encounter level against the CRs of two, three, four, five to six, seven to nine, ten to twelve creatures).
    const string ElText = """
        2DA V2.0

             Level  Two   Three   Four  Five  Seven Ten
        0    1      1/2   1/3     1/4   1/6   1/8   1/8
        1    2      1     1/2     1/3   1/4   1/6   1/6
        2    3      1|2   1       1/2   1/2   1/3   1/4
        3    4      2     1|2     1     1/2   1/2   1/3
        4    5      3     2       1|2   1     1/2   1/2
        5    6      4     3       2     1     1/2   1/2
        6    7      5     4       3     2     1     1/2
        7    8      6     5       4     3     2     1
        8    9      7     6       5     4     3     2
        9    10     8     7       6     5     4     3
        10   11     9     8       7     6     5     4
        11   12     10    9       8     7     6     5
        12   13     11    10      9     8     7     6
        13   14     12    11      10    9     8     7
        14   15     13    12      11    10    9     8
        15   16     14    13      12    11    10    9
        16   17     15    14      13    12    11    10
        17   18     16    15      14    13    12    11
        18   19     17    16      15    14    13    12
        19   20     18    17      16    15    14    13
        """;
    static readonly TwoDA ElBuiltIn = TwoDA.Parse(Encoding.ASCII.GetBytes(ElText));

    /// <summary>The most gold a character of this level's gear should come to (0 below level 2, which the book has no row for; the last row's past the table).</summary>
    public static int WealthCap(World w, int level) => ByLevel(w.Resources.TwoDA(WealthTable) is { RowCount: > 0 } own ? own : WealthBuiltIn, level);

    /// <summary>The treasure one encounter of this level gives (DMG Table 3-3; the last row's past the table).</summary>
    public static int TreasureCap(World w, int encounterLevel) => ByLevel(w.Resources.TwoDA(TreasureTable) is { RowCount: > 0 } own ? own : TreasureBuiltIn, encounterLevel);

    static int ByLevel(TwoDA t, int level)
    {
        if (level < 1) return 0;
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

    static readonly string[] ElColumns = { "Two", "Three", "Four", "Five", "Seven", "Ten" };

    /// <summary>Does this cell of Table 3-1 (CRs joined by |, fractions as 1/2) name the challenge rating.</summary>
    static bool Names(string cell, double cr)
    {
        foreach (var part in cell.Split('|'))
        {
            var bits = part.Split('/');
            if (bits.Length == 2 && double.TryParse(bits[0], out var a) && double.TryParse(bits[1], out var b) && b != 0 ? Math.Abs(a / b - cr) < 1e-6
                : bits.Length == 1 && double.TryParse(bits[0], out var whole) && Math.Abs(whole - cr) < 1e-6) return true;
        }
        return false;
    }

    /// <summary>The encounter level of this many creatures of one challenge rating: Table 3-1, else the challenge rating and 2 for every doubling.</summary>
    static double GroupLevel(World w, double cr, int count)
    {
        if (count <= 1) return cr;
        int column = count switch { 2 => 0, 3 => 1, 4 => 2, <= 6 => 3, <= 9 => 4, <= 12 => 5, _ => -1 };
        if (column >= 0)
        {
            var t = w.Resources.TwoDA(ElTable) is { RowCount: > 0 } own ? own : ElBuiltIn;
            int best = -1;
            if (Array.IndexOf(t.Columns, ElColumns[column]) >= 0)
                for (int r = 0; r < t.RowCount; r++)
                    if (t.GetInt(r, "Level", -1) is var level and > 0 && level > best && Names(t.Get(r, ElColumns[column]), cr)) best = level;
            if (best > 0) return best;
        }
        return cr >= 1 ? cr + Math.Round(2 * Math.Log2(count)) : 1 + 2 * Math.Log2(Math.Max(1e-9, count * cr));   // under CR 1: as many CR 1 as they come to
    }

    /// <summary>The encounter level of creatures of these challenge ratings, 0 or more (0 for none).</summary>
    public static int EncounterLevel(World w, IEnumerable<float> challengeRatings)
    {
        double weight = 0;
        foreach (var group in challengeRatings.Where(c => c > 0).GroupBy(c => c))
            weight += Math.Pow(2, GroupLevel(w, group.Key, group.Count()) / 2);
        return weight <= 0 ? 0 : Math.Max(0, (int)Math.Round(2 * Math.Log2(weight), MidpointRounding.AwayFromZero));
    }

    /// <summary>The adjustment to the average party level for a party of this many.</summary>
    public static int PartyAdjust(World w, int size)
    {
        var t = w.Resources.TwoDA(PartyTable);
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
        return new EncounterBudget(levels.Count, average, apl, Math.Max(0, apl - 1), apl, apl + 4);
    }
}
