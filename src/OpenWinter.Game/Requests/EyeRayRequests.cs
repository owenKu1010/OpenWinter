using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

/// <summary>
/// The client's order to fire an eye ray (request 406; shapes in docs/FORK_API.md, the eyes of the beholder):
/// <c>eye-ray { ray, target }</c> does what OW_EyeRay does for the player's creature, a free action; a refusal is a message
/// line, and the "eye-rays" notify follows every request (done or not) with the new state.
/// </summary>
static class EyeRayRequests
{
    [ClientRequest("eye-ray")]
    static void Fire(Request r)
    {
        var pc = r.Player;
        int result = ForkBeholder.Fire(r.World, pc, r.Int("ray", -1), r.Obj<GameObject>("target"));
        if (Why(result) is { } text) r.World.Output?.SendMessage(pc, text);
        r.World.System<Players.EyeRayFeed>().Send(pc);
    }

    /// <summary>The line for a ray that did not go off; null for one that did (the spell's own feedback speaks, a miss is in the attack line).</summary>
    public static string? Why(int result) => result switch
    {
        ForkBeholder.Done or ForkBeholder.Missed => null,
        ForkBeholder.IsStalkNow => "That eye is a spell stalk now.",
        ForkBeholder.UsedThisRound => "That eye has already fired this round.",
        ForkBeholder.ArcFull => "Three eyes already bear on that side this round.",
        ForkBeholder.Suppressed => "Magic does not work there.",
        ForkBeholder.OutOfRange => "Out of range.",
        ForkBeholder.CannotAct => "You cannot act.",
        ForkBeholder.StalksOwedFirst => "Choose the eyes to turn into spell stalks first.",
        ForkBeholder.Skipped => "The ray does not fire.",
        _ => "No such ray, or no such target.",
    };
}
