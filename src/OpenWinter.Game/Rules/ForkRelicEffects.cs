using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 598: programmed powers of relics (design 設計-聖物系統.md §12). A relic's tier carries effect codes, "code:param;code:param":
/// the item's local string OW_RELIC_EFFECT1/2/3 (one per tier; a free-design relic), else the column <c>Effect</c> of its fork_relicpower.2da
/// row (Relic, Tier). A code works while the creature wears the relic and the tier is open (<see cref="ForkRelic.OpenTier"/>; a higher
/// tier opens every lower one). Tabletop rules only.
/// <list type="bullet">
/// <item><c>ClassLevel:class:n</c> (or <c>ClassLevel:class:n:any</c>): <see cref="AbilityLevel"/> of the class (a classes.2da row, or its Label) is n more: the monk's armour class,
/// unarmed damage, ki strike, Quivering Palm DC and speed, the Stunning Fist uses read it instead of the plain class level. Without "any" it needs a level of the class (a bonus to a
/// class ability, not a class); with "any" a creature with no level counts as a character of n levels of it.</item>
/// <item><c>Fear:feet:dc:rounds</c> (all optional; 30 feet, 10 + half the levels + Charisma, 4d6 rounds): while worn, the wearer attacking or charging makes the enemies of fewer
/// Hit Dice within the reach test a Will save against fear, like Frightful Presence (<see cref="OpenWinter.Game.Combat.ForkOnAttackSystem"/>); once a round, and a creature tested is safe for a day.</item>
/// </list>
/// </summary>
public static class ForkRelicEffects
{
    public const string EffectLocal = "OW_RELIC_EFFECT";

    /// <summary>The effect codes of the item's open tiers, as (code, params after the code).</summary>
    public static IEnumerable<(string Code, string[] Args)> Of(World w, Creature c, Item item)
    {
        if (!ForkRelic.IsRelic(item) || !ForkRelic.Pnp(w)) yield break;
        int open = ForkRelic.OpenTier(w, c, item);
        if (open <= 0) yield break;
        var table = w.Resources.TwoDA(ForkRelic.PowerTable);
        string relic = item.Locals.Strings.GetValueOrDefault(ForkRelic.RelicLocal, "");
        for (int tier = 1; tier <= open; tier++)
        {
            string cell = item.Locals.Strings.GetValueOrDefault(EffectLocal + tier, "");
            if (cell.Length == 0)
                for (int r = 0; r < table.RowCount && cell.Length == 0; r++)
                    if (string.Equals(table.Get(r, "Relic"), relic, StringComparison.OrdinalIgnoreCase) && table.GetInt(r, "Tier", 0) == tier
                        && Array.IndexOf(table.Columns, "Effect") >= 0 && table.Get(r, "Effect") is { } e && e != "****")
                        cell = e;
            foreach (var part in cell.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var bits = part.Split(':', StringSplitOptions.TrimEntries);
                yield return (bits[0], bits[1..]);
            }
        }
    }

    /// <summary>Every effect of the relics a creature wears.</summary>
    public static IEnumerable<(string Code, string[] Args)> Worn(World w, Creature c)
    {
        if (!ForkRelic.Pnp(w)) yield break;
        foreach (var item in c.Equipment.Values.Distinct())
            foreach (var e in Of(w, c, item)) yield return e;
    }

    /// <summary>The class's level for its abilities: the plain level plus what relics add (<c>ClassLevel</c>).</summary>
    public static int AbilityLevel(World w, Creature c, int cls)
    {
        int level = CreatureRules.ClassLevel(c, cls);
        if (c.Equipment.Count == 0) return level;
        int add = 0;
        bool any = false;
        foreach (var (code, args) in Worn(w, c))
        {
            if (code != "ClassLevel" || args.Length < 2 || !int.TryParse(args[1], out int n) || ClassOf(w, args[0]) != cls) continue;
            add += n;
            any |= args.Length > 2 && args[2].Equals("any", StringComparison.OrdinalIgnoreCase);
        }
        return level > 0 || any ? level + add : 0;
    }

    static int ClassOf(World w, string name)
    {
        if (int.TryParse(name, out int row)) return row;
        var classes = w.Resources.TwoDA("classes");
        for (int r = 0; r < classes.RowCount; r++)
            if (string.Equals(classes.Get(r, "Label"), name, StringComparison.OrdinalIgnoreCase)) return r;
        return -1;
    }
}
