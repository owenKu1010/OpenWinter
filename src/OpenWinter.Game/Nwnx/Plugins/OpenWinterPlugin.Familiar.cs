using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Choices for a master's familiar (request 108, fork_familiar.2da).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>FamiliarPick (push master, row, on; pops 1 done, 2 classic rules, 3 not offered, 4 group full, -1 not a creature).</summary>
    [NwnxFunc("OpenWinter", "FamiliarPick")]
    static void FamiliarPick(NwnxCall n)
    {
        bool on = n.PopInt() != 0;
        int row = n.PopInt();
        var c = n.PopObject<Creature>();
        n.Push(c == null ? ForkFamiliar.NotCreature : ForkFamiliar.Pick(n.World, c, row, on));
    }

    /// <summary>FamiliarOption (push master, index; pops the row of the index-th choice open to it, -1 past the last).</summary>
    [NwnxFunc("OpenWinter", "FamiliarOption")]
    static void FamiliarOption(NwnxCall n)
    {
        int index = n.PopInt();
        var c = n.PopObject<Creature>();
        var options = c == null ? new List<int>() : ForkFamiliar.Options(n.World, c);
        n.Push(index >= 0 && index < options.Count ? options[index] : -1);
    }

    /// <summary>FamiliarPicks (push master, group; pops how many of the group it may pick; with group 0 or less, its familiar's level).</summary>
    [NwnxFunc("OpenWinter", "FamiliarPicks")]
    static void FamiliarPicks(NwnxCall n)
    {
        int group = n.PopInt();
        var c = n.PopObject<Creature>();
        n.Push(c == null ? 0 : group > 0 ? ForkFamiliar.Allowed(n.World, c, group) : ForkFamiliar.Level(n.World, c));
    }
}
