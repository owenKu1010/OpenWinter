using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 643 item 1 (Quicken Breath, Draconomicon p.73), tabletop rules only. A spell marked a breath weapon (spells.2da
/// <see cref="Column"/> 1) is a swift action for a caster with the integer local <see cref="On"/> set, from its feat and
/// as a cast alike; not while <see cref="Maximize"/> (PRC8's Maximize Breath) is also set. The extra recharge rounds are the script's.
/// </summary>
public static class ForkQuickBreath
{
    public const string Column = "ForkBreath", On = "ZH_QUICKEN_BREATH", Maximize = "MaximizeBreath";

    public static bool Applies(World w, Creature c, int spell) =>
        spell >= 0 && c.Locals.Ints.GetValueOrDefault(On) != 0 && c.Locals.Ints.GetValueOrDefault(Maximize) == 0
        && Combat.ForkClassRules.Pnp(w) && SpellTable.Table(w).GetInt(spell, Column, 0) != 0;
}
