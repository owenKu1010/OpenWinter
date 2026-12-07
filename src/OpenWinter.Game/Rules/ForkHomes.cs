using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Society;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A player's home: a copy of the module's home area (resref <see cref="Blueprint"/>) that belongs to one player and
/// keeps whatever that player puts in it. Under any rules.
/// <list type="bullet">
/// <item>One copy per player, never shared: the copy carries the local string <see cref="OwnerLocal"/> naming its
/// player, and <see cref="Sweep"/> sends out anyone standing in a home that is not theirs.</item>
/// <item>What is in a home is saved as the whole area (the combined area format of <see cref="ObjectSerializer"/>), in
/// the campaign database <see cref="Campaign"/> under <see cref="Name"/>, keyed by the player: a home restored from it
/// comes back with its furniture where it was left.</item>
/// <item>Saved when the player leaves the home, and by the upkeep pass (<see cref="ForkHomesSystem"/>) when its owner has
/// left the world without leaving it — a dropped link, a logout — so nothing put in it is lost. A copy that never
/// belonged to anybody is left standing rather than destroyed.</item>
/// <item>Furniture is a placed object that remembers the item it came from: an item whose local string
/// <see cref="FurniturePlace"/> names a placeable is set down where the player stands (the item is spent), and using
/// that placeable turns it back into the item (<see cref="Furnish"/>). Furniture items carry the tag prefix
/// <see cref="FurnishTag"/>.</item>
/// <item>A module with no home area (no <see cref="Blueprint"/>.are) has no homes: entering says so and does nothing
/// else, rather than failing.</item>
/// </list>
/// </summary>
public static class ForkHomes
{
    /// <summary>The area a home is a copy of.</summary>
    public const string Blueprint = "ow_home";

    /// <summary>
    /// Request 449: the engine's own home (a closed 2 by 2 room of the original's tin01 tileset with the entry waypoint <see cref="EntryTag"/> and a
    /// chest, <see cref="Blueprint"/> and <see cref="StoreBlueprint"/>), at the bottom of the resource stack: a module that has no home of its own
    /// gets this one, and one that has them keeps its own. Added the first time homes are asked about in a world.
    /// </summary>
    public static void EnsureTemplate(World w)
    {
        const string Name = "engine home template";
        if (w.Resources.Sources.Any(s => s.Description == Name)) return;
        var src = new MemorySource(Name);
        var asm = typeof(ForkHomes).Assembly;
        foreach (var (file, type) in new[] { ("ow_home.are", ResType.Are), ("ow_home.git", ResType.Git), ("ow_home.gic", ResType.Gic), ("ow_store.utp", ResType.Utp) })
        {
            using var stream = asm.GetManifestResourceStream("ow_home/" + file);
            if (stream == null) return;
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            src.Set(ResKey.Of(Path.GetFileNameWithoutExtension(file), type), copy.ToArray());
        }
        w.Resources.Add(src);
        w.Resources.ClearCaches();
    }

    /// <summary>The campaign database holding the saved homes.</summary>
    public const string Campaign = "ow_homes";

    /// <summary>The variable a home is saved under (one per player).</summary>
    public const string Name = "home";

    /// <summary>
    /// What a saved home that cannot be read is set aside under, so a broken record is not overwritten by the empty room
    /// that replaces it: an admin can still read the old one out of the campaign database.
    /// </summary>
    public const string Broken = "home_broken";
    /// <summary>Who besides the owner may be in a home: 0 nobody, 1 the owner's party, 2 anyone.</summary>
    public const string AccessLocal = "OW_HOME_ACCESS";
    public const int AccessClosed = 0, AccessParty = 1, AccessOpen = 2;

    /// <summary>The area's local string naming the player the home belongs to (a <see cref="PersistenceSystem"/> uuid).</summary>
    public const string OwnerLocal = "OW_HOME_OWNER";

    /// <summary>
    /// The area's local string holding the player key its contents are saved under (<see cref="CampaignDatabase.PlayerId"/>):
    /// kept on the area so a home can still be saved after its owner has left the world and no session is left to ask.
    /// </summary>
    public const string PlayerIdLocal = "OW_HOME_PLAYERID";

    /// <summary>The tag of the waypoint a player arrives at; without one the first waypoint, else the area's middle.</summary>
    public const string EntryTag = "OW_HOME_ENTRY";

    /// <summary>The creature's local location it came home from: where leaving it puts it back.</summary>
    public const string BackLocal = "OW_HOME_BACK";

    /// <summary>Prefix of the tag of a home's copy, then the object id of the player it was made for.</summary>
    public const string InstanceTag = "OW_HOME_";

    /// <summary>Prefix of the tag of a furniture item.</summary>
    public const string FurnishTag = "OW_FURN_";

    /// <summary>The item's local string naming the placeable it is set down as.</summary>
    public const string FurniturePlace = "OW_FURN_PLACE";

    /// <summary>The placeable's local string naming the item it is taken back as.</summary>
    public const string FurnitureItem = "OW_FURN_ITEM";

    /// <summary>
    /// The module blueprint a new home is furnished with: a placeable carrying an inventory, so a player who comes home
    /// with a full pack has somewhere to put things down. Most modules have no such blueprint, and then a new home is
    /// simply a room with nothing in it.
    /// </summary>
    public const string StoreBlueprint = "ow_store";

    /// <summary>
    /// The tag of that box. It is part of the area, not furniture: it has no <see cref="FurnitureItem"/>, so it cannot
    /// be picked up again, and being in the area it is saved with the furniture.
    /// </summary>
    public const string StoreTag = "OW_HOME_STORE";

    /// <summary>The module table of home styles: a Home column naming the area blueprints a player may pick from.</summary>
    public const string StylesTable = "fork_homes";

    /// <summary>The campaign column a player's chosen style is kept in, beside the home itself.</summary>
    public const string StyleName = "home_style";

    /// <summary>To the player who claims a home.</summary>
    public const string OW_HOME_CLAIMED = "You have claimed a home of your own.";

    /// <summary>To the player whose home cannot be opened, because the module has no home area.</summary>
    public const string OW_HOME_NONE = "No home opens for you here.";

    /// <summary>To the player coming home.</summary>
    public const string OW_HOME_ENTER = "You come home.";

    /// <summary>To the player leaving the home.</summary>
    public const string OW_HOME_LEAVE = "You leave your home.";

    /// <summary>To whoever stands in a home that is not theirs.</summary>
    public const string OW_HOME_NOT_YOURS = "Another's home does not open to you.";

    /// <summary>To the player setting furniture down.</summary>
    public const string OW_HOME_SET_DOWN = "You set the furniture down.";

    /// <summary>To the player taking furniture back.</summary>
    public const string OW_HOME_PICKED_UP = "You put the furniture away.";

    /// <summary>To a player whose saved home this version cannot read.</summary>
    public const string OW_HOME_BROKEN = "Your saved home could not be read; it is kept aside and a new one has started.";
    public const string OW_HOME_LOCKED = "This is someone else's home; its owner has not opened it.";

    /// <summary>To a player whose home holds as much furniture as it may.</summary>
    public const string OW_HOME_FULL = "Your home has no room for more furniture.";

    /// <summary>To a player trying to set furniture down, or take it up, anywhere but in their own home.</summary>
    /// <summary>To a player trying to go home (or visit) in the middle of a fight.</summary>
    public const string OW_HOME_COMBAT = "You cannot go home in the middle of a fight.";

    /// <summary>To a player aiming furniture at a spot it cannot stand on (a wall, the void, another piece).</summary>
    public const string OW_HOME_BLOCKED = "There is no room for it there.";

    /// <summary>The closest two pieces of furniture may stand, in metres: a chair does not go inside a chair.</summary>
    public const float Spacing = 0.4f;

    /// <summary>To a player trying to take up a chest or cupboard that still has things in it.</summary>
    public const string OW_HOME_NOT_EMPTY = "Empty it before you put it away.";

    /// <summary>To a player whose room was rebuilt from the module's current template.</summary>
    public const string OW_HOME_REFURBISHED = "Your room is rebuilt; the furniture and what was stored are in your pack.";

    /// <summary>To a player who cannot rebuild the room now.</summary>
    public const string OW_HOME_REFURBISH_BUSY = "Your room cannot be rebuilt while others are in it.";

    /// <summary>The area's integer local giving which room of the home it is: 0 (unset) the main room, 1.. the added ones.</summary>
    public const string RoomLocal = "OW_HOME_ROOM";

    /// <summary>The campaign column counting how many rooms were added beside the main one.</summary>
    public const string RoomsName = "home_rooms";

    /// <summary>The campaign column prefix an added room is saved under (then its number): the main room stays under <see cref="Name"/>.</summary>
    public const string RoomName = "home_room_";

    /// <summary>How many rooms may be added beside the main one.</summary>
    public const int MaxExtraRooms = 3;

    /// <summary>The module area an added room is a copy of; a module without one uses the home's own style.</summary>
    public const string RoomBlueprint = "ow_home_room";

    /// <summary>To a player who built a new room.</summary>
    public const string OW_HOME_ROOM_ADDED = "You build a new room onto your home.";

    /// <summary>To a player whose home already has as many rooms as it may.</summary>
    public const string OW_HOME_ROOMS_FULL = "Your home cannot take another room.";

    /// <summary>To a player asking to walk to a room that is not there.</summary>
    public const string OW_HOME_NO_ROOM = "There is no such room in your home.";

    /// <summary>The room number of the yard, the home's outdoor part (not one of the added rooms).</summary>
    public const int Yard = 9;

    /// <summary>The module area a yard is a copy of; a module without one offers no yard.</summary>
    public const string YardBlueprint = "ow_home_yard";

    /// <summary>The campaign column the yard is saved under.</summary>
    public const string YardName = "home_yard";

    /// <summary>Module integer locals: gold for each added room (times its number) and for the yard. Unset: the defaults.</summary>
    public const string RoomCostLocal = "OW_HOME_ROOM_COST", YardCostLocal = "OW_HOME_YARD_COST";
    public const int DefaultRoomCost = 1000, DefaultYardCost = 2000;

    /// <summary>
    /// The module blueprint of the door a new room or the yard is joined by; a module without one joins them by the menu
    /// only. The door is a placeable tagged <see cref="DoorTag"/> whose integer local <see cref="DoorToLocal"/> names the
    /// room it leads to.
    /// </summary>
    public const string DoorBlueprint = "ow_home_door", DoorTag = "OW_HOME_DOOR", DoorToLocal = "OW_HOME_DOOR_TO";

    /// <summary>The main room's integer local: 1 lets guests open the chests and boxes in the home; unset, only the owner may.</summary>
    public const string GuestStoreLocal = "OW_HOME_GUEST_STORE";

    /// <summary>A companion's local string: the uuid of the player whose home it was told to stay in.</summary>
    public const string StayLocal = "OW_HOME_STAY";

    /// <summary>
    /// The module table of furniture for sale from the home's own menu: Placeable (blueprint), Name (text or a strref),
    /// Cost (gold), Function (Rest, Light or Craft:kind, else ****), Item (an item blueprint to give; **** gives a plain
    /// furniture deed made by the engine).
    /// </summary>
    public const string CatalogTable = "fork_furniture";

    /// <summary>What a placed piece remembers when it came from an engine-made deed rather than an item blueprint.</summary>
    public const string DeedMark = "deed:";

    /// <summary>To a player without the gold for what they are building or buying.</summary>
    public const string OW_HOME_NO_GOLD = "You do not have enough gold for that.";

    /// <summary>To a player building anywhere but the main room.</summary>
    public const string OW_HOME_BUILD_MAIN = "Rooms are built from your main room.";

    /// <summary>To a player who built the yard.</summary>
    public const string OW_HOME_YARD_ADDED = "You lay out a yard beside your home.";

    /// <summary>To a player whose module offers no yard, or who already has one.</summary>
    public const string OW_HOME_NO_YARD = "No yard can be laid out here.";

    /// <summary>To a player who bought furniture.</summary>
    public const string OW_HOME_BOUGHT = "The furniture is in your pack.";

    /// <summary>To a guest opening a box in someone else's home.</summary>
    public const string OW_HOME_NOT_YOUR_BOX = "This belongs to the owner of the house.";

    /// <summary>To a player trying to go home with enemies close by.</summary>
    public const string OW_HOME_ENEMIES = "You cannot go home with enemies nearby.";

    /// <summary>To a player whose companion stays at home, or comes along again.</summary>
    public const string OW_HOME_STAYS = "Your companion stays here.";
    public const string OW_HOME_FOLLOWS = "Your companion comes with you.";

    /// <summary>How close a hostile creature has to be to keep a player from going home, in metres.</summary>
    public const float EnemyRange = 30f;

    public const string OW_HOME_NOT_HERE = "Furniture can only be moved in your own home.";

    /// <summary>
    /// How many pieces of furniture one home holds, so a home that is saved whole stays a size the campaign database can
    /// carry. The area's integer local <see cref="LimitLocal"/> overrides it for one home, and the optional Limit column of
    /// the styles table (<see cref="StylesTable"/>) gives a big house a bigger allowance than a small one.
    /// </summary>
    public const int MaxFurniture = 200;
    public const string LimitLocal = "OW_HOME_LIMIT";

    /// <summary>Whether the player has a home: one stands open for it, or one is saved under its name.</summary>
    public static bool Owned(World w, Creature c) => Of(w, c) != null || Record(w, c) != null;

    /// <summary>
    /// Gives the player a home to fill, an empty one until it is first saved; false when it already has one. The style is
    /// one of <see cref="Styles"/>: the blueprint the home is a copy of. An unknown or missing one takes the first the
    /// module offers.
    /// </summary>
    public static bool Claim(World w, Creature c, string style = "")
    {
        if (Owned(w, c)) return false;
        // A module with no home area to copy has no homes: claiming would leave a record that makes the door read "Go Home"
        // for a room that can never open.
        if (!Styles(w).Any(style => w.Resources.Contains(style, ResType.Are)))
        {
            Tell(w, c, OW_HOME_NONE);
            return false;
        }
        CampaignDatabase.Set(w, Campaign, Name, c, CampaignDatabase.TypeString, (q, i) => q.BindText(i, ""));
        Use(w, c, style);
        Tell(w, c, OW_HOME_CLAIMED);
        return true;
    }

    /// <summary>The home styles the module offers, at least the template itself: what a home may be a copy of.</summary>
    public static List<string> Styles(World w)
    {
        EnsureTemplate(w);
        var list = new List<string>();
        if (w.Resources.TwoDA(StylesTable) is { } table)
            for (int row = 0; row < table.RowCount; row++)
            {
                string home = table.Get(row, "Home").Trim();
                if (home.Length > 0 && home != "****" && !list.Contains(home, StringComparer.OrdinalIgnoreCase))
                    list.Add(home);
            }
        if (list.Count == 0) list.Add(Blueprint);
        return list;
    }

    /// <summary>The blueprint the player's home is a copy of: the style they picked, else the first on offer.</summary>
    public static string Style(World w, Creature c)
    {
        var styles = Styles(w);
        string chosen = CampaignDatabase.Get(w, Campaign, StyleName, c, CampaignDatabase.TypeString,
            v => v.Text(), "");
        foreach (var style in styles)
            if (style.Equals(chosen, StringComparison.OrdinalIgnoreCase)) return style;
        return styles[0];
    }

    /// <summary>Remembers the style the player picked, when the module offers it.</summary>
    static void Use(World w, Creature c, string style)
    {
        if (style.Length == 0) return;
        if (!Styles(w).Contains(style, StringComparer.OrdinalIgnoreCase)) return;
        CampaignDatabase.Set(w, Campaign, StyleName, c, CampaignDatabase.TypeString, (q, i) => q.BindText(i, style));
    }

    /// <summary>The home standing open for the player, its copy still in the world; null when none is open.</summary>
    public static Area? Of(World w, Creature c)
    {
        string uuid = Uuid(w, c);
        if (uuid.Length == 0) return null;
        foreach (var area in w.Areas)
            if (Owner(area).Equals(uuid, StringComparison.OrdinalIgnoreCase) && RoomOf(area) == 0) return area;
        return null;
    }

    /// <summary>Which room of its home the area is: 0 the main room, 1.. the added ones.</summary>
    public static int RoomOf(Area area) => area.Locals.Ints.GetValueOrDefault(RoomLocal);

    /// <summary>How many rooms the player has added beside the main one.</summary>
    public static int Rooms(World w, Creature c) =>
        int.TryParse(CampaignDatabase.Get(w, Campaign, RoomsName, c, CampaignDatabase.TypeString, v => v.Text(), ""), out int n)
            ? Math.Clamp(n, 0, MaxExtraRooms) : 0;

    /// <summary>The open copy of one room of the player's home; null when that room is closed (saved) or not there.</summary>
    static Area? OpenRoom(World w, Creature c, int room)
    {
        string uuid = Uuid(w, c);
        if (uuid.Length == 0) return null;
        foreach (var area in w.Areas)
            if (Owner(area).Equals(uuid, StringComparison.OrdinalIgnoreCase) && RoomOf(area) == room) return area;
        return null;
    }

    /// <summary>The column a room of a home is saved under.</summary>
    static string ColumnOf(Area area) => ColumnFor(RoomOf(area));

    static string ColumnFor(int room) => room == Yard ? YardName : room > 0 ? RoomName + room : Name;

    /// <summary>Whether the player has laid out a yard.</summary>
    public static bool HasYard(World w, Creature c) =>
        CampaignDatabase.Get(w, Campaign, YardName, c, CampaignDatabase.TypeString, v => v.Text(), null) != null;

    /// <summary>Whether the module has a yard to offer.</summary>
    public static bool YardOffered(World w) => w.Resources.Contains(YardBlueprint, ResType.Are);

    /// <summary>Gold for the next added room: the module's price per room (<see cref="RoomCostLocal"/>) times its number.</summary>
    public static int RoomCost(World w, Creature c) =>
        Math.Max(0, w.Module.Locals.Ints.GetValueOrDefault(RoomCostLocal, DefaultRoomCost)) * (Rooms(w, c) + 1);

    /// <summary>Gold for the yard (<see cref="YardCostLocal"/>).</summary>
    public static int YardCost(World w) => Math.Max(0, w.Module.Locals.Ints.GetValueOrDefault(YardCostLocal, DefaultYardCost));

    /// <summary>Takes the gold, or tells the player they have too little; true when paid (or free).</summary>
    static bool Pay(World w, Creature c, int cost)
    {
        if (cost <= 0) return true;
        if (c.Gold < cost) { Tell(w, c, OW_HOME_NO_GOLD); return false; }
        w.Inventory.ChangeGold(c, -cost);
        return true;
    }

    /// <summary>
    /// Builds another room onto the player's home from inside it, and walks the player into it. The room is saved at once,
    /// so a crash before the first sweep does not lose it. False when the player is not in their own home or the home
    /// holds as many rooms as it may.
    /// </summary>
    public static bool AddRoom(World w, Creature c)
    {
        if (c.Area is not { } here || !Owns(w, c, here)) { Tell(w, c, OW_HOME_NOT_HERE); return false; }
        if (RoomOf(here) != 0) { Tell(w, c, OW_HOME_BUILD_MAIN); return false; }
        int rooms = Rooms(w, c);
        if (rooms >= MaxExtraRooms) { Tell(w, c, OW_HOME_ROOMS_FULL); return false; }
        int number = rooms + 1;
        if (c.Gold < RoomCost(w, c)) { Tell(w, c, OW_HOME_NO_GOLD); return false; }
        string blueprint = w.Resources.Contains(RoomBlueprint, ResType.Are) ? RoomBlueprint : Style(w, c);
        if (!w.Resources.Contains(blueprint, ResType.Are)) blueprint = Blueprint;
        if (AreaInstancing.Create(w, blueprint, InstanceTag + c.Id + "_" + number, "") is not { } room)
        {
            Tell(w, c, OW_HOME_NONE);
            return false;
        }
        Pay(w, c, RoomCost(w, c));
        Mark(w, c, room, number);
        CampaignDatabase.Set(w, Campaign, RoomsName, c, CampaignDatabase.TypeString, (q, i) => q.BindText(i, number.ToString()));
        Join(w, here, room, number);
        Store(w, CampaignDatabase.PlayerId(w, c), room);
        Save(w, c, here);
        Go(w, c, room);
        Tell(w, c, OW_HOME_ROOM_ADDED);
        return true;
    }

    /// <summary>Walks the player to another room of their own home (0 the main room), opening it from its saved copy if need be.</summary>
    public static bool GoToRoom(World w, Creature c, int room)
    {
        if (c.Area is not { } here || !Owns(w, c, here)) return false;
        bool known = room == Yard ? HasYard(w, c) : room >= 0 && room <= Rooms(w, c);
        if (!known) { Tell(w, c, OW_HOME_NO_ROOM); return false; }
        if (RoomOf(here) == room) return true;
        Area? target = OpenRoom(w, c, room);
        if (target == null)
        {
            string? saved = CampaignDatabase.Get(w, Campaign, ColumnFor(room), c,
                CampaignDatabase.TypeString, v => v.Text(), null);
            if (saved is { Length: > 0 }) target = Restore(w, saved);
            if (target != null) target.Tag = InstanceTag + c.Id + (room == 0 ? "" : "_" + room);
            else if (room == 0 && EnterCoreOpen(w, c) is { } fresh) target = fresh;
            if (target == null) { Tell(w, c, OW_HOME_NO_ROOM); return false; }
            Mark(w, c, target, room);
        }
        Save(w, c, here);
        Go(w, c, target);
        return true;
    }

    /// <summary>
    /// Lays out the yard beside the home, from the main room, and walks the player into it: a copy of the module's
    /// <see cref="YardBlueprint"/>, saved at once like an added room. False when the module has none, the player already
    /// has one, is not in their main room or cannot pay.
    /// </summary>
    public static bool AddYard(World w, Creature c)
    {
        if (c.Area is not { } here || !Owns(w, c, here)) { Tell(w, c, OW_HOME_NOT_HERE); return false; }
        if (RoomOf(here) != 0) { Tell(w, c, OW_HOME_BUILD_MAIN); return false; }
        if (!YardOffered(w) || HasYard(w, c)) { Tell(w, c, OW_HOME_NO_YARD); return false; }
        if (c.Gold < YardCost(w)) { Tell(w, c, OW_HOME_NO_GOLD); return false; }
        if (AreaInstancing.Create(w, YardBlueprint, InstanceTag + c.Id + "_" + Yard, "") is not { } yard)
        {
            Tell(w, c, OW_HOME_NO_YARD);
            return false;
        }
        Pay(w, c, YardCost(w));
        Mark(w, c, yard, Yard);
        Join(w, here, yard, Yard);
        Store(w, CampaignDatabase.PlayerId(w, c), yard);
        Save(w, c, here);
        Go(w, c, yard);
        Tell(w, c, OW_HOME_YARD_ADDED);
        return true;
    }

    /// <summary>
    /// Sets a door between the main room and a new room (or the yard), one on each side beside the spot a player arrives
    /// on, when the module has a door blueprint. Without one the rooms are joined by the menu alone.
    /// </summary>
    static void Join(World w, Area main, Area room, int number)
    {
        if (w.Resources.ReadGff(DoorBlueprint, ResType.Utp) is not { } utp) return;
        // Spread along the main room's entry so the doors of three rooms and a yard do not stand in one another.
        float along = number == Yard ? -1.5f : 1.5f * number - 3f;
        Door(w, utp, main, number, new Vector3(along, 2f, 0));
        Door(w, utp, room, 0, new Vector3(0, 2f, 0));
    }

    static void Door(World w, GffStruct utp, Area area, int to, Vector3 offset)
    {
        Location entry = SpotIn(area);
        var at = new Location(entry.Area, entry.Position + offset, entry.FacingDegrees);
        if (ObjectSerializer.Deserialize(w, utp, "UTP", at, null, loadObjectState: true) is not Placeable door) return;
        door.Tag = DoorTag;
        door.Locals.Ints[DoorToLocal] = to;
        door.Locals.Touch(DoorToLocal);
    }

    /// <summary>Goes through a door of the player's own home to the room it leads to; false for anything else.</summary>
    public static bool UseDoor(World w, Creature c, Placeable door)
    {
        if (!door.Tag.Equals(DoorTag, StringComparison.OrdinalIgnoreCase) || door.Area is not { } area || c.Area != area) return false;
        if (!Owns(w, c, area)) { Tell(w, c, OW_HOME_NOT_HERE); return false; }
        return GoToRoom(w, c, door.Locals.Ints.GetValueOrDefault(DoorToLocal));
    }

    /// <summary>The owner lets guests open the boxes in the home, or stops them; from the main room only.</summary>
    public static bool SetGuestStore(World w, Creature c, bool allowed)
    {
        if (c.Area is not { } home || !Owns(w, c, home) || RoomOf(home) != 0) return false;
        home.Locals.Ints[GuestStoreLocal] = allowed ? 1 : 0;
        home.Locals.Touch(GuestStoreLocal);
        Save(w, c, home);
        return true;
    }

    /// <summary>Whether guests may open the boxes in the player's home (the main room's setting).</summary>
    public static bool GuestStore(Area? home) => home?.Locals.Ints.GetValueOrDefault(GuestStoreLocal) == 1;

    /// <summary>
    /// Whether the player may open a container: anywhere but a home, yes; in a home, the owner always, a guest only when
    /// the owner allowed it. A guest who may not is told so.
    /// </summary>
    public static bool MayOpen(World w, Creature c, GameObject container)
    {
        if (container.Area is not { } area || Owner(area).Length == 0 || Owns(w, c, area)) return true;
        if (!c.IsPC) return true;
        if (GuestStore(area)) return true;
        Tell(w, c, OW_HOME_NOT_YOUR_BOX);
        return false;
    }

    /// <summary>
    /// Tells one of the player's companions (henchman, animal companion, familiar...) to stay in the room: it leaves the
    /// party and stands here, saved with the room, until <see cref="Recall"/> takes it along again.
    /// </summary>
    public static bool Stay(World w, Creature c, Creature companion)
    {
        if (c.Area is not { } home || !Owns(w, c, home) || companion.Area != home) return false;
        if (!AssociateService.AllAssociates(w, c).Contains(companion)) return false;
        companion.Locals.Strings[StayLocal] = Uuid(w, c);
        companion.Locals.Touch(StayLocal);
        companion.Locals.Ints[StayTypeLocal] = companion.AssociateType;
        companion.Locals.Touch(StayTypeLocal);
        AssociateService.Remove(w, c, companion);
        Save(w, c, home);
        Tell(w, c, OW_HOME_STAYS);
        return true;
    }

    /// <summary>The kind of associate a companion was before it stayed at home, to take it back as the same.</summary>
    public const string StayTypeLocal = "OW_HOME_STAY_TYPE";

    /// <summary>Takes a companion that stayed in the player's home back into the party.</summary>
    public static bool Recall(World w, Creature c, Creature companion)
    {
        if (c.Area is not { } home || !Owns(w, c, home) || companion.Area != home) return false;
        if (!Staying(w, c, companion)) return false;
        int type = companion.Locals.Ints.GetValueOrDefault(StayTypeLocal);
        companion.Locals.Strings.Remove(StayLocal);
        companion.Locals.Touch(StayLocal);
        companion.Locals.Ints.Remove(StayTypeLocal);
        companion.Locals.Touch(StayTypeLocal);
        AssociateService.Add(w, c, companion, type > 0 ? type : AssociateHenchman);
        Save(w, c, home);
        Tell(w, c, OW_HOME_FOLLOWS);
        return true;
    }

    /// <summary>ASSOCIATE_TYPE_HENCHMAN.</summary>
    const int AssociateHenchman = 2;

    /// <summary>Whether the creature is a companion of this player's staying at home.</summary>
    public static bool Staying(World w, Creature c, Creature companion) =>
        (companion.Locals.Strings.GetValueOrDefault(StayLocal) ?? "") is { Length: > 0 } uuid
        && uuid.Equals(Uuid(w, c), StringComparison.OrdinalIgnoreCase);

    /// <summary>A row of the furniture catalog.</summary>
    public sealed record Ware(int Row, string Placeable, string Name, int Cost, string Function, string Item);

    /// <summary>The furniture the module sells from the home's menu (<see cref="CatalogTable"/>); empty without the table.</summary>
    public static List<Ware> Catalog(World w)
    {
        var list = new List<Ware>();
        if (w.Resources.TwoDA(CatalogTable) is not { } table) return list;
        for (int row = 0; row < table.RowCount; row++)
        {
            string placeable = Cell(table.Get(row, "Placeable"));
            if (placeable.Length == 0 || !w.Resources.Contains(placeable, ResType.Utp)) continue;
            string name = Cell(table.Get(row, "Name"));
            if (uint.TryParse(name, out uint strref)) name = w.Resources.Talk?.Get(strref) ?? name;
            if (name.Length == 0) name = placeable;
            int cost = int.TryParse(Cell(table.Get(row, "Cost")), out int gold) ? Math.Max(0, gold) : 0;
            list.Add(new Ware(row, placeable, name, cost, Cell(table.Get(row, "Function")), Cell(table.Get(row, "Item"))));
        }
        return list;
    }

    static string Cell(string value) => value.Trim() is var v && v != "****" ? v : "";

    /// <summary>Buys one piece of furniture from the catalog into the pack, from inside one's own home.</summary>
    public static bool Buy(World w, Creature c, int row)
    {
        if (c.Area is not { } home || !Owns(w, c, home)) { Tell(w, c, OW_HOME_NOT_HERE); return false; }
        if (Catalog(w).FirstOrDefault(x => x.Row == row) is not { } ware) return false;
        if (c.Gold < ware.Cost) { Tell(w, c, OW_HOME_NO_GOLD); return false; }
        if (ItemFor(w, ware) is not { } item) return false;
        w.Register(item);
        if (!ObjectSerializer.GiveItem(w, c, item)) { w.Destroy(item); return false; }
        Pay(w, c, ware.Cost);
        Tell(w, c, OW_HOME_BOUGHT);
        return true;
    }

    /// <summary>The item a catalog row gives: its blueprint when it names one, else a plain deed the engine makes.</summary>
    static Item? ItemFor(World w, Ware ware)
    {
        if (ware.Item.Length > 0 && w.Items.FromBlueprint(ware.Item) is { } made)
        {
            if (PlaceableOf(made).Length == 0)
            {
                made.Locals.Strings[FurniturePlace] = ware.Placeable;
                made.Locals.Touch(FurniturePlace);
            }
            return made;
        }
        return Deed(w, ware.Placeable, ware.Name);
    }

    /// <summary>BASE_ITEM_MISCSMALL: the base item an engine-made furniture deed is.</summary>
    const int DeedBaseItem = 24;

    /// <summary>A furniture deed: a small item that is set down as the placeable it names, for furniture with no item blueprint.</summary>
    static Item Deed(World w, string placeable, string name)
    {
        var item = w.Items.FromTemplate(new GffStruct()
            .SetInt("BaseItem", DeedBaseItem).SetString("Tag", FurnishTag + placeable).SetInt("Identified", 1));
        item.Name = new LocString(name);
        item.Locals.Strings[FurniturePlace] = placeable;
        item.Locals.Touch(FurniturePlace);
        return item;
    }

    /// <summary>Gives a placed piece the use its catalog row names (bed, light, craft station), unless its blueprint set one.</summary>
    static void Fit(World w, Placeable piece, string placeable)
    {
        if (Catalog(w).FirstOrDefault(x => x.Placeable.Equals(placeable, StringComparison.OrdinalIgnoreCase)) is not { } ware) return;
        string f = ware.Function;
        if (f.Equals("Rest", StringComparison.OrdinalIgnoreCase) && !piece.Locals.Ints.ContainsKey("OW_REST"))
        { piece.Locals.Ints["OW_REST"] = 1; piece.Locals.Touch("OW_REST"); }
        else if (f.Equals("Light", StringComparison.OrdinalIgnoreCase) && !piece.Locals.Ints.ContainsKey("OW_LIGHT"))
        { piece.Locals.Ints["OW_LIGHT"] = 1; piece.Locals.Touch("OW_LIGHT"); }
        else if (f.StartsWith("Craft", StringComparison.OrdinalIgnoreCase) && !piece.Locals.Strings.ContainsKey("OW_CRAFT")
                 && !piece.Locals.Ints.ContainsKey("OW_CRAFT"))
        {
            string kind = f.Contains(':') ? f[(f.IndexOf(':') + 1)..].Trim() : "1";
            piece.Locals.Strings["OW_CRAFT"] = kind.Length > 0 ? kind : "1";
            piece.Locals.Touch("OW_CRAFT");
        }
    }

    /// <summary>The main room opened from nothing (its saved copy is gone): what <see cref="EnterCore"/> builds, without moving the player.</summary>
    static Area? EnterCoreOpen(World w, Creature c)
    {
        var home = AreaInstancing.Create(w, Style(w, c), InstanceTag + c.Id, "") ?? AreaInstancing.Create(w, Blueprint, InstanceTag + c.Id, "");
        if (home != null) FurnishStore(w, home);
        return home;
    }

    static readonly string[] LightFields = { "SunAmbientColor", "SunDiffuseColor", "MoonAmbientColor", "MoonDiffuseColor" };

    /// <summary>
    /// A room whose template names no light at all (every sun and moon colour black) is lit with a plain grey, so a home
    /// cut from a bare template is not pitch dark. A template that sets any colour keeps its own lighting.
    /// </summary>
    static void Light(Area area)
    {
        if (LightFields.Any(f => area.Are.GetInt(f) != 0)) return;
        area.Are.SetDWord("SunAmbientColor", 0x00A0A0A0);
        area.Are.SetDWord("MoonAmbientColor", 0x00A0A0A0);
        area.Are.SetDWord("SunDiffuseColor", 0x00808080);
        area.Are.SetDWord("MoonDiffuseColor", 0x00808080);
    }

    /// <summary>Stamps an area as room <paramref name="room"/> of the player's home.</summary>
    static void Mark(World w, Creature c, Area area, int room)
    {
        area.Locals.Strings[OwnerLocal] = Uuid(w, c);
        area.Locals.Touch(OwnerLocal);
        area.Locals.Strings[PlayerIdLocal] = CampaignDatabase.PlayerId(w, c);
        area.Locals.Touch(PlayerIdLocal);
        area.Locals.Ints[RoomLocal] = room;
        area.Locals.Touch(RoomLocal);
        Light(area);
    }

    /// <summary>Whether the area is this player's home.</summary>
    public static bool Owns(World w, Creature c, Area? area)
    {
        if (area == null) return false;
        string uuid = Uuid(w, c);
        return uuid.Length > 0 && Owner(area).Equals(uuid, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The uuid of the player a home belongs to; "" for an area that is nobody's home.</summary>
    public static string Owner(Area area) => area.Locals.Strings.GetValueOrDefault(OwnerLocal) ?? "";

    /// <summary>
    /// Opens the player's home and puts it in it (claiming one first if it has none): restored from what was saved, or
    /// a fresh copy of the home area. <paramref name="style"/> picks which of <see cref="Styles"/> a new home is a copy
    /// of. Null when the module has no home area to copy.
    /// </summary>
    public static Area? Enter(World w, Creature c, string style = "")
    {
        // Not from a fight: a door that opens in the middle of combat is an escape hatch. Coming back from the home's own
        // room (already in it) is never refused.
        if (!Owns(w, c, c.Area) && !MayLeaveFight(w, c)) return null;
        return EnterCore(w, c, style);
    }

    /// <summary>Not from a fight, nor with a hostile creature close by: a door that opens then is an escape hatch.</summary>
    static bool MayLeaveFight(World w, Creature c)
    {
        if (w.System<OpenWinter.Game.Combat.CombatSystem>().IsInCombat(c)) { Tell(w, c, OW_HOME_COMBAT); return false; }
        if (EnemyNear(w, c)) { Tell(w, c, OW_HOME_ENEMIES); return false; }
        return true;
    }

    /// <summary>A living hostile creature in the same area within <see cref="EnemyRange"/>.</summary>
    internal static bool EnemyNear(World w, Creature c)
    {
        if (c.Area is not { } area) return false;
        foreach (var o in area.ObjectsOf<Creature>())
        {
            if (o == c || o.IsDestroyed || o.IsDead) continue;
            if (Vector3.Distance(o.Position, c.Position) > EnemyRange) continue;
            if (w.Factions.ReputationOf(o, c) <= FactionTable.HostileTo) return true;
        }
        return false;
    }

    static Area? EnterCore(World w, Creature c, string style)
    {
        if (Of(w, c) is { } open)
        {
            if (c.Area != open) Go(w, c, open);
            return open;
        }
        if (!Owned(w, c) && !Claim(w, c, style)) return null;
        string? saved = Record(w, c);
        Area? home = saved is { Length: > 0 } ? Restore(w, saved) : null;
        // A saved home that cannot be read used to be replaced by an empty room without a word: the furniture was gone
        // and the player had no way to tell a broken record from a home they had emptied themselves.
        if (home == null && saved is { Length: > 0 }) Keep(w, c, saved);
        // The tag names the player this copy was made for (the DM's view reads the owner from it); a restored area still
        // carries the one it was saved with, made for an earlier session of the same player.
        if (home != null) home.Tag = InstanceTag + c.Id;
        bool fresh = home == null;
        // The style the player picked is tried first; a module that no longer ships that area falls back to the template
        // rather than leaving them with no home at all.
        if (fresh && !Style(w, c).Equals(Blueprint, StringComparison.OrdinalIgnoreCase))
            home = AreaInstancing.Create(w, Style(w, c), InstanceTag + c.Id, "");
        home ??= AreaInstancing.Create(w, Blueprint, InstanceTag + c.Id, "");
        if (home == null)
        {
            Tell(w, c, OW_HOME_NONE);
            return null;
        }
        if (fresh) FurnishStore(w, home);
        Light(home);
        home.Locals.Strings[OwnerLocal] = Uuid(w, c);
        home.Locals.Touch(OwnerLocal);
        home.Locals.Strings[PlayerIdLocal] = CampaignDatabase.PlayerId(w, c);
        home.Locals.Touch(PlayerIdLocal);
        // Where to come back to: outside the home, before going in.
        // Not from inside another home: a visitor going to their own house keeps the way back they came by, rather than
        // being sent back into the house they were visiting.
        if (c.Area is { } from && Owner(from).Length == 0)
        {
            c.Locals.Locations[BackLocal] = c.Location;
            c.Locals.Touch(BackLocal);
        }
        Go(w, c, home);
        Tell(w, c, OW_HOME_ENTER);
        return home;
    }

    /// <summary>Saves what is in the player's home, whole, under its name; nothing when the area is not its home.</summary>
    public static void Save(World w, Creature c, Area area)
    {
        if (!Owns(w, c, area)) return;
        string playerId = CampaignDatabase.PlayerId(w, c);
        if (playerId.Length == 0) return;
        area.Locals.Strings[PlayerIdLocal] = playerId;
        area.Locals.Touch(PlayerIdLocal);
        Store(w, playerId, area);
    }

    /// <summary>
    /// Who besides the owner may be in <paramref name="home"/> (a fork addition): <see cref="AccessClosed"/> nobody,
    /// <see cref="AccessParty"/> the owner's associates, <see cref="AccessOpen"/> anyone. A home never set is closed.
    /// </summary>
    public static int Access(Area? home) => home?.Locals.Ints.GetValueOrDefault(AccessLocal) ?? AccessClosed;

    /// <summary>The owner sets who may visit, from inside their own home; false when they are not in it.</summary>
    public static bool SetAccess(World w, Creature c, int level)
    {
        if (level is < AccessClosed or > AccessOpen) return false;
        if (c.Area is not { } home || !Owns(w, c, home) || RoomOf(home) != 0) return false;
        home.Locals.Ints[AccessLocal] = level;
        Save(w, c, home);
        return true;
    }

    /// <summary>Whether a guest may stand in <paramref name="home"/> under its access setting.</summary>
    static bool MayStay(World w, Area home, Creature guest)
    {
        int access = Access(home);
        if (access >= AccessOpen) return true;
        if (access < AccessParty) return false;
        return OwnerOf(w, home) is { } owner && AssociateService.AllAssociates(w, owner).Contains(guest);
    }

    /// <summary>The creature that owns <paramref name="home"/>, when it is still in the world.</summary>
    static Creature? OwnerOf(World w, Area home) =>
        Saves(w).ByUuid(Owner(home)) is Creature { IsDestroyed: false } owner ? owner : null;

    /// <summary>
    /// Puts <paramref name="guest"/> in <paramref name="owner"/>'s home when its access lets them in (a fork addition).
    /// The home has to be open already: a visit never builds one out of the saved copy, so nobody can pull somebody
    /// else's house into memory by knocking.
    /// </summary>
    public static bool Visit(World w, Creature guest, Creature owner)
    {
        if (guest == owner) return Enter(w, guest) != null;
        if (Of(w, owner) is not { } home) return false;
        if (!MayStay(w, home, guest))
        {
            Tell(w, guest, OW_HOME_LOCKED);
            return false;
        }
        if (!MayLeaveFight(w, guest)) return false;
        if (guest.Area is { } from && Owner(from).Length == 0)
        {
            guest.Locals.Locations[BackLocal] = guest.Location;
            guest.Locals.Touch(BackLocal);
        }
        Go(w, guest, home);
        return true;
    }

    /// <summary>
    /// Saves a home whose owner is no longer in the world, under the player key the area remembers; false when the area
    /// never held one (never opened for anybody, so nothing in it is worth keeping).
    /// </summary>
    public static bool SaveClosed(World w, Area area)
    {
        if (area.Locals.Strings.GetValueOrDefault(PlayerIdLocal) is not { Length: > 0 } playerId) return false;
        Store(w, playerId, area);
        return true;
    }

    /// <summary>
    /// What of the home is saved: the whole area but the associates standing in it. A henchman, companion, familiar or
    /// summon that walked in with its master belongs to the master, not to the room; saved here it would wait in the
    /// home next time beside the one that still follows (a group report: "two more followers at home"). One told to
    /// <see cref="Stay"/> has left its master's party and is kept.
    /// </summary>
    public static Aurora.Formats.GffStruct Snapshot(World w, Area area) =>
        ObjectSerializer.AreaCaf(w, area, o => o is not Creature { Master: not GameObject.InvalidId });

    static void Store(World w, string playerId, Area area)
    {
        var caf = Snapshot(w, area);
        byte[] packed = CompressedBuffer.Wrap("CPDB", Encoding.UTF8.GetBytes(GffJson.ToJson(caf, "CAF ").ToJsonString()));
        CampaignDatabase.Write(w, Campaign, ColumnOf(area), playerId, CampaignDatabase.TypeString, (q, i) => q.BindBlob(i, packed), compressed: true);
    }

    /// <summary>
    /// Saves the home, puts the player back where it came home from and closes the copy once it is empty; false when the
    /// player is not in a home of its own.
    /// </summary>
    public static bool Leave(World w, Creature c)
    {
        if (c.Area is not { } home || Owner(home).Length == 0) return false;
        // A visitor has no house of their own to save; they only go back to where they came from.
        if (Owns(w, c, home)) Save(w, c, home);
        Location? back = Back(w, c) ?? ModuleEntry(w);
        if (c.Locals.Locations.Remove(BackLocal)) c.Locals.Touch(BackLocal);
        Tell(w, c, OW_HOME_LEAVE);
        ActionQueues.Clear(w, c);
        Movement.Stop(c);
        if (back is { } dest) w.Jump(c, dest);
        bool owner = Owns(w, c, home);
        int tries = 0;
        void Close()
        {
            if (home.IsDestroyed || home.Objects.Any(o => o is Creature { IsPC: true })) return;
            // The companions go back with their master; while it is still loading the place it went to, the house waits.
            if (SendFollowersOut(w, home, last: ++tries > FollowerWaitTries, fallback: back)) { w.After(FollowerWait, Close); return; }
            // A guest going last closes a house whose owner may be gone: write it out first, or what is in it is lost.
            if (!owner) SaveClosed(w, home);
            AreaInstancing.Destroy(w, home);
        }
        w.After(0, Close);
        return true;
    }

    /// <summary>How often, and how many times, a closing home looks again for a master still loading its new area.</summary>
    const double FollowerWait = 0.5;
    const int FollowerWaitTries = 240;

    /// <summary>
    /// Sends the associates still standing in a home after their master (henchmen, companions, familiars, summons) to
    /// where the master is now, so they come back with it to the place it came home from instead of being closed in with
    /// the house (a player leaves before its associates follow: they jump once its client has loaded the area). True
    /// while one's master is between areas, and the house must wait; with <paramref name="last"/> they are sent to
    /// <paramref name="fallback"/> instead. One that stays home (<see cref="Stay"/>) has no master and is left.
    /// </summary>
    public static bool SendFollowersOut(World w, Area home, bool last = false, Location? fallback = null)
    {
        bool waiting = false;
        foreach (var a in home.Objects.OfType<Creature>().Where(o => !o.IsPC && !o.IsDestroyed && o.Master != GameObject.InvalidId).ToList())
        {
            if (w.Get(a.Master) is not Creature { IsDestroyed: false } master || master.Area == home) continue;
            Location? to = master.Area != null ? master.Location : last ? fallback : null;
            if (to is not { } dest) { waiting = true; continue; }
            ActionQueues.Clear(w, a);
            Movement.Stop(a);
            w.Jump(a, dest, teleport: false);
        }
        return waiting;
    }

    /// <summary>
    /// The upkeep pass: sends out whoever stands in a home that is not theirs, and closes the copies nobody is in,
    /// saving them first when their owner can still be found.
    /// </summary>
    public static void Sweep(World w, bool saveOccupied = false)
    {
        foreach (var home in w.Areas.Where(a => Owner(a).Length > 0).ToList())
        {
            foreach (var guest in home.Objects.OfType<Creature>().Where(o => o.IsPC && !o.IsDestroyed).ToList())
                if (!Owns(w, guest, home) && !MayStay(w, home, guest)) SendOut(w, guest);
            if (home.Objects.Any(o => o is Creature { IsPC: true }))
            {
                // Somebody is home and may stay for hours: write it out now and then, so a crash does not take what was
                // put in it since they came in. (A home never opened for anybody holds no key and is left alone.)
                if (saveOccupied) SaveClosed(w, home);
                continue;
            }
            // The owner is elsewhere but still here: save what changed and close the copy until it comes back.
            if (SendFollowersOut(w, home)) continue;   // a master still loading the area it went to: close it next time
            if (Saves(w).ByUuid(Owner(home)) is Creature { IsDestroyed: false } owner && owner.Player != null)
            {
                Save(w, owner, home);
                AreaInstancing.Destroy(w, home);
                continue;
            }
            // The owner left the world (logged out, or the link dropped without Leave): the copy is the only place what
            // is in it exists, so save it under the key the area remembers and only then close it. An area that never
            // held a key was never opened for anybody, and is left standing.
            if (SaveClosed(w, home)) AreaInstancing.Destroy(w, home);
        }
    }

    /// <summary>
    /// Puts the module's store box in a home that was just made: a placeable with an inventory, standing just beside the
    /// spot a player arrives on. A home restored from a save already carries the box it was saved with, so this runs only
    /// for a new one, and nothing happens when the module has no box to give.
    /// </summary>
    static void FurnishStore(World w, Area home)
    {
        if (w.Resources.ReadGff(StoreBlueprint, ResType.Utp) is not { } utp) return;
        Location entry = SpotIn(home);
        var beside = new Location(entry.Area, entry.Position + new Vector3(1.5f, 0f, 0f), entry.FacingDegrees);
        if (ObjectSerializer.Deserialize(w, utp, "UTP", beside, null, loadObjectState: true) is not Placeable box) return;
        box.Tag = StoreTag;
    }

    /// <summary>Whether the object is furniture: an item that can be set down, or a placeable that can be taken back.</summary>
    public static bool IsFurniture(GameObject o) => o switch
    {
        Item item => PlaceableOf(item).Length > 0,
        Placeable piece => ItemOf(piece).Length > 0,
        _ => false,
    };

    /// <summary>How far from the player a piece of furniture may be set down, in metres.</summary>
    public const float Reach = 3f;

    /// <summary>Sets furniture down (an item) or takes it back (a placeable); false when it is neither.</summary>
    public static bool Furnish(World w, Creature c, GameObject? o) => o switch
    {
        Item item => Place(w, c, item),
        Placeable piece => Retrieve(w, c, piece),
        _ => false,
    };

    /// <summary>
    /// Puts the furniture item down where the player stands, as the placeable it names, and spends the item; false when
    /// the item names no placeable the module has.
    /// </summary>
    public static bool Place(World w, Creature c, Item item) => Place(w, c, item, c.Location);

    /// <summary>
    /// Puts the furniture item down at a chosen spot, which is what a placement mode needs: the piece goes where the
    /// player is aiming rather than onto their own feet. The spot has to be in the area the player is in and within
    /// <see cref="Reach"/> of them, so a client cannot furnish a room from across the module.
    /// </summary>
    public static bool Place(World w, Creature c, Item item, Location at)
    {
        if (c.Area is not { } area || at.Area != area.Id) return false;
        if (PlaceableOf(item) is not { Length: > 0 } resref) return false;
        // Furniture belongs to a home: set down in a town square or in somebody else's room it would stand there for good
        // (the area is not saved) or be the guest's to keep.
        if (!Owns(w, c, area)) { Tell(w, c, OW_HOME_NOT_HERE); return false; }
        if ((at.Position - c.Position).Length() > Reach) return false;
        if (!Inside(area, at.Position)) return false;
        if (!Fits(area, at.Position)) { Tell(w, c, OW_HOME_BLOCKED); return false; }
        if (Count(area) >= Limit(w, area)) { Tell(w, c, OW_HOME_FULL); return false; }
        if (w.Resources.ReadGff(resref, ResType.Utp) is not { } utp) return false;
        if (ObjectSerializer.Deserialize(w, utp, "UTP", at, null, loadObjectState: true) is not Placeable piece) return false;
        piece.Tag = item.Tag.StartsWith(FurnishTag, StringComparison.OrdinalIgnoreCase) ? item.Tag : FurnishTag + item.ResRef;
        // An item with a blueprint comes back as that blueprint; an engine-made deed is remade from the placeable it names.
        piece.Locals.Strings[FurnitureItem] = item.ResRef.Length > 0 && w.Resources.Contains(item.ResRef, ResType.Uti)
            ? item.ResRef : DeedMark + resref + "|" + item.Name.Resolve(w.Resources.Talk);
        piece.Locals.Touch(FurnitureItem);
        Fit(w, piece, resref);
        // One piece of furniture per item: a stack gives one piece up.
        if (item.StackSize > 1) { item.StackSize--; w.Inventory.Changed(item); }
        else w.Inventory.DestroyItem(item);
        Tell(w, c, OW_HOME_SET_DOWN);
        Save(w, c, area);
        return true;
    }

    /// <summary>
    /// Takes the placeable back into the player's pack as the item it names and removes the placeable; false when it is
    /// not furniture or the module no longer has that item.
    /// </summary>
    public static bool Retrieve(World w, Creature c, Placeable piece)
    {
        if (ItemOf(piece) is not { Length: > 0 } resref) return false;
        // Only from one's own room: a guest of an open home must not walk off with the owner's furniture, and a piece of
        // furniture standing anywhere else is not this player's to take.
        if (c.Area is not { } home || !Owns(w, c, home) || piece.Area?.Id != home.Id)
        {
            Tell(w, c, OW_HOME_NOT_HERE);
            return false;
        }
        // A chest or a cupboard keeps what is in it: taking it up would destroy the contents with the placeable.
        if (piece.HasInventory && piece.Inventory.Count > 0)
        {
            Tell(w, c, OW_HOME_NOT_EMPTY);
            return false;
        }
        if (ItemBack(w, resref) is not { } item) return false;
        w.Register(item);
        if (!ObjectSerializer.GiveItem(w, c, item)) { w.Destroy(item); return false; }
        w.Destroy(piece);
        Tell(w, c, OW_HOME_PICKED_UP);
        Save(w, c, home);
        return true;
    }

    /// <summary>
    /// Turns a piece of furniture standing in the player's own home. Placing aims by where the player points, so the
    /// heading it lands with is a guess; this lets it be squared up afterwards, and the turned heading is part of the
    /// saved area like everything else in it.
    /// </summary>
    public static bool Turn(World w, Creature c, Placeable piece, float degrees)
    {
        if (c.Area is not { } home || !Owns(w, c, home)) return false;
        if (piece.Area?.Id != home.Id || !IsFurniture(piece)) return false;
        if (float.IsNaN(degrees) || MathF.Abs(degrees) > 359f) return false;
        piece.FacingDegrees += degrees;
        Save(w, c, home);
        return true;
    }

    /// <summary>
    /// Rebuilds the player's home from the module's current template (<paramref name="style"/> picks which, else the one
    /// they have): every piece of furniture goes back into the pack as its item, and what the store box held goes with it,
    /// then the room is closed, its record cleared and a fresh copy opened. A pack has no size limit here, so nothing needs
    /// to be left behind. Refused while anyone else is in the room. False when the player is not in their own home.
    /// </summary>
    public static bool Refurbish(World w, Creature c, string style = "")
    {
        if (c.Area is not { } home || !Owns(w, c, home) || RoomOf(home) != 0) return false;
        if (home.Objects.OfType<Creature>().Any(o => o.IsPC && o != c && !o.IsDestroyed))
        {
            Tell(w, c, OW_HOME_REFURBISH_BUSY);
            return false;
        }
        foreach (var piece in home.ObjectsOf<Placeable>().Where(p => p.HasInventory && p.Inventory.Count > 0).ToList())
            foreach (var held in piece.Inventory.ToList())
            {
                piece.Inventory.Remove(held);
                if (!ObjectSerializer.GiveItem(w, c, held)) { piece.Inventory.Add(held); return false; }
            }
        foreach (var piece in home.ObjectsOf<Placeable>().Where(IsFurniture).ToList())
            if (ItemBack(w, ItemOf(piece)) is { } item)
            {
                w.Register(item);
                if (!ObjectSerializer.GiveItem(w, c, item)) { w.Destroy(item); return false; }
                w.Destroy(piece);
            }
        // Out of the old room, then it is closed and forgotten; Enter builds the new one the way it builds a first home.
        Location? back = Back(w, c) ?? ModuleEntry(w);
        if (c.Locals.Locations.Remove(BackLocal)) c.Locals.Touch(BackLocal);
        ActionQueues.Clear(w, c);
        Movement.Stop(c);
        if (back is { } dest) w.Jump(c, dest);
        AreaInstancing.Destroy(w, home);
        CampaignDatabase.Set(w, Campaign, Name, c, CampaignDatabase.TypeString, (q, i) => q.BindText(i, ""));
        Use(w, c, style);
        if (EnterCore(w, c, "") == null) return false;
        Tell(w, c, OW_HOME_REFURBISHED);
        return true;
    }

    /// <summary>
    /// The players whose homes the guest may step into right now: the home is standing open and its access lets the guest
    /// stay. Offered by name; a visit never opens a home that is closed.
    /// </summary>
    public static List<Creature> Visitable(World w, Creature guest)
    {
        var list = new List<Creature>();
        foreach (var home in w.Areas)
            if (Owner(home).Length > 0 && RoomOf(home) == 0 && OwnerOf(w, home) is { } owner && owner != guest && MayStay(w, home, guest))
                list.Add(owner);
        return list;
    }

    /// <summary>
    /// Gives a character's home up for good: the saved room, the chosen style and the offer answer are deleted, so the
    /// character is a stranger to housing again. For an admin or a script clearing out a deleted character; nothing calls
    /// it by itself, because an old home is a small compressed record and losing one by guesswork costs more than keeping
    /// it. Refused (false) while the character stands in a home with anyone in it.
    /// </summary>
    public static bool Forget(World w, Creature c)
    {
        string uuid = Uuid(w, c);
        var open = uuid.Length == 0 ? [] : w.Areas.Where(a => Owner(a).Equals(uuid, StringComparison.OrdinalIgnoreCase)).ToList();
        if (open.Any(h => h.Objects.Any(o => o is Creature { IsPC: true } p && p != c))) return false;
        if (c.Area is { } here && open.Contains(here)) Leave(w, c);
        foreach (var room in open)
            if (!room.IsDestroyed) AreaInstancing.Destroy(w, room);
        var names = new List<string> { Name, Broken, StyleName, OfferedName, RoomsName, YardName };
        for (int n = 1; n <= MaxExtraRooms; n++) names.Add(RoomName + n);
        foreach (var name in names)
            CampaignDatabase.Delete(w, Campaign, name, c);
        return true;
    }

    /// <summary>The campaign column remembering that the player has been asked whether to take a home.</summary>
    public const string OfferedName = "home_offered";

    /// <summary>Whether the player has already been offered a home (took it or said later).</summary>
    public static bool Offered(World w, Creature c) =>
        CampaignDatabase.Get(w, Campaign, OfferedName, c, CampaignDatabase.TypeString, v => v.Text(), "") == "1";

    /// <summary>Remembers the offer was made, so the player is not asked again on every login.</summary>
    public static void MarkOffered(World w, Creature c) =>
        CampaignDatabase.Set(w, Campaign, OfferedName, c, CampaignDatabase.TypeString, (q, i) => q.BindText(i, "1"));

    /// <summary>
    /// The pieces of furniture standing in the player's own home; empty when they are somewhere else. A piece aimed at
    /// and set down can end up behind the player, so the ring lists them to walk back to.
    /// </summary>
    public static List<Placeable> Furniture(World w, Creature c) =>
        c.Area is { } home && Owns(w, c, home)
            ? home.ObjectsOf<Placeable>().Where(IsFurniture).ToList()
            : [];

    /// <summary>How many pieces of furniture the home holds now.</summary>
    static int Count(Area home) => home.ObjectsOf<Placeable>().Count(IsFurniture);

    /// <summary>How many pieces the home may hold: its own allowance, else <see cref="MaxFurniture"/>.</summary>
    public static int Limit(World w, Area home)
    {
        if (home.Locals.Ints.TryGetValue(LimitLocal, out int own) && own > 0) return own;
        // A big house holds more than a bedsit: the styles table's optional Limit column, by the area the home is a copy of.
        if (w.Resources.TwoDA(StylesTable) is { } table)
            for (int row = 0; row < table.RowCount; row++)
                if (table.Get(row, "Home").Trim().Equals(home.SourceResRef, StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(table.Get(row, "Limit"), out int styled) && styled > 0)
                    return styled;
        return MaxFurniture;
    }

    /// <summary>
    /// Whether furniture can stand at the spot: on floor the walkmesh knows (when the area has one: a bare area has no mesh
    /// to ask) and not on top of another piece.
    /// </summary>
    static bool Fits(Area area, Vector3 at)
    {
        if (area.Walkmesh.TriangleCount > 0 && area.Walkmesh.GroundHeight(at.X, at.Y, at.Z, 2f, noPlaceables: true) == null)
            return false;
        foreach (var other in area.ObjectsOf<Placeable>())
            if (!other.IsDestroyed && IsFurniture(other) && (other.Position - at).Length() < Spacing) return false;
        return true;
    }

    /// <summary>Whether a spot is within the area's tiles (ten metres to a tile), not out in the void around it.</summary>
    static bool Inside(Area area, Vector3 at) =>
        !float.IsNaN(at.X) && !float.IsNaN(at.Y) && at.X >= 0 && at.Y >= 0 && at.X < area.Width * 10f && at.Y < area.Height * 10f;

    static PersistenceSystem Saves(World w) => w.System<PersistenceSystem>();

    static string Uuid(World w, Creature c) => Saves(w).GetUuid(c);

    static string PlaceableOf(Item item) => item.Locals.Strings.GetValueOrDefault(FurniturePlace) ?? "";

    /// <summary>The item a placed piece is taken back as: its blueprint, or the deed it was made from.</summary>
    static Item? ItemBack(World w, string from)
    {
        if (!from.StartsWith(DeedMark, StringComparison.Ordinal)) return w.Items.FromBlueprint(from);
        string rest = from[DeedMark.Length..];
        int bar = rest.IndexOf('|');
        string placeable = bar < 0 ? rest : rest[..bar];
        string name = bar < 0 ? placeable : rest[(bar + 1)..];
        return placeable.Length > 0 ? Deed(w, placeable, name) : null;
    }

    static string ItemOf(Placeable piece) => piece.Locals.Strings.GetValueOrDefault(FurnitureItem) ?? "";

    /// <summary>
    /// Sets a saved home aside when it cannot be rebuilt. The record is moved to <see cref="Broken"/> under the same
    /// player key (an admin can read it out of the campaign database) and the player is told, so an unreadable save
    /// looks different from a home they emptied themselves.
    /// </summary>
    static void Keep(World w, Creature c, string json)
    {
        string playerId = CampaignDatabase.PlayerId(w, c);
        // A second broken record does not overwrite the first: the later ones are kept as home_broken_2, _3...
        string name = Broken;
        for (int n = 2; CampaignDatabase.Get(w, Campaign, name, c, CampaignDatabase.TypeString, v => v.Text(), null) != null; n++)
            name = Broken + "_" + n;
        if (playerId.Length > 0)
            CampaignDatabase.Write(w, Campaign, name, playerId, CampaignDatabase.TypeString,
                (q, i) => q.BindText(i, json));
        Tell(w, c, OW_HOME_BROKEN);
    }

    /// <summary>What is saved under the player's home name; null when nothing is.</summary>
    static string? Record(World w, Creature c) =>
        CampaignDatabase.Get(w, Campaign, Name, c, CampaignDatabase.TypeString, v => v.Text(), null);

    /// <summary>The saved home, rebuilt as an area standing in the world; null when it cannot be read.</summary>
    static Area? Restore(World w, string json)
    {
        try
        {
            if (JsonNode.Parse(json) is not { } node) return null;
            var caf = GffJson.FromJson(node, out string type);
            var area = ObjectSerializer.Deserialize(w, caf, type, Location.Invalid, null, loadObjectState: true) as Area;
            if (area != null) DropStrayCopies(w, area);
            return area;
        }
        catch (Exception e) when (e is JsonException or FormatException or InvalidCastException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>
    /// Homes saved before followers were left out of the save (F8-76) hold copies of the companions that walked in with
    /// their master: creatures that never stayed (<see cref="StayLocal"/>) and that the home's own area does not place.
    /// They are taken away when the home comes back; the module's own creatures and those told to stay are kept.
    /// </summary>
    public static void DropStrayCopies(World w, Area home)
    {
        var placed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (w.Resources.ReadGff(home.ResRef, ResType.Git) is { } git)
            foreach (var s in git.GetList("Creature List"))
            {
                placed.Add(s.GetString("Tag"));
                placed.Add(s.GetString("TemplateResRef"));
            }
        foreach (var o in home.Objects.OfType<Creature>().Where(o => !o.IsPC && !o.IsDestroyed).ToList())
        {
            if ((o.Locals.Strings.GetValueOrDefault(StayLocal) ?? "").Length > 0) continue;
            if (placed.Contains(o.Tag) || o.ResRef.Length > 0 && placed.Contains(o.ResRef)) continue;
            w.Destroy(o);
        }
    }

    static void Go(World w, Creature c, Area home)
    {
        var to = SpotIn(home);
        ActionQueues.Clear(w, c);
        Movement.Stop(c);
        w.Jump(c, to);
    }

    /// <summary>Where a player arriving home stands: the entry waypoint, else the first waypoint, else the middle.</summary>
    static Location SpotIn(Area home)
    {
        var mark = home.Objects.OfType<Waypoint>().FirstOrDefault(o => !o.IsDestroyed && o.Tag.Equals(EntryTag, StringComparison.OrdinalIgnoreCase))
                   ?? home.Objects.OfType<Waypoint>().FirstOrDefault(o => !o.IsDestroyed);
        return new Location(home.Id, mark?.Position ?? new Vector3(home.Width * 5f, home.Height * 5f, 0), mark?.FacingDegrees ?? 0);
    }

    /// <summary>Where the player came home from, when that area still stands.</summary>
    static Location? Back(World w, Creature c) =>
        c.Locals.Locations.TryGetValue(BackLocal, out var back) && w.Get(back.Area) is Area ? back : null;

    /// <summary>The module's entry area and place, for a player whose own way back is gone.</summary>
    static Location? ModuleEntry(World w) =>
        w.Areas.FirstOrDefault(a => a.ResRef.Equals(w.Module.EntryArea, StringComparison.OrdinalIgnoreCase)) is { } area
            ? new Location(area.Id, w.Module.EntryPosition, 0)
            : null;

    /// <summary>Sends a player out of a home that is not theirs: to its own home, else to the module's entry.</summary>
    static void SendOut(World w, Creature c)
    {
        Tell(w, c, OW_HOME_NOT_YOURS);
        if (Of(w, c) is { } own && own != c.Area) { Go(w, c, own); return; }
        if (ModuleEntry(w) is not { } entry) return;
        ActionQueues.Clear(w, c);
        Movement.Stop(c);
        w.Jump(c, entry);
    }

    static void Tell(World w, Creature c, string text)
    {
        if (c.IsPC) w.Output?.SendMessage(c, text);
    }
}
