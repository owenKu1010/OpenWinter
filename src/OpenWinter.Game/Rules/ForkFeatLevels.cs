using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Which class levels count for a feat, and extra daily uses by class level (both rule sets; a domain's smite that a
/// prestige class's levels add to: Draconomicon p.96–98). fork_featlevel.2da (Feat, Class, Level, MinLevel, Uses): a row
/// with Level 1 adds the creature's levels in Class to the feat's level (<see cref="Level"/>, the script function
/// OW_FeatLevel: what the feat's script takes as its level, the damage of Power Strike); a row with Uses gives that many
/// more uses a day of a feat that has daily uses, once the creature has MinLevel levels in Class (0 or empty: any level).
/// Several rows for one feat add up; a class listed twice with Level 1 counts once.
/// </summary>
public static class ForkFeatLevels
{
    public const string Table = "fork_featlevel";

    /// <summary>The feat's level: the creature's levels in every class fork_featlevel.2da counts for it (0 when none is listed).</summary>
    public static int Level(World w, Creature c, int feat)
    {
        var t = w.Resources.TwoDA(Table);
        var counted = new HashSet<int>();
        int total = 0;
        for (int i = 0; i < t.RowCount; i++)
        {
            if (t.GetInt(i, "Feat", -1) != feat || t.GetInt(i, "Level", 0) != 1) continue;
            int cls = t.GetInt(i, "Class", -1);
            if (cls >= 0 && counted.Add(cls)) total += CreatureRules.EffectiveClassLevel(c, cls);
        }
        return total;
    }

    /// <summary>The uses a day fork_featlevel.2da adds to the feat.</summary>
    public static int ExtraUses(World w, Creature c, int feat)
    {
        var t = w.Resources.TwoDA(Table);
        int total = 0;
        for (int i = 0; i < t.RowCount; i++)
        {
            if (t.GetInt(i, "Feat", -1) != feat) continue;
            int uses = t.GetInt(i, "Uses", 0), cls = t.GetInt(i, "Class", -1);
            if (uses == 0 || cls < 0) continue;
            int level = CreatureRules.EffectiveClassLevel(c, cls);
            if (level > 0 && level >= t.GetInt(i, "MinLevel", 0)) total += uses;
        }
        return total;
    }

    public const string MoreUsesTable = "fork_featmoreuses";

    /// <summary>
    /// Request 646 (both rule sets; Races of the Dragon p.102, Extra Exhalation): the uses a day that other feats the creature has
    /// add to this one. fork_featmoreuses.2da (Feat, Target, Uses): owning Feat gives each feat of Target (several split by ';')
    /// that many more. Every row adds; a feat taken again is another row.
    /// </summary>
    public static int FromFeats(World w, Creature c, int feat, int rank)
    {
        var t = w.Resources.TwoDA(MoreUsesTable);
        int total = 0;
        for (int i = 0; i < t.RowCount; i++)
        {
            int giver = t.GetInt(i, "Feat", -1), uses = t.GetInt(i, "Uses", 0);
            if (giver < 0 || uses == 0 || !CreatureRules.OwnsFeat(w, c, giver)) continue;
            if (t.Get(i, "Target").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Any(x => int.TryParse(x, out int target) && (target == feat || target == rank)))
                total += uses;
        }
        return total;
    }
}
