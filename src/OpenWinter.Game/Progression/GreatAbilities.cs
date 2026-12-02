using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Progression;

/// <summary>
/// The epic Great ability feats (Great Strength I to X and the others): each raises its ability by one, for good, as the
/// level that took it. The original writes it into the stored score (its ten shipped epic premade characters come to
/// exactly thirty points of point buy with the feats taken off again, and to more with them left in).
/// </summary>
public static class GreatAbilities
{
    /// <summary>Level history entry: its Great ability feats are in the stored scores.</summary>
    const string Counted = "OW_GreatAbility";

    const int PerAbility = 10;

    /// <summary>The first (I) of the ten feats of each ability, in feat.2da.</summary>
    static readonly (int First, int Ability)[] Rows = { (764, 5), (774, 2), (784, 1), (794, 3), (804, 4), (814, 0) };

    /// <summary>The ability a Great ability feat raises, or -1.</summary>
    public static int Ability(int feat)
    {
        foreach (var (first, ability) in Rows)
            if (feat >= first && feat < first + PerAbility) return ability;
        return -1;
    }

    /// <summary>Raises the scores for feats just gained.</summary>
    internal static void Gain(Creature c, IEnumerable<int> gained)
    {
        foreach (int f in gained)
            if (Ability(f) is >= 0 and var a) c.Abilities[a]++;
    }

    /// <summary>Marks a level's entry: the feats it lists are counted.</summary>
    internal static void Mark(GffStruct entry)
    {
        if (entry.GetList("FeatList").Any(f => Ability((int)f.GetInt("Feat")) >= 0)) entry.SetByte(Counted, 1);
    }

    /// <summary>
    /// Characters levelled before the feats raised anything get the points they missed. The level history does not say
    /// whether an entry is the original's (whose points are in) or that of an earlier version, so the starting scores
    /// decide: what they cost with the feats taken off, and with them left. A character whose scores fit neither way,
    /// or both (rolled, or changed by a script), keeps them as they are. Entries settled are marked.
    /// </summary>
    public static bool Migrate(World w, Creature c)
    {
        var history = c.Template.GetList("LvlStatList");
        if (history.Count == 0 || history.Count != c.TotalLevel) return false;
        var counted = new int[6];
        var open = new int[6];
        var entries = new List<GffStruct>();
        var seen = new HashSet<int>();
        foreach (var e in history)
        {
            bool marked = e.GetInt(Counted) != 0, any = false;
            foreach (var f in e.GetList("FeatList"))
            {
                int feat = (int)f.GetInt("Feat"), a = Ability(feat);
                if (a < 0 || !c.Feats.Contains(feat) || !seen.Add(feat)) continue;
                (marked ? counted : open)[a]++;
                any |= !marked;
            }
            if (any) entries.Add(e);
        }
        if (entries.Count == 0) return false;

        var left = StartingScores(w, c, history);
        for (int a = 0; a < 6; a++) left[a] -= counted[a];
        var off = left.Zip(open, (score, n) => score - n).ToArray();
        int race = ProgressionRules.PointBuyBudget(w, c.Race);
        int min = ProgressionRules.AbilityMin(w), max = ProgressionRules.AbilityMax(w);
        // The points can't be in when taking them off breaks the lowest score, nor be missing when leaving them breaks the highest.
        bool canBeIn = off.All(s => s >= min && s <= max), canBeMissing = left.All(s => s >= min && s <= max);
        bool inFits = canBeIn && ProgressionRules.PointBuyTotal(w, off) == race;
        bool missingFits = canBeMissing && ProgressionRules.PointBuyTotal(w, left) is var cost && (cost == race || cost is 28 or 30 or 32);
        bool missing = canBeMissing && (!canBeIn || missingFits && !inFits);
        bool counts = canBeIn && (!canBeMissing || inFits && !missingFits);
        if (!missing && !counts) return false;
        if (missing)
            for (int a = 0; a < 6; a++) c.Abilities[a] += open[a];
        foreach (var e in entries) e.SetByte(Counted, 1);
        return missing;
    }

    /// <summary>The stored scores without the increases and class stat gains of the levels taken (Great ability feats left in).</summary>
    internal static int[] StartingScores(World w, Creature c, List<GffStruct> history)
    {
        var start = (int[])c.Abilities.Clone();
        var classLevels = new Dictionary<int, int>();
        foreach (var e in history)
        {
            int cls = (int)e.GetInt("LvlStatClass");
            int lvl = classLevels[cls] = classLevels.GetValueOrDefault(cls) + 1;
            if (e.Has("LvlStatAbility") && e.GetInt("LvlStatAbility") is >= 0 and <= 5 and var up) start[up]--;
            var probe = new Creature();
            ProgressionRules.ApplyStatGain(w, probe, cls, lvl);
            for (int a = 0; a < 6; a++) start[a] -= probe.Abilities[a] - 10;
        }
        return start;
    }
}
