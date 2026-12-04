using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What the character sheet lists under "protections": the permanent resistances, damage reduction, immunities and
/// regeneration on a creature (templates, race and feat effects; not spell buffs), and the names of its templates.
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

        var resists = new SortedDictionary<string, int>();
        foreach (var e in c.Effects.Where(e => e.Type == k.DamageResistance && Permanent(e, k)))
            foreach (var t in DamageTypes.Where(t => (e.Ints[0] & t.Bit) != 0))
                resists[t.Key] = Math.Max(resists.GetValueOrDefault(t.Key), e.Ints[1]);

        var reductions = c.Effects.Where(e => e.Type == k.DamageReduction && Permanent(e, k))
            .Select(e => new { amount = e.Ints[0], bypass = e.Strings.Length > ForkReduction.BypassString ? e.Strings[ForkReduction.BypassString] : "" })
            .OrderByDescending(r => r.amount).ToArray();

        var immune = new SortedSet<string>();
        foreach (var e in c.Effects.Where(e => e.Type == k.Immunity && Permanent(e, k)))
            if (ImmunityNames.TryGetValue(e.Ints[0], out var n)) immune.Add(n);

        var damageImmune = new SortedDictionary<string, int>();
        foreach (var e in c.Effects.Where(e => e.Type == k.DamageImmunityIncrease && Permanent(e, k)))
            foreach (var t in DamageTypes.Where(t => (e.Ints[0] & t.Bit) != 0))
                damageImmune[t.Key] = Math.Max(damageImmune.GetValueOrDefault(t.Key), e.Ints[1]);

        int regen = c.Effects.Where(e => e.Type == k.Regenerate && Permanent(e, k)).Select(e => e.Ints[0]).DefaultIfEmpty(0).Max();

        var templates = ForkTemplates.Of(c)
            .Select(l => new { label = l, name = ForkTemplates.Row(w, l) is var row and >= 0 ? ForkTemplates.Name(w, row) : l }).ToArray();

        return new
        {
            resists = resists.Select(r => new { type = r.Key, amount = r.Value }).ToArray(),
            reductions,
            immunities = immune.ToArray(),
            damageImmunities = damageImmune.Select(r => new { type = r.Key, percent = r.Value }).ToArray(),
            regen,
            templates,
        };
    }
}
