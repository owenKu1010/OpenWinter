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
        ForkHomes.Enter(request.World, request.Player, request.Str("style"));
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
        // A piece of furniture faces the way the player was facing, unless the client says otherwise: the ring has no
        // turn control yet, and a chair set down facing north while the player looks east reads as broken.
        float facing = request.Element("facing") is { } turned && turned.TryGetSingle(out float degrees)
            ? degrees
            : request.Player.Location.FacingDegrees;
        var at = new Location(area.Id,
            new Vector3(request.Float("x"), request.Float("y"), request.Float("z")),
            facing);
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

    /// <summary>Turns a piece of furniture in one's own home (<c>{target, degrees}</c>); the turn is saved with the area.</summary>
    [ClientRequest("home-turn")]
    static void Turn(Request request)
    {
        if (request.Obj<Placeable>("target") is not { } piece) return;
        if (!ActionQueues.Accepts(request.Player)) return;
        if (!ForkHomes.Turn(request.World, request.Player, piece, request.Float("degrees", 45f))) return;
        Send(request.World, request.Player);
    }

    /// <summary>What stands in the player's own home (<c>{furniture: [{id, name, x, y, z}]}</c>), listed by the ring.</summary>
    [ClientRequest("home-furniture")]
    static void Furniture(Request request)
    {
        var talk = request.World.Resources.Talk;
        var list = new List<object>();
        foreach (var piece in ForkHomes.Furniture(request.World, request.Player))
            list.Add(new
            {
                id = piece.Id, name = piece.Name.Resolve(talk),
                x = piece.Position.X, y = piece.Position.Y, z = piece.Position.Z,
            });
        request.World.Output?.Notify("home-furniture", request.Player, new { furniture = list }, request.Player);
    }

    /// <summary>
    /// Sets who may visit (0 nobody, 1 the owner's party, 2 anyone) from inside one's own home. An unset home is
    /// closed, so a fresh home starts as the owner's alone.
    /// </summary>
    [ClientRequest("home-access")]
    static void Access(Request request)
    {
        if (!ForkHomes.SetAccess(request.World, request.Player, request.Int("level"))) return;
        Send(request.World, request.Player);
    }

    /// <summary>
    /// Steps into another player's home when its access lets one in (<c>{owner}</c> is the player name). Nothing
    /// happens when that player has no home loaded: a visit never builds one out of the saved copy.
    /// </summary>
    [ClientRequest("home-visit")]
    static void Visit(Request request)
    {
        if (request.World.Output is not GameServer server) return;
        string owner = request.Str("owner");
        if (owner.Length == 0) return;
        if (server.Sessions.FirstOrDefault(s => s.PlayerName.Equals(owner, StringComparison.OrdinalIgnoreCase))?.Creature
            is not { } target) return;
        if (!ForkHomes.Visit(request.World, request.Player, target)) return;
        Send(request.World, request.Player);
    }

    /// <summary>Rebuilds the player's own room from the module's current template; the furniture comes back to the pack.</summary>
    [ClientRequest("home-refurbish")]
    static void Refurbish(Request request)
    {
        if (!ActionQueues.Accepts(request.Player)) return;
        ForkHomes.Refurbish(request.World, request.Player, request.Str("style"));
        Send(request.World, request.Player);
    }

    /// <summary>Builds another room onto the player's home from inside it, and walks into it.</summary>
    [ClientRequest("home-addroom")]
    static void AddRoom(Request request)
    {
        if (!ActionQueues.Accepts(request.Player)) return;
        ForkHomes.AddRoom(request.World, request.Player);
        Send(request.World, request.Player);
    }

    /// <summary>Walks to another room of the player's own home (<c>{room}</c>: 0 the main room, 1.. the added ones).</summary>
    [ClientRequest("home-room")]
    static void Room(Request request)
    {
        if (!ActionQueues.Accepts(request.Player)) return;
        ForkHomes.GoToRoom(request.World, request.Player, request.Int("room"));
        Send(request.World, request.Player);
    }

    /// <summary>Lays out the yard beside the home from the main room, and walks into it.</summary>
    [ClientRequest("home-addyard")]
    static void AddYard(Request request)
    {
        if (!ActionQueues.Accepts(request.Player)) return;
        ForkHomes.AddYard(request.World, request.Player);
        Send(request.World, request.Player);
    }

    /// <summary>Goes through a door of the player's own home (<c>{target}</c> the door placeable).</summary>
    [ClientRequest("home-door")]
    static void Door(Request request)
    {
        if (request.Obj<Placeable>("target") is not { } door) return;
        if (!ActionQueues.Accepts(request.Player)) return;
        ForkHomes.UseDoor(request.World, request.Player, door);
        Send(request.World, request.Player);
    }

    /// <summary>What the module sells from the home's menu (<c>{wares: [{row, name, cost, function}]}</c>).</summary>
    [ClientRequest("home-catalog")]
    static void Catalog(Request request) =>
        request.World.Output?.Notify("home-catalog", request.Player, new
        {
            wares = ForkHomes.Catalog(request.World)
                .Select(x => new { row = x.Row, name = x.Name, cost = x.Cost, function = x.Function }).ToList(),
        }, request.Player);

    /// <summary>Buys a piece of furniture from the catalog (<c>{row}</c>) into the pack.</summary>
    [ClientRequest("home-buy")]
    static void Buy(Request request)
    {
        if (!ActionQueues.Accepts(request.Player)) return;
        ForkHomes.Buy(request.World, request.Player, request.Int("row", -1));
        Send(request.World, request.Player);
    }

    /// <summary>Lets guests open (<c>{allowed: true}</c>) or not the boxes in the main room.</summary>
    [ClientRequest("home-guest-store")]
    static void GuestStore(Request request)
    {
        if (!ForkHomes.SetGuestStore(request.World, request.Player, request.Int("allowed") != 0)) return;
        Send(request.World, request.Player);
    }

    /// <summary>A companion stays in the room (<c>{target}</c>), or comes along again (<c>{target, follow: 1}</c>).</summary>
    [ClientRequest("home-stay")]
    static void Stay(Request request)
    {
        if (request.Obj<Creature>("target") is not { } companion) return;
        if (request.Int("follow") != 0) ForkHomes.Recall(request.World, request.Player, companion);
        else ForkHomes.Stay(request.World, request.Player, companion);
        Send(request.World, request.Player);
    }

    /// <summary>The player answered the first-time offer of a home (either way): it is not asked again.</summary>
    [ClientRequest("home-offered")]
    static void Offered(Request request)
    {
        ForkHomes.MarkOffered(request.World, request.Player);
        Send(request.World, request.Player);
    }

    /// <summary>Who has a home standing open to the player (<c>{visit: [name]}</c>), for the "Visit" list.</summary>
    [ClientRequest("home-visitable")]
    static void Visitable(Request request)
    {
        request.World.Output?.Notify("home-visitable", request.Player, new
        {
            visit = ForkHomes.Visitable(request.World, request.Player)
                .Select(o => request.World.Output is GameServer ? o.Player?.PlayerName ?? "" : "")
                .Where(n => n.Length > 0).ToList(),
        }, request.Player);
    }

    static void Send(World world, Creature player) =>
        world.Output?.Notify("home-state", player, new
        {
            owned = ForkHomes.Owned(world, player),
            inside = ForkHomes.Owns(world, player, player.Area),
            visiting = player.Area is { } here && ForkHomes.Owner(here).Length > 0 && !ForkHomes.Owns(world, player, here),
            access = ForkHomes.Access(ForkHomes.Of(world, player)),
            rooms = ForkHomes.Rooms(world, player),
            yard = ForkHomes.HasYard(world, player),
            yardOffered = ForkHomes.YardOffered(world),
            roomCost = ForkHomes.RoomCost(world, player),
            yardCost = ForkHomes.YardCost(world),
            guestStore = player.Area is { } own && ForkHomes.Owns(world, player, own) && ForkHomes.GuestStore(own),
            maxRooms = ForkHomes.MaxExtraRooms,
            room = player.Area is { } mine && ForkHomes.Owns(world, player, mine) ? ForkHomes.RoomOf(mine) : -1,
            styles = ForkHomes.Styles(world),
            style = ForkHomes.Style(world, player),
            offered = ForkHomes.Offered(world, player),
        }, player);
}
