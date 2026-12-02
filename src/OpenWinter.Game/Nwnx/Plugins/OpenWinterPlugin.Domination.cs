using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Dominating a player character, for scripts (request 151; <see cref="ForkDomination"/>).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>
    /// Dominate (push the player character, its lord - invalid ends it -, the tag of the effect it hangs on; pops 1 done,
    /// 2 classic rules, 3 not a player character, 4 the lord is itself, dead or gone, 5 it was not dominated, -1 not a creature).
    /// </summary>
    [NwnxFunc("OpenWinter", "Dominate")]
    static void Dominate(NwnxCall n)
    {
        string tag = n.PopString();
        var lord = n.PopObject<Creature>();
        if (n.PopObject<Creature>() is not { } thrall) { n.Push(-1); return; }
        var rule = n.World.System<ForkDomination>();
        n.Push(lord == null ? (rule.End(thrall) ? 1 : 5) : rule.Begin(thrall, lord, tag));
    }

    /// <summary>DominatedBy (push the creature; pops the lord of a dominated player character, or invalid).</summary>
    [NwnxFunc("OpenWinter", "DominatedBy")]
    static void DominatedBy(NwnxCall n) =>
        n.PushObject(n.PopObject<Creature>() is { } c && ForkDomination.Lord(n.World, c) is { } lord ? lord.Id : GameObject.InvalidId);
}
