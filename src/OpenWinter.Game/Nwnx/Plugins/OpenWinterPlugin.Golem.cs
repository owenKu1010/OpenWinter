using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Golems (requests 438 and 440): the phylactery golem's spells.</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>Grisgol (push the creature; pops how many spell-like abilities its OW_GRISGOL_SPELLS added: call it after setting that string on a made golem).</summary>
    [NwnxFunc("OpenWinter", "Grisgol")]
    static void GrisgolCall(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkGrisgol.Prepare(n.World, c) : 0);

    /// <summary>Disassemble (push the creature, then 1 to fall into a heap or 0 to get up; pops 1 done, 0 cannot, -1 already used today, -5 classic rules): the rope golem's heap (request 440).</summary>
    [NwnxFunc("OpenWinter", "Disassemble")]
    static void DisassembleCall(NwnxCall n)
    {
        bool heap = n.PopInt() != 0;
        var c = n.PopObject<Creature>();
        if (c == null) { n.Push(0); return; }
        var golems = n.World.System<Combat.ForkGolems>();
        n.Push(heap ? golems.Disassemble(c) : golems.Assemble(c) ? Combat.ForkGolems.Done : Combat.ForkGolems.Not);
    }
}
