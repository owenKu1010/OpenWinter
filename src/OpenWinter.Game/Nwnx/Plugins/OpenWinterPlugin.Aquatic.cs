using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Ink clouds and jets of swimmers (requests 374 and 375, <see cref="ForkAquatic"/>; tabletop rules).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>InkCloud (push the creature; pops 1 let out, 0 not a creature or it has no OW_INK_CLOUD, -1 not in water, -2 already today, -5 classic rules).</summary>
    [NwnxFunc("OpenWinter", "InkCloud")]
    static void InkCloud(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkAquatic.Ink(n.World, c) : ForkAquatic.NotApplicable);

    /// <summary>Jet (push the creature, then what it shoots away from, invalid for backwards; pops 1 gone, 0 not a creature or no OW_JET_FT, -1 not in water, -2 within a minute of the last, -5 classic rules).</summary>
    [NwnxFunc("OpenWinter", "Jet")]
    static void Jet(NwnxCall n)
    {
        var from = n.PopObject<GameObject>();
        n.Push(n.PopObject<Creature>() is { } c ? ForkAquatic.Jet(n.World, c, from) : ForkAquatic.NotApplicable);
    }

    /// <summary>Stampede (push the creature, then what scared it, invalid for the nearest enemy; pops how many of the herd ran, 0 not a herd member, -5 classic rules; request 384).</summary>
    [NwnxFunc("OpenWinter", "Stampede")]
    static void Stampede(NwnxCall n)
    {
        var from = n.PopObject<GameObject>();
        n.Push(n.PopObject<Creature>() is { } c ? ForkAquatic.Stampede(n.World, c, from) : ForkAquatic.NotApplicable);
    }
}
