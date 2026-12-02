using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Less damage from poison (both rule sets): each ability damage a poison deals, and each damage a poison's script
/// (poison.2da Script_1, Script_2) deals to the poisoned creature, is lowered by the creature's poison reduction, to no
/// less than 0. The reduction is the creature's local int OW_POISON_REDUCE plus the Amount of every fork_poison.2da row
/// (Feat, Class, Race, Amount) it meets: a filled Feat is a feat it must have, a filled Class a class it must have a
/// level in, a filled Race its racial type; a row with all three empty counts for no one.
/// </summary>
public static class ForkPoison
{
    public const string Table = "fork_poison", ReduceLocal = "OW_POISON_REDUCE";

    /// <summary>The points every poison damage of <paramref name="c"/> is lowered by.</summary>
    public static int Reduction(World w, Creature c)
    {
        int total = c.Locals.Ints.GetValueOrDefault(ReduceLocal);
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
        {
            int feat = t.GetInt(i, "Feat", -1), cls = t.GetInt(i, "Class", -1), race = t.GetInt(i, "Race", -1);
            if (feat < 0 && cls < 0 && race < 0) continue;
            if (feat >= 0 && !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            if (cls >= 0 && !c.Classes.Any(x => x.Class == cls && x.Level > 0)) continue;
            if (race >= 0 && c.Race != race) continue;
            total += t.GetInt(i, "Amount", 0);
        }
        return Math.Max(0, total);
    }

    /// <summary>A poison's damage after the reduction.</summary>
    public static int Reduce(World w, Creature c, int amount) => Math.Max(0, amount - Reduction(w, c));

    /// <summary>Lowers damage by type by the reduction, taking it from the largest amounts first.</summary>
    internal static IReadOnlyDictionary<int, int> Reduce(World w, Creature c, IReadOnlyDictionary<int, int> byType)
    {
        int left = Reduction(w, c);
        if (left <= 0) return byType;
        var result = byType.ToDictionary(kv => kv.Key, kv => kv.Value);
        foreach (var key in result.Where(kv => kv.Value > 0).OrderByDescending(kv => kv.Value).Select(kv => kv.Key).ToList())
        {
            int cut = Math.Min(left, result[key]);
            result[key] -= cut;
            left -= cut;
            if (left == 0) break;
        }
        return result;
    }
}
