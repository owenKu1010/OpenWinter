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
/// Request 450: fork_sneak's optional columns Vs (a comma list of racialtypes rows: the row's DiceDiv, Energy, Per, Ranged and Melee count only against
/// a target of those races, empty = every target; Immune is a race list by itself), Per (points of damage for each sneak die instead of rolling it:
/// "2" is a holy stalker's "2 points of positive energy a die"; the death attack dice are still rolled) and Ranged / Melee (dice added to a ranged or
/// to a melee sneak attack, Melee usually negative: the halfling's extra ranged sneak die; it never goes below one die while there were any).
/// </summary>
public static class ForkSneak
{
    static bool Has(World w, Creature c, int feat) => feat >= 0 && CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    public static int Type(string name) => name.Trim().ToLowerInvariant() switch
    {
        "acid" => CombatK.DamageAcid, "cold" => CombatK.DamageCold, "divine" => CombatK.DamageDivine,
        "electrical" or "electricity" => CombatK.DamageElectrical, "fire" => CombatK.DamageFire, "negative" => CombatK.DamageNegative,
        "positive" => CombatK.DamagePositive, "sonic" => CombatK.DamageSonic, "magical" => CombatK.DamageMagical, _ => 0,
    };

    static IEnumerable<int> Races(string list)
    {
        foreach (var r in list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (int.TryParse(r, out int race)) yield return race;
    }

    /// <summary>The dice divisor, damage type (0 = the blow's own) and race rows given up as immune, from the attacker's feats; Vs rows count when the target is of their races (no target: only the rows without Vs).</summary>
    public static (int Div, int Type, HashSet<int>? Immune) Of(World w, Creature c, GameObject? target = null)
    {
        var all = All(w, c, target);
        return (all.Div, all.Type, all.Immune);
    }

    /// <summary>Everything the feats change in a sneak attack on this target.</summary>
    public static (int Div, int Type, HashSet<int>? Immune, int Per, int Ranged, int Melee) All(World w, Creature c, GameObject? target)
    {
        var t = w.Resources.TwoDA("fork_sneak");
        int div = 1, type = 0, per = 0, ranged = 0, melee = 0; HashSet<int>? immune = null;
        for (int i = 0; i < t.RowCount; i++)
        {
            if (!Has(w, c, t.GetInt(i, "Feat", -1))) continue;
            if (!SelfHolds(c, t.Get(i, "Self"))) continue;
            foreach (var race in Races(t.Get(i, "Immune"))) (immune ??= []).Add(race);
            if (t.Get(i, "Vs") is { Length: > 0 } vs && vs != "****" && (target is not Creature tc || !Races(vs).Contains(tc.Race))) continue;
            div = Math.Max(div, t.GetInt(i, "DiceDiv", 1));
            if (type == 0) type = Type(t.Get(i, "Energy"));
            per = Math.Max(per, t.GetInt(i, "Per"));
            ranged += t.GetInt(i, "Ranged"); melee += t.GetInt(i, "Melee");
        }
        return (div, type, immune, per, ranged, melee);
    }

    /// <summary>fork_sneak's optional Self (request 450): a comma list of what the holder's own alignment must be (Good Evil Lawful Chaotic, or Not before one: NotEvil); empty = any.</summary>
    static bool SelfHolds(Creature c, string list)
    {
        foreach (var raw in list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (raw == "****") continue;
            bool not = raw.StartsWith("Not", StringComparison.OrdinalIgnoreCase);
            string name = not ? raw[3..] : raw;
            int align = name.ToLowerInvariant() switch { "good" => NwRules.AlignGood, "evil" => NwRules.AlignEvil, "lawful" => NwRules.AlignLawful, "chaotic" => NwRules.AlignChaotic, _ => -1 };
            if (align < 0) continue;
            if (CombatSystem.OfAlignment(c, align) == not) return false;
        }
        return true;
    }

    /// <summary>Sneak dice after the feats' division.</summary>
    public static int Dice(World w, Creature c, int dice, GameObject? target = null, bool ranged = false)
    {
        if (dice <= 0 || !ForkClassRules.Pnp(w)) return dice;
        var all = All(w, c, target);
        int adjusted = Math.Max(1, dice + (ranged ? all.Ranged : all.Melee));
        return Math.Max(1, adjusted / Math.Max(1, all.Div));
    }

    /// <summary>Points of damage a sneak die is worth when the feat fixes it (0: roll d6).</summary>
    public static int PerDie(World w, Creature c, GameObject? target) => ForkClassRules.Pnp(w) ? All(w, c, target).Per : 0;

    /// <summary>Whether the attacker's feats set the target's racial immunity to sneak attacks aside.</summary>
    public static bool Overrides(World w, Creature attacker, GameObject target) =>
        target is Creature t && ForkClassRules.Pnp(w) && Of(w, attacker, target).Immune is { } set && set.Contains(t.Race);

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
