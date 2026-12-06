using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Ability damage healing by itself (3.5: a point of each damaged ability a day; twice as quick where natural healing is, as in the Rod of Security's
/// paradise). The engine's ability damage is a lasting EffectAbilityDecrease; the ones this takes off are those of a creature that are lasting, not
/// hidden or innate and not tagged <see cref="DrainTag"/> (drain, which doesn't heal by itself), the oldest first.
/// </summary>
public static class ForkAbilityRecovery
{
    /// <summary>The tag of a decrease that is drain and not damage.</summary>
    public const string DrainTag = "OW_DRAIN";

    /// <summary>Heals up to <paramref name="points"/> of damage on each of the six abilities; returns the points healed in all.</summary>
    public static int Recover(World w, Creature c, int points)
    {
        if (points <= 0 || c.IsDestroyed) return 0;
        int healed = 0;
        var effects = w.System<EffectSystem>();
        for (int ability = 0; ability < 6; ability++)
        {
            int left = points;
            foreach (var e in c.Effects.Where(e => e.Type == NwRules.EffectAbilityDecrease && e.Ints[0] == ability && e.DurationType == Inventory.ItemRules.DurationPermanent
                         && !e.Hidden && !e.Innate && e.Tag != DrainTag && e.Ints[1] > 0).OrderBy(e => e.UniqueId).ToList())
            {
                if (left <= 0) break;
                int take = Math.Min(left, e.Ints[1]);
                left -= take; healed += take;
                if (take >= e.Ints[1]) effects.Remove(c, e);
                else e.Ints[1] -= take;
            }
        }
        if (healed > 0)
        {
            CreatureRules.SyncHitPoints(w, c);
            w.MarkChanged(c);
            w.Output?.SendMessage(c, "Your ability damage is healing.");
        }
        return healed;
    }
}
