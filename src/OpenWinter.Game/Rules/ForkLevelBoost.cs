using System.Globalization;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A caster or manifester level raised for a while (a fork addition, request 212; Player's Handbook p.217, death knell:
/// "your effective caster level goes up by +1"). A script gives any effect the tag OW_CL_BONUS:n or OW_PSI_ML_BONUS:n
/// (TagEffect) for as long as the bonus lasts: while the creature has it, the spells it casts from its classes - or
/// the powers it manifests - are cast n levels higher. It ends with the effect: its duration, a dispel, a rest, death.
/// Of several such effects the highest bonus counts (the same spell twice doesn't stack), and every penalty.
/// What a level gives by itself - spells and power points a day, the highest level known - doesn't change: only the
/// level a spell or power is cast at, and so how many points a power may cost. Spells from items keep the item's level.
/// </summary>
public static class ForkLevelBoost
{
    public const string CasterTag = "OW_CL_BONUS", ManifesterTag = "OW_PSI_ML_BONUS";

    public static int Caster(Creature c) => Sum(c, CasterTag);
    public static int Manifester(Creature c) => Sum(c, ManifesterTag);

    static int Sum(Creature c, string tag)
    {
        int best = 0, penalties = 0;
        foreach (var e in c.Effects)
        {
            if (e.Tag is not { } t || t.Length <= tag.Length + 1 || t[tag.Length] != ':' || !t.StartsWith(tag, StringComparison.Ordinal)) continue;
            if (!int.TryParse(t.AsSpan(tag.Length + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n)) continue;
            if (n > 0) best = Math.Max(best, n);
            else penalties += n;
        }
        return best + penalties;
    }
}
