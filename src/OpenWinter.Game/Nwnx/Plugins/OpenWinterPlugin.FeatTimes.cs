using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Nwnx.Plugins;

public static partial class OpenWinterPlugin
{
    /// <summary>FeatTimes (request 699): push the creature, the feat; pops how many times it has it.</summary>
    [NwnxFunc("OpenWinter", "FeatTimes")]
    static void FeatTimes(NwnxCall n)
    {
        int feat = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkPickGroups.Times(c, feat) : 0);
    }
}
