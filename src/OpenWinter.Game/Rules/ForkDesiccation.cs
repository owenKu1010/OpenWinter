using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Desiccation damage (Sandstorm, a fork addition): lethal damage that drying out deals, kept apart so that what cures
/// only it (hydrate) knows how much there is. Ordinary healing heals it as well: what is kept is never more than the
/// hit points the creature is missing. Scripts deal it with <see cref="Deal"/> and cure it with <see cref="Cure"/>.
/// </summary>
public static class ForkDesiccation
{
    /// <summary>A local int on the creature: the desiccation damage it has.</summary>
    public const string Local = "OW_DESICCATION";
    const int DamageMagical = 8;

    /// <summary>The desiccation damage the creature has now.</summary>
    public static int Of(World w, Creature c)
    {
        int kept = c.Locals.Ints.GetValueOrDefault(Local);
        if (kept <= 0) return 0;
        int missing = Math.Max(0, HitPoints.Maximum(c) - HitPoints.Current(c));
        if (kept > missing) Set(c, kept = missing);
        return kept;
    }

    /// <summary>Deals desiccation damage (no resistance, immunity or reduction stops it). Returns the hit points lost.</summary>
    public static int Deal(World w, Creature c, uint damager, int amount)
    {
        if (amount <= 0) return 0;
        int before = Of(w, c);
        int lost = HitPoints.Damage(w, c, damager, new Dictionary<int, int> { [DamageMagical] = amount }, ignoreReductions: true);
        if (lost > 0) Set(c, before + lost);
        return lost;
    }

    /// <summary>Cures up to so much desiccation damage and no other. Returns the hit points restored.</summary>
    public static int Cure(World w, Creature c, int amount)
    {
        int kept = Of(w, c);
        int healed = HitPoints.Heal(w, c, Math.Min(kept, amount));
        Set(c, kept - healed);
        return healed;
    }

    static void Set(Creature c, int value)
    {
        if (value > 0) c.Locals.Ints[Local] = value; else c.Locals.Ints.Remove(Local);
        c.Locals.Touch(Local);
    }
}
