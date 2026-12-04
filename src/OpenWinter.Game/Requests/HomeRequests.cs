using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Requests;

/// <summary>
/// The player's own home, reached from the radial menu: what state it is in, going in, and coming out again.
/// <see cref="ForkHomes.Enter"/> claims a home for a player that has none, so the menu offers two commands rather than
/// three: the door (labelled from the state), and the way out.
/// <para>
/// The state goes back as a notification rather than a reply so the menu can label itself without waiting, and can
/// follow a home that opened or closed because of something else (the upkeep pass sending a guest out, a script
/// calling <see cref="ForkHomes"/>).
/// </para>
/// </summary>
static class HomeRequests
{
    /// <summary>Whether a home exists for the player, and whether the player stands in it.</summary>
    [ClientRequest("home-state")]
    static void State(Request request) => Send(request.World, request.Player);

    /// <summary>
    /// Goes home, claiming one first when the player has none. A module with no home area says so through
    /// <see cref="ForkHomes.OW_HOME_NONE"/> and the player stays where it is; the state is sent either way so the menu
    /// stops offering a door that does not open.
    /// </summary>
    [ClientRequest("home-enter")]
    static void Enter(Request request)
    {
        if (!ActionQueues.Accepts(request.Player)) return;
        ForkHomes.Enter(request.World, request.Player);
        Send(request.World, request.Player);
    }

    /// <summary>Leaves the home the player stands in, saving it and putting the player back where it came home from.</summary>
    [ClientRequest("home-leave")]
    static void Leave(Request request)
    {
        if (!ForkHomes.Leave(request.World, request.Player)) return;
        Send(request.World, request.Player);
    }

    /// <summary>
    /// Puts a piece of furniture down at the spot a placement mode chose, instead of on the player's own feet. The
    /// client sends the item and where it wants it; <see cref="ForkHomes.Place(World, Creature, Item, Location)"/> holds
    /// the rules (in the room, within reach) so a client cannot furnish a room it is not in.
    /// </summary>
    [ClientRequest("home-place")]
    static void Place(Request request)
    {
        if (request.Player.Area is not { } area) return;
        if (request.Obj<Item>("item") is not { } item) return;
        if (!ActionQueues.Accepts(request.Player)) return;
        var at = new Location(area.Id,
            new Vector3(request.Float("x"), request.Float("y"), request.Float("z")),
            request.Float("facing"));
        if (!ForkHomes.Place(request.World, request.Player, item, at)) return;
        Send(request.World, request.Player);
    }

    /// <summary>Takes a piece of furniture back into the pack, as the item it is.</summary>
    [ClientRequest("home-pickup")]
    static void PickUp(Request request)
    {
        if (request.Obj<Placeable>("target") is not { } piece) return;
        if (!ActionQueues.Accepts(request.Player)) return;
        if (!ForkHomes.Retrieve(request.World, request.Player, piece)) return;
        Send(request.World, request.Player);
    }

    static void Send(World world, Creature player) =>
        world.Output?.Notify("home-state", player, new
        {
            owned = ForkHomes.Owned(world, player),
            inside = ForkHomes.Owns(world, player, player.Area),
        }, player);
}
