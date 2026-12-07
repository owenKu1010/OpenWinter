using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Creatures on fire (request 424, <see cref="ForkBurning"/>; tabletop rules).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>Ignite (push the creature, the rounds, then the one that lit it, invalid for none, and optionally the dice, their sides and the difficulty to put it out (request 714); pops 1 burning, 0 cannot burn: dead, swimming, not a creature, 0 rounds, -5 classic rules).</summary>
    [NwnxFunc("OpenWinter", "Ignite")]
    static void Ignite(NwnxCall n)
    {
        int dice = 1, sides = 6, dc = 0;
        if (n.Args.Count >= 6) { dc = n.PopInt(); sides = n.PopInt(); dice = n.PopInt(); }
        var source = n.PopObject<GameObject>();
        int rounds = n.PopInt();
        var c = n.PopObject<Creature>();
        n.Push(c == null ? ForkBurning.NotApplicable : !ForkRaceGaps.Tabletop(n.World) ? ForkBurning.Classic : n.World.System<ForkBurning>().Ignite(c, rounds, source, dice, sides, dc) ? ForkBurning.Done : ForkBurning.NotApplicable);
    }

    /// <summary>Extinguish (push the creature, then 1 to make it spend its action (and save, for a fire with a difficulty), 0 to put it out for free; pops 1 put out, 3 the save failed, 2 was not burning, -1 no move action left, 0 not a creature, -5 classic rules).</summary>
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
