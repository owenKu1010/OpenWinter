using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>The water elemental's whirlpool (request 424, <see cref="ForkVortex"/>; tabletop rules).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>Vortex (push the creature, then 1 to become a whirlpool, 0 to take its own shape again; pops 1 done, 2 already one, 0 no OW_VORTEX or not a creature, -1 not under water, -2 used in the last 10 minutes, -5 classic rules).</summary>
    [NwnxFunc("OpenWinter", "Vortex")]
    static void Vortex(NwnxCall n)
    {
        bool on = n.PopInt() != 0;
        var c = n.PopObject<Creature>();
        if (c == null) { n.Push(ForkVortex.NotApplicable); return; }
        var v = n.World.System<ForkVortex>();
        n.Push(on ? v.Become(c) : !ForkRaceGaps.Tabletop(n.World) ? ForkVortex.Classic : v.Leave(c) ? ForkVortex.Done : ForkVortex.NotApplicable);
    }

    /// <summary>VortexRelease (push the elemental, then the creature it lets go, invalid for all; pops how many went free).</summary>
    [NwnxFunc("OpenWinter", "VortexRelease")]
    static void VortexRelease(NwnxCall n)
    {
        var victim = n.PopObject<Creature>();
        var e = n.PopObject<Creature>();
        n.Push(e == null ? 0 : n.World.System<ForkVortex>().Release(e, victim));
    }

    /// <summary>VortexHolder (push the creature; pops the elemental whose whirlpool holds it, invalid for none).</summary>
    [NwnxFunc("OpenWinter", "VortexHolder")]
    static void VortexHolder(NwnxCall n)
    {
        var c = n.PopObject<Creature>();
        n.PushObject(c == null ? GameObject.InvalidId : n.World.System<ForkVortex>().HolderOf(c)?.Id ?? GameObject.InvalidId);
    }
}
