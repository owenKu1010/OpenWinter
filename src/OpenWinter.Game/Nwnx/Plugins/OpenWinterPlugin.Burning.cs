using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Creatures on fire (request 424, <see cref="ForkBurning"/>; tabletop rules).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>Ignite (push the creature, the rounds, then the one that lit it, invalid for none; pops 1 burning, 0 cannot burn: dead, swimming, not a creature, 0 rounds, -5 classic rules).</summary>
    [NwnxFunc("OpenWinter", "Ignite")]
    static void Ignite(NwnxCall n)
    {
        var source = n.PopObject<GameObject>();
        int rounds = n.PopInt();
        var c = n.PopObject<Creature>();
        n.Push(c == null ? ForkBurning.NotApplicable : !ForkRaceGaps.Tabletop(n.World) ? ForkBurning.Classic : n.World.System<ForkBurning>().Ignite(c, rounds, source) ? ForkBurning.Done : ForkBurning.NotApplicable);
    }

    /// <summary>Extinguish (push the creature, then 1 to make it spend a move action, 0 to put it out for free; pops 1 put out, 2 was not burning, -1 no move action left, 0 not a creature, -5 classic rules).</summary>
    [NwnxFunc("OpenWinter", "Extinguish")]
    static void Extinguish(NwnxCall n)
    {
        bool spend = n.PopInt() != 0;
        var c = n.PopObject<Creature>();
        if (c == null) { n.Push(ForkBurning.NotApplicable); return; }
        var fire = n.World.System<ForkBurning>();
        n.Push(!ForkRaceGaps.Tabletop(n.World) ? ForkBurning.Classic : spend ? fire.Douse(c) : fire.Extinguish(c) ? ForkBurning.Done : ForkBurning.NotBurning);
    }
}
