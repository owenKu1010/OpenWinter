using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Freedom of movement (request 563 item 15; PHB p.233 freedom of movement, XPH psionic freedom of movement, spell 14152): the creature moves normally under water
/// (no Swim check, no loss of speed, no going under) and automatically wins any grapple check to escape a grapple or a pin; nobody grapples or pins it, since it
/// automatically wins the check against. Held by the local int <see cref="Local"/> ≠ 0 (a script keeps it while the power lasts) or the effect of spell <see cref="PsionicSpell"/>.
/// Tabletop rules only (the grapple and swimming rules it works in are).
/// </summary>
public static class ForkFreeMove
{
    public const string Local = "OW_FREE_MOVE";
    public const int PsionicSpell = 14152;

    public static bool Has(World w, Creature c) =>
        c.Locals.Ints.GetValueOrDefault(Local) != 0 || (c.Effects.Count > 0 && EffectQueries.HasSpell(c, PsionicSpell));
}
