using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Golems (requests 438 and 440): the phylactery golem's spells.</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>Grisgol (push the creature; pops how many spell-like abilities its OW_GRISGOL_SPELLS added: call it after setting that string on a made golem).</summary>
    [NwnxFunc("OpenWinter", "Grisgol")]
    static void GrisgolCall(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkGrisgol.Prepare(n.World, c) : 0);
}
