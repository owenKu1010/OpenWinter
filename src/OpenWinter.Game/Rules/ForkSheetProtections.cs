using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What the character sheet lists under "protections": the resistances, damage reduction, immunities and
/// regeneration on a creature (permanent ones from templates, race and feats, and temporary ones from spells, marked apart), and the names of its templates.
/// </summary>
public static class ForkSheetProtections
{
    // DAMAGE_TYPE_* bits and the English keys the client translates.
    static readonly (int Bit, string Key)[] DamageTypes =
    [
        (1, "Bludgeoning"), (2, "Piercing"), (4, "Slashing"), (8, "Magical"), (16, "Acid"), (32, "Cold"),
        (64, "Divine"), (128, "Electrical"), (256, "Fire"), (512, "Negative energy"), (1024, "Positive energy"), (2048, "Sonic"),
    ];

    static readonly Dictionary<int, string> ImmunityNames = new()
    {
        [NwRules.ImmunityMind] = "Mind-affecting", [NwRules.ImmunityPoison] = "Poison",
        [NwRules.ImmunityDisease] = "Disease", [NwRules.ImmunityFear] = "Fear",
        [NwRules.ImmunityParalysis] = "Paralysis", [NwRules.ImmunitySleep] = "Sleep",
        [NwRules.ImmunityEntangle] = "Entangle", [NwRules.ImmunityKnockdown] = "Knockdown",
        [NwRules.ImmunityNegativeLevel] = "Negative levels", [NwRules.ImmunitySneakAttack] = "Sneak attack",
        [NwRules.ImmunityCriticalHit] = "Critical hits", [NwRules.ImmunityDeath] = "Death effects",
        [NwRules.ImmunityAbilityDecrease] = "Ability damage",
    };

    static string Types(int mask) => string.Join(" / ", DamageTypes.Where(t => (mask & t.Bit) != 0).Select(t => t.Key));

    public static object Of(World w, Creature c)
    {
        var k = EffectConstants.Of(w);
        static bool Permanent(Effect e, EffectConstants k) => e.DurationType == k.Permanent;

        // Permanent (template, race, feat) and temporary (spell) effects are listed apart; the same kind takes the highest, as combat does.
        bool Temp(Effect e) => e.DurationType != k.Permanent;
        double now = w.Time;
        int Left(Effect e) => Temp(e) ? (int)Math.Ceiling(Math.Max(0, e.ExpiresAt - now)) : 0;   // seconds; 0 for a permanent one
        var resists = new SortedDictionary<(string Type, bool Temp), int>();
        var resistLeft = new Dictionary<(string, bool), int>();
        foreach (var e in c.Effects.Where(e => e.Type == k.DamageResistance))
            foreach (var t in DamageTypes.Where(t => (e.Ints[0] & t.Bit) != 0))
                { resists[(t.Key, Temp(e))] = Math.Max(resists.GetValueOrDefault((t.Key, Temp(e))), e.Ints[1]); resistLeft[(t.Key, Temp(e))] = Math.Max(resistLeft.GetValueOrDefault((t.Key, Temp(e))), Left(e)); }

        // pool: what a stoneskin-like effect has left to soak (0 = unlimited).
        var reductions = c.Effects.Where(e => e.Type == k.DamageReduction)
            .Select(e => new { amount = e.Ints[0], bypass = e.Strings.Length > ForkReduction.BypassString ? e.Strings[ForkReduction.BypassString] : "", pool = e.Ints.Length > 2 ? e.Ints[2] : 0, temp = Temp(e), left = Left(e) })
            .OrderBy(r => r.temp).ThenByDescending(r => r.amount).ToArray();

        var immune = new SortedDictionary<(string Name, bool Temp), int>();
        foreach (var e in c.Effects.Where(e => e.Type == k.Immunity))
            if (ImmunityNames.TryGetValue(e.Ints[0], out var n)) immune[(n, Temp(e))] = Math.Max(immune.GetValueOrDefault((n, Temp(e))), Left(e));

        var damageImmune = new SortedDictionary<(string Type, bool Temp), int>();
        var damageLeft = new Dictionary<(string, bool), int>();
        foreach (var e in c.Effects.Where(e => e.Type == k.DamageImmunityIncrease))
            foreach (var t in DamageTypes.Where(t => (e.Ints[0] & t.Bit) != 0))
                { damageImmune[(t.Key, Temp(e))] = Math.Max(damageImmune.GetValueOrDefault((t.Key, Temp(e))), e.Ints[1]); damageLeft[(t.Key, Temp(e))] = Math.Max(damageLeft.GetValueOrDefault((t.Key, Temp(e))), Left(e)); }

        int regen = c.Effects.Where(e => e.Type == k.Regenerate && !Temp(e)).Select(e => e.Ints[0]).DefaultIfEmpty(0).Max();

        var templates = ForkTemplates.Of(c)
            .Select(l => new { label = l, name = ForkTemplates.Row(w, l) is var row and >= 0 ? ForkTemplates.Name(w, row) : l }).ToArray();

        return new
        {
            resists = resists.Select(r => new { type = r.Key.Type, amount = r.Value, temp = r.Key.Temp, left = resistLeft[r.Key] }).ToArray(),
            reductions,
            immunities = immune.Select(i => new { name = i.Key.Name, temp = i.Key.Temp, left = i.Value }).ToArray(),
            damageImmunities = damageImmune.Select(r => new { type = r.Key.Type, percent = r.Value, temp = r.Key.Temp, left = damageLeft[r.Key] }).ToArray(),
            regen,
            templates,
        };
    }
}
