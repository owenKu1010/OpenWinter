using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Request 380 ③, tabletop rules only. fork_sneak.2da (Feat, DiceDiv, Energy, Immune): a feat that bends the holder's sneak
/// attack (a variant race's "sneak attack of positive energy, half the dice, also hurts the undead"): DiceDiv divides the
/// dice (rounded down, at least one while there were any; the best of several feats), Energy is a damage type name
/// (Acid Cold Fire Electrical Sonic Positive Negative Divine Magical) the sneak damage is dealt as, Immune a comma list of
/// racialtypes rows whose usual immunity to sneak attacks (undead, constructs, critical-hit immunity) is set aside for
/// this holder (a plot creature or an explicit sneak attack immunity still holds).
/// fork_feat_ward.2da (Feat, Kind, Percent): the owner ignores SNEAK or CRIT hits Percent in a hundred (percents of the
/// owner's feats add up), rolled once per blow that hit, like fortification.
/// </summary>
public static class ForkSneak
{
    static bool Has(World w, Creature c, int feat) => feat >= 0 && CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    static int Type(string name) => name.Trim().ToLowerInvariant() switch
    {
        "acid" => CombatK.DamageAcid, "cold" => CombatK.DamageCold, "divine" => CombatK.DamageDivine,
        "electrical" or "electricity" => CombatK.DamageElectrical, "fire" => CombatK.DamageFire, "negative" => CombatK.DamageNegative,
        "positive" => CombatK.DamagePositive, "sonic" => CombatK.DamageSonic, "magical" => CombatK.DamageMagical, _ => 0,
    };

    /// <summary>The dice divisor, damage type (0 = the blow's own) and race rows given up as immune, from the attacker's feats.</summary>
    public static (int Div, int Type, HashSet<int>? Immune) Of(World w, Creature c)
    {
        var t = w.Resources.TwoDA("fork_sneak");
        int div = 1, type = 0; HashSet<int>? immune = null;
        for (int i = 0; i < t.RowCount; i++)
        {
            if (!Has(w, c, t.GetInt(i, "Feat", -1))) continue;
            div = Math.Max(div, t.GetInt(i, "DiceDiv", 1));
            if (type == 0) type = Type(t.Get(i, "Energy"));
            foreach (var r in t.Get(i, "Immune").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (int.TryParse(r, out int race)) (immune ??= []).Add(race);
        }
        return (div, type, immune);
    }

    /// <summary>Sneak dice after the feats' division.</summary>
    public static int Dice(World w, Creature c, int dice)
    {
        if (dice <= 0 || !ForkClassRules.Pnp(w)) return dice;
        return Math.Max(1, dice / Math.Max(1, Of(w, c).Div));
    }

    /// <summary>Whether the attacker's feats set the target's racial immunity to sneak attacks aside.</summary>
    public static bool Overrides(World w, Creature attacker, GameObject target) =>
        target is Creature t && ForkClassRules.Pnp(w) && Of(w, attacker).Immune is { } set && set.Contains(t.Race);

    /// <summary>The percent chance (0-100) that the creature ignores a SNEAK or CRIT hit.</summary>
    public static int Ward(World w, Creature c, string kind)
    {
        var t = w.Resources.TwoDA("fork_feat_ward");
        int pct = 0;
        for (int i = 0; i < t.RowCount; i++)
            if (t.Get(i, "Kind").Equals(kind, StringComparison.OrdinalIgnoreCase) && Has(w, c, t.GetInt(i, "Feat", -1))) pct += t.GetInt(i, "Percent");
        return Math.Min(100, pct);
    }
}
