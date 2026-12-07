using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 732, regeneration by the book (SRD / MM glossary; tabletop rules only). A creature with the int local OW_REGEN = N takes
/// all damage as nonlethal, except the kinds its string local OW_REGEN_BYPASS names, and loses N points of nonlethal damage each
/// round. Names are joined by ';' or ',': energy types (Fire, Acid, Cold, Electrical, Sonic, Positive, Negative, Divine, Magical)
/// stay lethal on their own part of a blow; what a weapon counts as (Silver, ColdIron, Good, Evil, Lawful, Chaotic, Adamantine,
/// Magic, Epic) keeps its physical damage lethal. A creature immune to nonlethal damage takes damage as usual.
/// </summary>
public static class ForkRegeneration
{
    public const string Local = "OW_REGEN";
    public const string BypassLocal = "OW_REGEN_BYPASS";

    public static int Of(World w, Creature c) => ForkClassRules.Pnp(w) ? Math.Max(0, c.Locals.Ints.GetValueOrDefault(Local)) : 0;

    /// <summary>How much of a blow's damage is nonlethal to this creature.</summary>
    public static int Nonlethal(World w, Creature c, IReadOnlyDictionary<int, int> dealt, BlowTraits? traits)
    {
        if (Of(w, c) <= 0 || ForkUndeadTraits.Has(c, ForkUndeadTraits.NonlethalDamage)) return 0;
        int energy = 0;
        bool weapon = false;
        foreach (var name in c.Locals.Strings.GetValueOrDefault(BypassLocal, "").Split(new[] { ';', ',', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (ForkBonuses.DamageTypes.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { Name: not null } typed) energy |= typed.Type;
            else if (traits is { } have && ReductionBypass.Parse(name) is { } needed && needed.OvercomeBy(have)) weapon = true;
        int soft = 0;
        foreach (var (type, amount) in dealt)
        {
            if (amount <= 0) continue;
            bool physical = type == HitPoints.BaseWeaponDamage || (type & HitPoints.PhysicalTypes) != 0;
            if (physical ? !weapon : (type & energy) == 0) soft += amount;
        }
        return soft;
    }

    /// <summary>Once a round: N points of nonlethal damage go.</summary>
    public static void Round(World w, Creature c)
    {
        if (Of(w, c) is > 0 and var n && Rules.Nonlethal.Of(c) > 0) { Rules.Nonlethal.Reduce(w, c, n); w.MarkChanged(c); }
    }
}
