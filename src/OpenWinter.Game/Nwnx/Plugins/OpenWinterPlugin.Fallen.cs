using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>A fallen class for scripts (request 420): the engine keeps the state, the script decides the fall and the atonement.</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>
    /// Fallen (push the creature, the classes.2da row, the flag: nonzero falls, 0 restores; pops 1 done, 2 refused - a fall
    /// needs levels in the class - -1 classic rules, -2 not a creature). See <see cref="ForkFallen"/>.
    /// </summary>
    [NwnxFunc("OpenWinter", "Fallen")]
    static void Fallen(NwnxCall n)
    {
        int flag = n.PopInt(), cls = n.PopInt();
        if (n.PopObject<Creature>() is not { } c) { n.Push(-2); return; }
        if (!ForkRaceGaps.Tabletop(n.World)) { n.Push(-1); return; }
        if (flag != 0 && CreatureRules.ClassLevel(c, cls) <= 0) { n.Push(2); return; }
        ForkFallen.Set(c, cls, flag != 0);
        n.Push(1);
    }

    /// <summary>FallenOf (push the creature and the classes.2da row; pops 1 fallen, 2 not, -1 classic rules, -2 not a creature).</summary>
    [NwnxFunc("OpenWinter", "FallenOf")]
    static void FallenOf(NwnxCall n)
    {
        int cls = n.PopInt();
        if (n.PopObject<Creature>() is not { } c) { n.Push(-2); return; }
        if (!ForkRaceGaps.Tabletop(n.World)) { n.Push(-1); return; }
        n.Push(ForkFallen.Is(n.World, c, cls) ? 1 : 2);
    }
}
