using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Lava and magma (OW_LAVA, DMG p.304, under "cold and heat"): 1 is touching it or its spray, 2d6 fire damage each round;
/// 2 is being in it, 20d6 each round. Resistance and immunity to fire count. Those who fly or float above it take nothing.
/// </summary>
public sealed partial class ForkWeatherSystem
{
    public const string LavaLocal = "OW_LAVA";
    readonly Dictionary<uint, double> _lava = new();

    void Lava(Creature c, double seconds)
    {
        int kind = Mark(c, LavaLocal);
        if (kind == 0 || CreatureRules.IsFlying(c) || ForkGravity.Floats(_world, c))
        {
            _lava.Remove(c.Id);
            return;
        }
        double since = _lava.GetValueOrDefault(c.Id) + seconds;
        if (since < Round) { _lava[c.Id] = since; return; }
        _lava[c.Id] = 0;
        int total = 0;
        for (int i = kind >= 2 ? 20 : 2; i > 0; i--) total += Dice(6);
        Tell(c, kind >= 2 ? "The lava burns you!" : "The lava scorches you!");
        Harm(c, false, total);
    }
}
