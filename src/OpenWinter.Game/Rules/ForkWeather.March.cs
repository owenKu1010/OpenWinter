using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Forced march (DMG p.164, fatigue rule): a creature that has walked more than eight hours since its last rest (the engine's
/// integer OW_WALKED_SECONDS, request 629) makes a Constitution check each further hour, DC 10 and 1 more for each one before,
/// or takes 1d6 nonlethal damage. The count of checks starts again when a rest clears the walked time.
/// </summary>
public sealed partial class ForkWeatherSystem
{
    public const string WalkedLocal = "OW_WALKED_SECONDS", MarchChecksLocal = "OW_MARCH_CHECKS";
    const int MarchFreeHours = 8, MarchDc = 10;

    void March(Creature c)
    {
        var ints = c.Locals.Ints;
        if (!_world.Pnp(PnpRule.Fatigue) || ForkFatigue.Tireless(_world, c) || !ints.TryGetValue(WalkedLocal, out int walked))
        {
            ints.Remove(MarchChecksLocal);
            return;
        }
        int hours = (int)(walked * 1000.0 / Math.Max(1, _world.Clock.HourMs));
        int owed = Math.Max(0, hours - MarchFreeHours);
        int done = ints.GetValueOrDefault(MarchChecksLocal);
        if (owed < done) done = 0;                                       // a rest cleared the walked time
        for (; done < owed && !c.IsDead; done++)
        {
            if (ConstitutionCheck(c, MarchDc + done)) continue;
            Tell(c, "The long march wears you out.");
            Nonlethal.Add(_world, c, Dice(6));
        }
        if (done == 0) ints.Remove(MarchChecksLocal); else ints[MarchChecksLocal] = done;
    }
}
