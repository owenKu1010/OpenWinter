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
        best = Math.Max(best, Rows(w, c, Table));
        return Math.Max(0, best - Breached(c));
    }

    /// <summary>The best of a resistance table's rows the creature fits (Feat Race Class MinLevel Value PerLevel); 0 for none.
    /// Shared with fork_spellres (<see cref="ForkSpellResTable"/>).</summary>
    internal static int Rows(World w, Creature c, string table)
    {
        int best = 0;
        var t = w.Resources.TwoDA(table);
        for (int i = 0; i < t.RowCount; i++)
        {
            int feat = t.GetInt(i, "Feat", -1), race = t.GetInt(i, "Race", -1), cls = t.GetInt(i, "Class", -1);
            if (feat < 0 && race < 0 && cls < 0) continue;
            if (feat >= 0 && !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            if (race >= 0 && !c.CountsAsRace(race)) continue;
            if (cls >= 0 && CreatureRules.ClassLevel(c, cls) < Math.Max(1, t.GetInt(i, "MinLevel", 1))) continue;
            int levels = cls >= 0 ? CreatureRules.ClassLevel(c, cls) : c.Classes.Sum(k => k.Level);
            // PerHD: that much more for each hit die (class levels less those of a monster class that give none)
            best = Math.Max(best, t.GetInt(i, "Value", 0) + t.GetInt(i, "PerLevel", 0) * levels + t.GetInt(i, "PerHD", 0) * ForkMonsterClass.HitDice(w, c));
        }
        return best;
    }
}

/// <summary>
/// Spell resistance from a table (request 470 item 2): fork_spellres.2da, the same columns as fork_powerres (Feat, Race,
/// Class with MinLevel, Value, PerLevel: that much more for each level in Class, or in all when no Class is named), the
/// best row the creature fits. A pureblood yuan-ti's 14 + class levels, a githyanki's 5 + hit dice. Tabletop rules only;
/// the classic rules keep the PRC's fixed spell resistance feats. It is one more source in CreatureRules.SpellResistance
/// (the best of all counts, then Spell Resistance Decrease effects wear it).
/// </summary>
public static class ForkSpellResTable
{
    public const string Table = "fork_spellres";

    public static int Value(World w, Creature c) => ForkPowerResistance.On(w) ? ForkPowerResistance.Rows(w, c, Table) : 0;
}
