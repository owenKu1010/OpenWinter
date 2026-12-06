using OpenWinter.Game.Objects;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Requests;

/// <summary>
/// The trap-making list and the making itself (request 500), for a window that shows what each trap needs and greys out the ones the player cannot make.
/// Both answer with the <c>trap-craft</c> notification (see <see cref="ForkTrapCraft.Listing"/>); a making adds <c>result {id, ok, critFail, item, why}</c>.
/// </summary>
static class TrapCraftRequests
{
    [ClientRequest("trap-craft-list")]
    static void List(Request r) => Send(r.World, r.Player, null);

    [ClientRequest("trap-craft")]
    static void Craft(Request r)
    {
        if (!ActionQueues.Accepts(r.Player)) return;
        var made = ForkTrapCraft.Make(r.World, r.Player, r.Str("id"));
        Send(r.World, r.Player, new { id = made.Id, ok = made.Ok, critFail = made.CritFail, item = made.Item, why = made.Why });
    }

    static void Send(World world, Creature player, object? result) => world.Output?.Notify("trap-craft", player, ForkTrapCraft.Listing(world, player, result), player);
}
