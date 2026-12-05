using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 456 item 20: a dying creature made stable. The original can't stop a bleed by removing its effect (it ticks once more
/// and comes back), so a stable creature has them ended without that tick and refuses a new one that takes hit points, until it
/// is no longer dying (healed, risen or dead).
/// </summary>
public sealed partial class EffectSystem
{
    /// <summary>The creature's own number: non-zero while it is held stable.</summary>
    public const string StableLocal = "OW_STABLE";

    /// <summary>Is the creature dying and held stable.</summary>
    public static bool IsStable(Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(StableLocal) == 0) return false;
        if (c.IsDying && !c.IsDead) return true;
        c.Locals.Ints.Remove(StableLocal);   // healed, raised or dead: no longer held
        return false;
    }

    /// <summary>
    /// Makes a dying creature stop bleeding: its hit point changes when dying end silently and none that takes hit points lands
    /// until it is up. False when it is not dying.
    /// </summary>
    public bool Stabilize(Creature c)
    {
        if (c.IsDestroyed || c.IsDead || !c.IsDying) return false;
        var k = K;
        foreach (var e in c.Effects.Where(e => e.Type == k.HitPointChangeWhenDying && e.Floats[0] < 0).ToList()) EndSilently(c, e);
        _dyingDrain.Remove(c.Id);
        c.Locals.Ints[StableLocal] = 1;
        return true;
    }
}
