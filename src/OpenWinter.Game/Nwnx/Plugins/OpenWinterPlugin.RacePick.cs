using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

public static partial class OpenWinterPlugin
{
    /// <summary>
    /// RacePick (push the creature, the group, the feat (-1: finish the group); pops 1 done, 2 no such group or option, 3 the group
    /// is finished, 4 as many picked as allowed, 5 classic rules, 6 too few to finish): request 457, fork_race_choice.
    /// </summary>
    [NwnxFunc("OpenWinter", "RacePick")]
    static void RacePick(NwnxCall n)
    {
        int feat = n.PopInt();
        string group = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? ForkRaceChoice.Choose(n.World, c, group, feat) : ForkRaceChoice.Bad);
    }

    /// <summary>RacePicked (push the creature, the group; pops what it picked there, "feat,feat", "" nothing).</summary>
    [NwnxFunc("OpenWinter", "RacePicked")]
    static void RacePicked(NwnxCall n)
    {
        string group = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? string.Join(",", ForkRaceChoice.Picked(c, group)) : "");
    }

    /// <summary>RacePickFinished (push the creature, the group; pops 1 when the group is finished, 0 not yet or no such group).</summary>
    [NwnxFunc("OpenWinter", "RacePickFinished")]
    static void RacePickFinished(NwnxCall n)
    {
        string group = n.PopString();
        var c = n.PopObject<Creature>();
        n.Push(c != null && ForkRaceChoice.Groups(n.World, c).FirstOrDefault(x => x.Id == group.Trim().ToUpperInvariant()) is { } g && ForkRaceChoice.IsFinished(c, g) ? 1 : 0);
    }
}
