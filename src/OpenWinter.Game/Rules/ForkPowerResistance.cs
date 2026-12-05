using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Power resistance (request 467; XPH): a resistance of its own against psionic powers, apart from spell resistance, which
/// stops spells only. Tabletop rules only; under the classic rules the one spell resistance goes on answering for both.
/// A creature has the best of: its integer OW_POWER_RESISTANCE, the same integer on an item it wears, and the fork_powerres.2da
/// rows it fits (Feat, Race, Class with MinLevel, Value, and PerLevel: that much more for each level in Class, or in all
/// when no Class is named), less what Breach Power Resistance has worn off it (<see cref="BreachTag"/>). A power asks it
/// where a spell asks spell resistance: the manifester level check (ForkPsionics.PenetrationBonus adds Power Penetration)
/// has to reach it.
/// </summary>
public static class ForkPowerResistance
{
    public const string Table = "fork_powerres", Local = "OW_POWER_RESISTANCE", BreachTag = "ZH_BreachPR";

    /// <summary>Whether power resistance is a thing apart (the tabletop rules).</summary>
    public static bool On(World w) => Combat.ForkClassRules.Pnp(w);

    /// <summary>Whether a spell number is a psionic power that power resistance, not spell resistance, answers.</summary>
    public static bool Answers(World w, int spell) => On(w) && Combat.SoulbowRules.IsPower(w, spell);

    /// <summary>What Breach Power Resistance has taken off the creature so far.</summary>
    public static int Breached(Creature c) => c.Effects.Where(e => e.Tag == BreachTag).Sum(e => e.Ints[0]);

    /// <summary>The creature's power resistance (0: none).</summary>
    public static int Value(World w, Creature c)
    {
        if (!On(w)) return 0;
        int best = c.Locals.Ints.GetValueOrDefault(Local);
        foreach (var item in c.Equipment.Values)
            if (item != null) best = Math.Max(best, item.Locals.Ints.GetValueOrDefault(Local));
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
        {
            int feat = t.GetInt(i, "Feat", -1), race = t.GetInt(i, "Race", -1), cls = t.GetInt(i, "Class", -1);
            if (feat < 0 && race < 0 && cls < 0) continue;
            if (feat >= 0 && !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            if (race >= 0 && !c.CountsAsRace(race)) continue;
            if (cls >= 0 && CreatureRules.ClassLevel(c, cls) < Math.Max(1, t.GetInt(i, "MinLevel", 1))) continue;
            int levels = cls >= 0 ? CreatureRules.ClassLevel(c, cls) : c.Classes.Sum(k => k.Level);
            best = Math.Max(best, t.GetInt(i, "Value", 0) + t.GetInt(i, "PerLevel", 0) * levels);
        }
        return Math.Max(0, best - Breached(c));
    }
}
