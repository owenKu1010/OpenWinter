using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Feats that run a script for as long as they are held (request 120).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>PassiveAgain (push a creature; its fork_passive.2da rows run again within a second; pops 1, or 2 not a creature).</summary>
    [NwnxFunc("OpenWinter", "PassiveAgain")]
    static void PassiveAgain(NwnxCall n)
    {
        if (n.PopObject<Creature>() is not { } c) { n.Push(2); return; }
        n.World.System<Rules.ForkPassive>().Again(c);
        n.Push(1);
    }
}
