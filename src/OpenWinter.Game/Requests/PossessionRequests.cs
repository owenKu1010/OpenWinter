using OpenWinter.Game.Combat;
using OpenWinter.Game.Players;

namespace OpenWinter.Game.Requests;

/// <summary>Request 565 item 11: a possessing soul leaves the body it holds by a standard action (the radial menu's "Leave Body").</summary>
public static class PossessionRequests
{
    /// <summary>Creature local int on the possessor: not 0 = it may leave its host as a standard action (set by the power that took it, such as the psionic Dark Mastery).</summary>
    public const string LeaveLocal = "OW_POSSESSION_LEAVE";

    /// <summary>Whether the creature is a host whose possessor may leave by a standard action.</summary>
    public static bool CanLeave(World w, Objects.Creature host) =>
        ForkPossession.Possessor(w, host) is { } possessor && possessor.Locals.Ints.GetValueOrDefault(LeaveLocal) != 0;

    [ClientRequest("possession-leave")]
    static void Leave(Request r)
    {
        var host = r.Player;
        if (!CanLeave(r.World, host) || !TurnEconomy.Spend(r.World, host, TurnEconomy.Standard)) return;
        r.World.System<ForkPossession>().End(host, 0);
    }
}
