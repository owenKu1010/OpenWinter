using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Ferocity (request 341; MM boar, half-orc): the creature local int OW_FEROCITY = 1, tabletop rules only. At 0 or fewer hit
/// points it is not dying: it stays on its feet and acts as ever (no lying down, no lost actions), until it reaches its
/// death threshold (-10, or the player limit) and dies as any creature does. A creature without the local is unchanged,
/// and nothing changes under classic rules.
/// </summary>
public static class ForkFerocity
{
    public const string Local = "OW_FEROCITY";

    public static bool Fights(World w, Creature c) =>
        c.Locals.Ints.GetValueOrDefault(Local) == 1 && Combat.ForkClassRules.Pnp(w) || ForkConstruct.Disabled(w, c);   // request 485: a living construct at 0 is disabled, up
}
