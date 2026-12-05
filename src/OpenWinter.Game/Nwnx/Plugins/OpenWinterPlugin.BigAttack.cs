using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>The crush and the tail sweep of the biggest creatures (request 409, <see cref="ForkBigAttacks"/>; tabletop rules).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>BigAttack (push the creature, then "crush" or "sweep"; pops how many enemies were caught, 0 not a creature or it has no such attack or none was near, -5 classic rules).</summary>
    [NwnxFunc("OpenWinter", "BigAttack")]
    static void BigAttack(NwnxCall n)
    {
        string kind = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? ForkBigAttacks.Use(n.World, c, kind) : ForkBigAttacks.None);
    }
}
