using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Request 584: harvesting a dead dragon's parts (<see cref="ForkDragonParts"/>).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>HarvestDragon (push the dead dragon, then the harvester; pops the number of parts made, -1 not a dead dragon, -2 harvested already, -3 classic rules or no fork_dragonpart).</summary>
    [NwnxFunc("OpenWinter", "HarvestDragon")]
    static void HarvestDragon(NwnxCall n)
    {
        var harvester = n.PopObject<Creature>();
        var corpse = n.PopObject<Creature>();
        n.Push(corpse != null && harvester != null ? ForkDragonParts.Harvest(n.World, corpse, harvester) : ForkDragonParts.NotADragon);
    }
}
