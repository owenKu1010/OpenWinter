using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Possession (magic jar, a ghost's malevolence) and its ending, for scripts (request 98; <see cref="ForkPossession"/>).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>
    /// Possess (push the possessor, the host, the DC of its Will save (0 none), the spell (-1 none), the tag of the effect
    /// it hangs on, 1 the possessor's body leaves, hours a save keeps that possessor out; pops 1 done, 2 classic rules,
    /// 3 not a pair that can be, 4 barred, 5 resisted, 6 immune, -1 not creatures).
    /// </summary>
    [NwnxFunc("OpenWinter", "Possess")]
    static void Possess(NwnxCall n)
    {
        int barHours = n.PopInt(); bool leaves = n.PopInt() != 0; string tag = n.PopString(); int spell = n.PopInt(); int dc = n.PopInt();
        var host = n.PopObject<Creature>();
        if (n.PopObject<Creature>() is not { } possessor || host == null) { n.Push(-1); return; }
        n.Push(n.World.System<ForkPossession>().Begin(possessor, host, dc, spell, tag, leaves, barHours));
    }

    /// <summary>Unpossess (push the host or the possessor, hours that possessor is kept out of that host after; pops 1 ended, 2 it was in none, -1 not a creature).</summary>
    [NwnxFunc("OpenWinter", "Unpossess")]
    static void Unpossess(NwnxCall n)
    {
        int barHours = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? (n.World.System<ForkPossession>().End(c, barHours) ? 1 : 2) : -1);
    }

    /// <summary>PossessedBy (push the creature; pops who possesses it, or invalid).</summary>
    [NwnxFunc("OpenWinter", "PossessedBy")]
    static void PossessedBy(NwnxCall n) =>
        n.PushObject(n.PopObject<Creature>() is { } c && ForkPossession.Possessor(n.World, c) is { } p ? p.Id : GameObject.InvalidId);

    /// <summary>Possessing (push the creature; pops whom it possesses, or invalid).</summary>
    [NwnxFunc("OpenWinter", "Possessing")]
    static void Possessing(NwnxCall n) =>
        n.PushObject(n.PopObject<Creature>() is { } c && ForkPossession.Host(n.World, c) is { } h ? h.Id : GameObject.InvalidId);

    /// <summary>PossessionBar (push the host, the possessor or invalid for any, hours (0 lifts it); pops 1, -1 not a creature).</summary>
    [NwnxFunc("OpenWinter", "PossessionBar")]
    static void PossessionBar(NwnxCall n)
    {
        int hours = n.PopInt();
        var possessor = n.PopObject<Creature>();
        if (n.PopObject<Creature>() is not { } host) { n.Push(-1); return; }
        n.World.System<ForkPossession>().Bar(host, possessor, hours);
        n.Push(1);
    }
}
