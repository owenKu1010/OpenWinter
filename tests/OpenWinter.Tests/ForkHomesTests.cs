using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.WorldObjects;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// <see cref="ForkHomes"/>: a player's own home, what is saved in it and the furniture in it. The module is built in a
/// temporary folder, so these run without a game installation.
/// </summary>
public class ForkHomesTests : IDisposable
{
    /// <summary>The module's entry area (the one a player starts in).</summary>
    const string Start = "home_start";

    /// <summary>The area a home is a copy of (<see cref="ForkHomes.Blueprint"/>).</summary>
    const string HomeArea = ForkHomes.Blueprint;

    /// <summary>The furniture resref used by the tests: a placeable and the item that is set down as it.</summary>
    const string Chair = "ow_furn_chair";

    /// <summary>A second home style the module offers, next to the template.</summary>
    const string BigHome = "ow_home_big";

    readonly string _root = Path.Combine(Path.GetTempPath(), "openwinter-home-" + Guid.NewGuid().ToString("N"));
    readonly List<World> _worlds = new();

    /// <summary>Whether the module file has been written: a second world reuses it rather than rewriting it.</summary>
    bool _moduleWritten;

    public void Dispose()
    {
        foreach (var w in _worlds) w.System<PersistenceSystem>().Dispose();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
    }

    sealed class NullConnection : IConnection
    {
        public int Id => 1;
        public bool IsConnected => true;
        public void Send(byte[] message, bool reliable = true) { }
        public bool TryReceive(out byte[] message) { message = Array.Empty<byte>(); return false; }
        public void Disconnect() { }
    }

    /// <summary>A module with an entry area, the area homes are copied from and one piece of furniture.</summary>
    World NewWorld(bool withHome = true)
    {
        string module = Path.Combine(_root, "modules", withHome ? "homes.mod" : "bare.mod");
        if (!withHome)
        {
            // Request 449: a module of somebody else's, with no home area of its own.
            Directory.CreateDirectory(Path.Combine(_root, "modules"));
            File.WriteAllBytes(module, Erf.Write([
                new ErfEntry("module", ResType.Ifo, Gff.Write(ModuleInfo(), "IFO ")),
                new ErfEntry(Start, ResType.Are, Gff.Write(AreaGff(Start), "ARE ")),
                new ErfEntry(Start, ResType.Git, Gff.Write(new GffStruct(), "GIT ")),
            ], "MOD "));
            var bare = new World(ResMan.ForModule(new GamePaths(_root, _root), module));
            _worlds.Add(bare);
            bare.LoadModule();
            bare.System<PersistenceSystem>().RootOverride = Path.Combine(_root, "writes");
            return bare;
        }
        // The module file is written once and then kept open by every world that loads it, so a test that wants a
        // second world (a restart) shares this one instead of writing over it.
        if (!_moduleWritten)
        {
            Directory.CreateDirectory(Path.Combine(_root, "modules"));
            File.WriteAllBytes(module, Erf.Write([
            new ErfEntry("module", ResType.Ifo, Gff.Write(ModuleInfo(), "IFO ")),
            new ErfEntry(Start, ResType.Are, Gff.Write(AreaGff(Start), "ARE ")),
            new ErfEntry(Start, ResType.Git, Gff.Write(new GffStruct(), "GIT ")),
            new ErfEntry(HomeArea, ResType.Are, Gff.Write(AreaGff(HomeArea), "ARE ")),
            new ErfEntry(HomeArea, ResType.Git, Gff.Write(HomeGit(), "GIT ")),
            new ErfEntry(Chair, ResType.Uti, Gff.Write(ChairItem(), "UTI ")),
            new ErfEntry(Chair, ResType.Utp, Gff.Write(ChairPlaceable(), "UTP ")),
            new ErfEntry(ForkHomes.StoreBlueprint, ResType.Utp, Gff.Write(StoreBox(), "UTP ")),
            new ErfEntry(ForkHomes.StylesTable, ResType.TwoDA, HomeStyles()),
            ], "MOD "));
            _moduleWritten = true;
        }
        var world = new World(ResMan.ForModule(new GamePaths(_root, _root), module));
        _worlds.Add(world);
        // No nwscript.nss without a game installation: the world runs with no scripts, which is all a home needs.
        world.LoadModule();
        world.System<PersistenceSystem>().RootOverride = Path.Combine(_root, "writes");
        return world;
    }

    static GffStruct ModuleInfo() => new GffStruct()
        .SetLocString("Mod_Name", new LocString("Homes"))
        .SetResRef("Mod_Entry_Area", Start)
        .SetFloat("Mod_Entry_X", 6).SetFloat("Mod_Entry_Y", 6)
        .SetFloat("Mod_Entry_Dir_X", 1)
        .SetList("Mod_Area_list", [new GffStruct().SetResRef("Area_Name", Start)]);

    static GffStruct AreaGff(string tag) => new GffStruct()
        .SetString("Tileset", "tde01").SetInt("Width", 2).SetInt("Height", 2)
        .SetString("Tag", tag).SetLocString("Name", new LocString(tag))
        .SetList("Tile_List", Enumerable.Range(0, 4).Select(_ => new GffStruct().SetInt("Tile_ID", 4)).ToList());

    /// <summary>The home area's GIT: the waypoint a player arriving home stands on.</summary>
    static GffStruct HomeGit() => new GffStruct().SetList("WaypointList", [
        new GffStruct().SetString("Tag", ForkHomes.EntryTag).SetString("TemplateResRef", "nw_waypoint001")
            .SetFloat("XPosition", 3).SetFloat("YPosition", 4).SetFloat("ZPosition", 0)
            .SetFloat("XOrientation", 1).SetFloat("YOrientation", 0),
    ]);

    static GffStruct Local(string name, string value) =>
        new GffStruct().SetString("Name", name).SetInt("Type", 3).SetString("Value", value);

    /// <summary>The furniture item: a chair that is set down as the placeable of the same name.</summary>
    static GffStruct ChairItem() => new GffStruct()
        .SetString("TemplateResRef", Chair).SetString("Tag", ForkHomes.FurnishTag + "chair").SetInt("BaseItem", 0)
        .SetLocString("LocalizedName", new LocString("Oak Chair"))
        .SetList("VarTable", [Local(ForkHomes.FurniturePlace, Chair)]);

    /// <summary>The placeable a chair item turns into.</summary>
    static GffStruct ChairPlaceable() => new GffStruct()
        .SetString("TemplateResRef", Chair).SetString("Tag", ForkHomes.FurnishTag + "chair").SetInt("Appearance", 0)
        .SetLocString("LocalizedName", new LocString("Oak Chair"));

    /// <summary>The module's home styles: the template, and a bigger one a player may pick instead.</summary>
    static byte[] HomeStyles() => System.Text.Encoding.UTF8.GetBytes(
        "2DA V2.0\n\n    Home\n0   " + HomeArea + "\n1   " + BigHome + "\n");

    /// <summary>The module's store box: a placeable with an inventory, which every new home is furnished with.</summary>
    static GffStruct StoreBox() => new GffStruct()
        .SetString("TemplateResRef", ForkHomes.StoreBlueprint).SetString("Tag", ForkHomes.StoreTag)
        .SetInt("Appearance", 0).SetInt("HasInventory", 1).SetList("InventoryList", [])
        .SetLocString("LocalizedName", new LocString("Store Box"));

    /// <summary>A player standing in the module's entry area, playing as <paramref name="name"/>.</summary>
    Creature Player(World world, string name)
    {
        var start = world.Areas.First(a => a.ResRef.Equals(Start, StringComparison.OrdinalIgnoreCase));
        var c = new Creature
        {
            Tag = name,
            Name = new LocString(name),
            Player = new PlayerSession { Connection = new NullConnection(), PlayerName = name },
            Gold = 100000,
        };
        world.AddToArea(c, start, new Vector3(6, 6, 0), 0);
        return c;
    }

    /// <summary>A chair in the player's pack.</summary>
    static Item ChairInPack(World world, Creature c)
    {
        var item = world.Items.FromBlueprint(Chair);
        Assert.NotNull(item);
        world.Register(item);
        Assert.True(ObjectSerializer.GiveItem(world, c, item));
        return item;
    }

    [Fact]
    public void ANewHomeComesWithTheModulesStoreBox()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var home = ForkHomes.Enter(world, pc);

        Assert.NotNull(home);
        var box = Assert.Single(home!.ObjectsOf<Placeable>(), p => p.Tag == ForkHomes.StoreTag);
        // The box is part of the room, not furniture: it cannot be taken back into the pack.
        Assert.False(ForkHomes.IsFurniture(box));
        // Coming home again opens the same copy, so the box is not added twice.
        ForkHomes.Enter(world, pc);
        Assert.Single(home.ObjectsOf<Placeable>(), p => p.Tag == ForkHomes.StoreTag);
    }

    [Fact]
    public void TheModuleCanOfferMoreThanOneKindOfHome()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");

        // The table lists the template and a bigger one; a player who has not chosen is on the first.
        Assert.Equal([HomeArea, BigHome], ForkHomes.Styles(world));
        Assert.Equal(HomeArea, ForkHomes.Style(world, pc));

        // Picking one is remembered, so the next home built is that one.
        Assert.True(ForkHomes.Claim(world, pc, BigHome));
        Assert.Equal(BigHome, ForkHomes.Style(world, pc));

        // A style the module does not offer is ignored rather than leaving the player without a home.
        var other = Player(world, "other");
        Assert.True(ForkHomes.Claim(world, other, "no_such_style"));
        Assert.Equal(HomeArea, ForkHomes.Style(world, other));
    }

    [Fact]
    public void ClaimGivesThePlayerAHomeToFill()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        Assert.False(ForkHomes.Owned(world, pc));

        Assert.True(ForkHomes.Claim(world, pc));
        Assert.True(ForkHomes.Owned(world, pc));
        // Claiming twice changes nothing: a player has one home.
        Assert.False(ForkHomes.Claim(world, pc));
        // Claimed but not entered: no copy stands open yet.
        Assert.Null(ForkHomes.Of(world, pc));
    }

    [Fact]
    public void EnterOpensTheHomeAndMarksItAsThePlayers()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var home = ForkHomes.Enter(world, pc);

        Assert.NotNull(home);
        Assert.Same(home, pc.Area);
        Assert.Equal(world.System<PersistenceSystem>().GetUuid(pc), ForkHomes.Owner(home!));
        Assert.Same(home, ForkHomes.Of(world, pc));
        // Standing in it again opens nothing new: one copy per player.
        Assert.Same(home, ForkHomes.Enter(world, pc));
        Assert.Single(world.Areas, a => ForkHomes.Owner(a).Length > 0);
        // The OW_HOME_ENTRY waypoint is where the player arrives.
        Assert.True(MathF.Abs(pc.Position.X - 3f) < 1.5f, $"landed at x={pc.Position.X}");
        Assert.True(MathF.Abs(pc.Position.Y - 4f) < 1.5f, $"landed at y={pc.Position.Y}");
    }

    [Fact]
    public void FurnitureStaysWhereItWasPutWhenTheHomeComesBack()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var home = ForkHomes.Enter(world, pc)!;

        var item = ChairInPack(world, pc);
        world.Jump(pc, new Location(home.Id, new Vector3(7, 5, 0), 0));
        Assert.True(ForkHomes.Furnish(world, pc, item));
        var put = Assert.Single(home.Objects.OfType<Placeable>(),
            p => p.Tag.Equals(ForkHomes.FurnishTag + "chair", StringComparison.OrdinalIgnoreCase));
        // Setting it down spends the item: the chair is in the room, not in the pack.
        Assert.DoesNotContain(item, pc.Inventory);
        Assert.True(MathF.Abs(put.Position.X - 7f) < 1.5f, $"put at x={put.Position.X}");

        ForkHomes.Save(world, pc, home);
        // A later session starts with no copy standing: entering rebuilds what was saved.
        world.ToLimbo(pc);
        AreaInstancing.Destroy(world, home);
        Assert.Null(ForkHomes.Of(world, pc));

        var again = ForkHomes.Enter(world, pc);
        Assert.NotNull(again);
        var back = Assert.Single(again!.Objects.OfType<Placeable>(),
            p => p.Tag.Equals(ForkHomes.FurnishTag + "chair", StringComparison.OrdinalIgnoreCase));
        Assert.True(MathF.Abs(back.Position.X - put.Position.X) < 0.01f, $"came back at x={back.Position.X}");
        Assert.True(MathF.Abs(back.Position.Y - put.Position.Y) < 0.01f, $"came back at y={back.Position.Y}");
    }

    [Fact]
    public void AnotherPlayerIsSentOutOfAHomeThatIsNotTheirs()
    {
        var world = NewWorld();
        var hero = Player(world, "hero");
        var home = ForkHomes.Enter(world, hero)!;
        var guest = Player(world, "guest");
        world.Jump(guest, new Location(home.Id, new Vector3(5, 5, 0), 0));
        Assert.Same(home, guest.Area);

        ForkHomes.Sweep(world);

        Assert.NotSame(home, guest.Area);
        Assert.True(guest.Area!.ResRef.Equals(Start, StringComparison.OrdinalIgnoreCase), $"sent to {guest.Area.ResRef}");
        Assert.Same(home, hero.Area);
    }

    [Fact]
    public void AHomeIsSavedWhenItsOwnerLeavesTheWorldWithoutSayingGoodbye()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var home = ForkHomes.Enter(world, pc)!;
        // The key the home is stored under, read while the session is still there to be asked for its name.
        string player = CampaignDatabase.PlayerId(world, pc);
        Assert.NotEqual("", player);

        var item = ChairInPack(world, pc);
        world.Jump(pc, new Location(home.Id, new Vector3(7, 5, 0), 0));
        Assert.True(ForkHomes.Furnish(world, pc, item));

        // The link drops: no Leave, no Save, the player object goes away with its session.
        string uuid = world.System<PersistenceSystem>().GetUuid(pc);
        world.Destroy(pc);
        Assert.Null(world.System<PersistenceSystem>().ByUuid(uuid));

        ForkHomes.Sweep(world);

        // The copy could not be left standing: it was the only place its contents existed, so it was saved and closed.
        Assert.True(home.IsDestroyed, "the home was left open after its owner left the world");
        string? saved = CampaignDatabase.Read(world, ForkHomes.Campaign, ForkHomes.Name, player,
            CampaignDatabase.TypeString, v => v.Text(), null);
        Assert.NotNull(saved);
        Assert.Contains(Chair, saved);
    }

    [Fact]
    public void TheUpkeepRunsOnTheWorldClockWithoutAnyoneAsking()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var home = ForkHomes.Enter(world, pc)!;
        world.Destroy(pc);

        // Nobody calls Sweep here: the system the world discovered by reflection does, once enough time went by.
        var upkeep = world.System<ForkHomesSystem>();
        for (int i = 0; i < (int)ForkHomesSystem.Interval + 1; i++) upkeep.Step(1f);

        Assert.True(home.IsDestroyed, "the upkeep pass never closed a home nobody was in");
    }

    [Fact]
    public void FurnitureGoesWhereThePlacementModePointsNotOnThePlayersOwnFeet()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var home = ForkHomes.Enter(world, pc)!;
        world.Jump(pc, new Location(home.Id, new Vector3(6, 6, 0), 0));

        var item = ChairInPack(world, pc);
        Assert.True(ForkHomes.Place(world, pc, item, new Location(home.Id, new Vector3(8, 5, 0), 90)));
        var put = Assert.Single(home.Objects.OfType<Placeable>(),
            p => p.Tag.Equals(ForkHomes.FurnishTag + "chair", StringComparison.OrdinalIgnoreCase));
        Assert.True(MathF.Abs(put.Position.X - 8f) < 0.01f, $"put at x={put.Position.X}");
        Assert.True(MathF.Abs(put.Position.Y - 5f) < 0.01f, $"put at y={put.Position.Y}");
        Assert.True(MathF.Abs(put.FacingDegrees - 90f) < 0.01f, $"turned to {put.FacingDegrees}");

        // Out of reach is refused: a client cannot furnish a room from across the module, and the item stays in the pack.
        var far = ChairInPack(world, pc);
        Assert.False(ForkHomes.Place(world, pc, far, new Location(home.Id, new Vector3(30, 30, 0), 0)));
        Assert.Contains(far, pc.Inventory);
    }

    [Fact]
    public void FurnitureIsTurnedAfterItIsPutDownAndStaysTurned()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var home = ForkHomes.Enter(world, pc)!;
        world.Jump(pc, new Location(home.Id, new Vector3(6, 6, 0), 0));
        Assert.True(ForkHomes.Place(world, pc, ChairInPack(world, pc), new Location(home.Id, new Vector3(8, 5, 0), 0)));
        var chair = Assert.Single(home.Objects.OfType<Placeable>(), p => ForkHomes.IsFurniture(p));

        Assert.True(ForkHomes.Turn(world, pc, chair, 45f));
        Assert.True(MathF.Abs(chair.FacingDegrees - 45f) < 0.01f, $"turned to {chair.FacingDegrees}");
        Assert.True(ForkHomes.Turn(world, pc, chair, -90f));
        Assert.True(MathF.Abs(chair.FacingDegrees - 315f) < 0.01f, $"turned to {chair.FacingDegrees}");

        // The turned heading is part of the saved room, so it comes back the same way.
        Assert.True(ForkHomes.Leave(world, pc));
        ForkHomes.Enter(world, pc);
        var again = Assert.Single(home.Objects.OfType<Placeable>(), p => ForkHomes.IsFurniture(p));
        Assert.True(MathF.Abs(again.FacingDegrees - 315f) < 0.01f, $"came back turned to {again.FacingDegrees}");
    }

    [Fact]
    public void TheHomeListsTheFurnitureStandingInIt()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var home = ForkHomes.Enter(world, pc)!;
        world.Jump(pc, new Location(home.Id, new Vector3(6, 6, 0), 0));
        Assert.Empty(ForkHomes.Furniture(world, pc));

        Assert.True(ForkHomes.Place(world, pc, ChairInPack(world, pc), new Location(home.Id, new Vector3(8, 5, 0), 0)));
        var listed = Assert.Single(ForkHomes.Furniture(world, pc));
        Assert.Equal(8f, listed.Position.X, 3);

        // The list is about the room the player stands in, so it is empty again outside.
        Assert.True(ForkHomes.Leave(world, pc));
        Assert.Empty(ForkHomes.Furniture(world, pc));
    }

    [Fact]
    public void AHomeStartsClosedAndLetsNobodyInUntilItsOwnerOpensIt()
    {
        var world = NewWorld();
        var owner = Player(world, "owner");
        var home = ForkHomes.Enter(world, owner)!;
        var guest = Player(world, "guest");

        // A home nobody opened is the owner's alone, and a guest is told so rather than dropped in.
        Assert.Equal(ForkHomes.AccessClosed, ForkHomes.Access(home));
        Assert.False(ForkHomes.Visit(world, guest, owner));
        Assert.NotEqual(home.Id, guest.Area?.Id);

        // Only the owner, and only from inside, can change that.
        Assert.True(ForkHomes.SetAccess(world, owner, ForkHomes.AccessOpen));
        Assert.Equal(ForkHomes.AccessOpen, ForkHomes.Access(home));
        Assert.True(ForkHomes.Visit(world, guest, owner));
        Assert.Equal(home.Id, guest.Area?.Id);
        Assert.False(ForkHomes.SetAccess(world, guest, ForkHomes.AccessClosed));
    }

    [Fact]
    public void TheUpkeepLeavesAnInvitedGuestAloneInAnOpenHome()
    {
        var world = NewWorld();
        var owner = Player(world, "owner");
        var home = ForkHomes.Enter(world, owner)!;
        Assert.True(ForkHomes.SetAccess(world, owner, ForkHomes.AccessOpen));
        var guest = Player(world, "guest");
        Assert.True(ForkHomes.Visit(world, guest, owner));

        ForkHomes.Sweep(world);
        Assert.Equal(home.Id, guest.Area?.Id);

        // Closing the house does not throw the guest out on the spot, but the next pass does.
        Assert.True(ForkHomes.SetAccess(world, owner, ForkHomes.AccessClosed));
        ForkHomes.Sweep(world);
        Assert.NotEqual(home.Id, guest.Area?.Id);
    }

    [Fact]
    public void AHomeSavedByOneWorldComesBackWithItsFurnitureInTheNext()
    {
        var first = NewWorld();
        var pc = Player(first, "hero");
        var home = ForkHomes.Enter(first, pc)!;
        var item = ChairInPack(first, pc);
        first.Jump(pc, new Location(home.Id, new Vector3(7, 5, 0), 0));
        Assert.True(ForkHomes.Furnish(first, pc, item));
        ForkHomes.Save(first, pc, home);

        // A restart is a second world reading the folder the first one wrote into, with nothing shared in memory: the
        // save is a serialised area, so this is the whole of what survives a server going down.
        var next = NewWorld();
        var again = Player(next, "hero");
        var back = ForkHomes.Enter(next, again);

        Assert.NotNull(back);
        Assert.NotSame(home, back);
        var chair = Assert.Single(back!.Objects.OfType<Placeable>(),
            p => p.Tag.Equals(ForkHomes.FurnishTag + "chair", StringComparison.OrdinalIgnoreCase));
        Assert.True(MathF.Abs(chair.Position.X - 7f) < 0.01f, $"came back at x={chair.Position.X}");
        Assert.True(MathF.Abs(chair.Position.Y - 5f) < 0.01f, $"came back at y={chair.Position.Y}");
    }

    [Fact]
    public void AHomeThatCannotBeReadIsSetAsideInsteadOfReplacedSilently()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        Assert.True(ForkHomes.Claim(world, pc));
        // A record from a version whose home format this one cannot parse.
        const string broken = "this is not a saved home";
        CampaignDatabase.Set(world, ForkHomes.Campaign, ForkHomes.Name, pc, CampaignDatabase.TypeString,
            (q, i) => q.BindText(i, broken));

        var home = ForkHomes.Enter(world, pc);

        // A home still opens, but the unreadable record is kept rather than overwritten by the empty room: an admin can
        // still get the old one back, and the player was told (ForkHomes.OW_HOME_BROKEN) instead of finding it empty.
        Assert.NotNull(home);
        Assert.Equal(broken, CampaignDatabase.Get(world, ForkHomes.Campaign, ForkHomes.Broken, pc,
            CampaignDatabase.TypeString, v => v.Text(), null));
    }

    /// <summary>The player in their own home with a chair set down at (8,5); returns the home and the placed chair.</summary>
    static (Area Home, Placeable Chair) FurnishedHome(World world, Creature pc, ForkHomesTests t)
    {
        var home = ForkHomes.Enter(world, pc)!;
        world.Jump(pc, new Location(home.Id, new Vector3(6, 6, 0), 0));
        Assert.True(ForkHomes.Place(world, pc, ChairInPack(world, pc), new Location(home.Id, new Vector3(8, 5, 0), 0)));
        return (home, Assert.Single(home.Objects.OfType<Placeable>(), p => ForkHomes.IsFurniture(p)));
    }

    [Fact]
    public void FurnitureCannotBeSetDownOutsideOneOwnHome()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var item = ChairInPack(world, pc);
        // In the module's entry area, where nothing is saved: the piece would be lost with the area, or stand there for
        // everybody, so it is refused and the item stays in the pack.
        Assert.False(ForkHomes.Place(world, pc, item, pc.Location));
        Assert.Contains(item, pc.Inventory);

        // Nor in somebody else's open home.
        var owner = Player(world, "owner");
        var home = ForkHomes.Enter(world, owner)!;
        Assert.True(ForkHomes.SetAccess(world, owner, ForkHomes.AccessOpen));
        var guest = Player(world, "guest");
        Assert.True(ForkHomes.Visit(world, guest, owner));
        world.Jump(guest, new Location(home.Id, new Vector3(6, 6, 0), 0));
        var gift = ChairInPack(world, guest);
        Assert.False(ForkHomes.Place(world, guest, gift, guest.Location));
        Assert.Contains(gift, guest.Inventory);
    }

    [Fact]
    public void AGuestCannotWalkOffWithTheOwnersFurniture()
    {
        var world = NewWorld();
        var owner = Player(world, "owner");
        var (home, chair) = FurnishedHome(world, owner, this);
        Assert.True(ForkHomes.SetAccess(world, owner, ForkHomes.AccessOpen));
        var guest = Player(world, "guest");
        Assert.True(ForkHomes.Visit(world, guest, owner));

        Assert.False(ForkHomes.Retrieve(world, guest, chair));
        Assert.False(chair.IsDestroyed);
        Assert.False(ForkHomes.Turn(world, guest, chair, 45f));
        // The owner can.
        Assert.True(ForkHomes.Retrieve(world, owner, chair));
        Assert.True(chair.IsDestroyed);
    }

    [Fact]
    public void FurnitureStopsAtTheHomesLimitAndAtTheEdgeOfTheRoom()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var home = ForkHomes.Enter(world, pc)!;
        world.Jump(pc, new Location(home.Id, new Vector3(6, 6, 0), 0));
        home.Locals.Ints[ForkHomes.LimitLocal] = 2;

        // The area is 2 x 2 tiles, twenty metres a side: a spot outside it is refused even when within reach.
        world.Jump(pc, new Location(home.Id, new Vector3(1, 1, 0), 0));
        var outside = ChairInPack(world, pc);
        Assert.False(ForkHomes.Place(world, pc, outside, new Location(home.Id, new Vector3(-1, 1, 0), 0)));
        Assert.Contains(outside, pc.Inventory);

        Assert.True(ForkHomes.Place(world, pc, ChairInPack(world, pc), new Location(home.Id, new Vector3(2, 1, 0), 0)));
        Assert.True(ForkHomes.Place(world, pc, ChairInPack(world, pc), new Location(home.Id, new Vector3(2, 2, 0), 0)));
        var third = ChairInPack(world, pc);
        Assert.False(ForkHomes.Place(world, pc, third, new Location(home.Id, new Vector3(1, 2, 0), 0)));
        Assert.Contains(third, pc.Inventory);
        Assert.Equal(2, ForkHomes.Furniture(world, pc).Count);
        home.Locals.Ints.Remove(ForkHomes.LimitLocal);
        Assert.Equal(ForkHomes.MaxFurniture, ForkHomes.Limit(world, home));
    }

    [Fact]
    public void AHomeComesBackNamedForItsPlayerAndNotForTheOldSession()
    {
        var first = NewWorld();
        var pc = Player(first, "hero");
        var home = ForkHomes.Enter(first, pc)!;
        ForkHomes.Save(first, pc, home);

        var next = NewWorld();
        var again = Player(next, "hero");
        var back = ForkHomes.Enter(next, again)!;
        Assert.Equal(ForkHomes.InstanceTag + again.Id, back.Tag);
    }

    [Fact]
    public void AGuestCanLeaveAndTheirWayBackSurvivesVisitingAndGoingHome()
    {
        var world = NewWorld();
        var owner = Player(world, "owner");
        var home = ForkHomes.Enter(world, owner)!;
        Assert.True(ForkHomes.SetAccess(world, owner, ForkHomes.AccessOpen));
        var guest = Player(world, "guest");
        var startArea = guest.Area!.Id;
        Assert.True(ForkHomes.Visit(world, guest, owner));
        Assert.Equal(home.Id, guest.Area?.Id);

        // Going to their own house from inside the host's keeps the way back they came by.
        var own = ForkHomes.Enter(world, guest)!;
        Assert.NotEqual(home.Id, own.Id);
        Assert.True(ForkHomes.Leave(world, guest));
        Assert.Equal(startArea, guest.Area?.Id);

        // A guest with no house of their own can leave a host's too.
        var visitor = Player(world, "visitor");
        Assert.True(ForkHomes.Visit(world, visitor, owner));
        Assert.True(ForkHomes.Leave(world, visitor));
        Assert.Equal(startArea, visitor.Area?.Id);
        Assert.False(home.IsDestroyed, "the owner is still inside");
    }

    [Fact]
    public void AHomeSomebodyIsStandingInIsWrittenOutNowAndThenSoACrashLosesLittle()
    {
        var first = NewWorld();
        var pc = Player(first, "hero");
        var (home, chair) = FurnishedHome(first, pc, this);
        // Something changes with no save of its own (a script moving a piece); the owner stays at home for hours.
        chair.FacingDegrees = 123f;

        var upkeep = first.System<ForkHomesSystem>();
        for (int i = 0; i < ((int)ForkHomesSystem.Interval + 1) * ForkHomesSystem.SaveEvery; i++) upkeep.Step(1f);
        Assert.Equal(home.Id, pc.Area?.Id);   // nobody was sent out or closed

        // The server dies here: a second world reads what the first wrote.
        var next = NewWorld();
        var again = Player(next, "hero");
        var back = ForkHomes.Enter(next, again)!;
        var saved = Assert.Single(back.ObjectsOf<Placeable>(), p => ForkHomes.IsFurniture(p));
        Assert.True(MathF.Abs(saved.FacingDegrees - 123f) < 0.01f, $"came back turned to {saved.FacingDegrees}");
    }

    [Fact]
    public void RefurbishingGivesTheFurnitureBackAndOpensAFreshRoom()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var (home, chair) = FurnishedHome(world, pc, this);
        // Something was left in the store box too.
        var box = Assert.Single(home.ObjectsOf<Placeable>(), p => p.Tag == ForkHomes.StoreTag);
        var stored = world.Items.FromBlueprint(Chair)!;
        world.Register(stored);
        Assert.True(ObjectSerializer.GiveItem(world, box, stored));
        var before = pc.Inventory.Count;

        Assert.True(ForkHomes.Refurbish(world, pc));

        Assert.True(home.IsDestroyed);
        var fresh = pc.Area!;
        Assert.NotEqual(home.Id, fresh.Id);
        Assert.True(ForkHomes.Owns(world, pc, fresh));
        Assert.Empty(ForkHomes.Furniture(world, pc));
        Assert.Equal(before + 2, pc.Inventory.Count);   // the chair, and what the box held
        Assert.Single(fresh.ObjectsOf<Placeable>(), p => p.Tag == ForkHomes.StoreTag);
    }

    [Fact]
    public void RefurbishingWaitsUntilTheRoomIsEmptyOfGuests()
    {
        var world = NewWorld();
        var owner = Player(world, "owner");
        var (home, _) = FurnishedHome(world, owner, this);
        Assert.True(ForkHomes.SetAccess(world, owner, ForkHomes.AccessOpen));
        Assert.True(ForkHomes.Visit(world, Player(world, "guest"), owner));

        Assert.False(ForkHomes.Refurbish(world, owner));
        Assert.False(home.IsDestroyed);
        Assert.Single(ForkHomes.Furniture(world, owner));
    }

    [Fact]
    public void AChestStillHoldingThingsIsNotPutAwayAndLosesNothing()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var (home, chair) = FurnishedHome(world, pc, this);
        // A furniture piece that has an inventory (the test chair is made into a cupboard).
        chair.HasInventory = true;
        var thing = world.Items.FromBlueprint(Chair)!;
        world.Register(thing);
        Assert.True(ObjectSerializer.GiveItem(world, chair, thing));

        Assert.False(ForkHomes.Retrieve(world, pc, chair));
        Assert.False(chair.IsDestroyed);
        chair.Inventory.Remove(thing);
        Assert.True(ForkHomes.Retrieve(world, pc, chair));
    }

    [Fact]
    public void OnlyOpenHomesOfOnlinePlayersAreOfferedToVisit()
    {
        var world = NewWorld();
        var owner = Player(world, "owner");
        ForkHomes.Enter(world, owner);
        var guest = Player(world, "guest");
        Assert.Empty(ForkHomes.Visitable(world, guest));
        Assert.True(ForkHomes.SetAccess(world, owner, ForkHomes.AccessOpen));
        Assert.Equal([owner], ForkHomes.Visitable(world, guest));
    }

    [DataFact]
    public void AModuleWithNoHomeAreaGetsTheEnginesOwnHome()
    {
        var world = NewWorld(withHome: false);
        Assert.False(world.Resources.Contains(ForkHomes.Blueprint, ResType.Are));
        var pc = Player(world, "hero");
        Assert.True(ForkHomes.Claim(world, pc));                                 // not "no home opens for you here"
        var home = ForkHomes.Enter(world, pc);
        Assert.NotNull(home);
        Assert.Contains(home!.Objects, o => o.Tag == ForkHomes.EntryTag);       // the entry waypoint
        Assert.Contains(home.Objects, o => o.Tag == "OW_HOME_STORE");            // and the chest
    }

    [Fact]
    public void ThePlayerIsOfferedAHomeOnceAndNotAskedAgain()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        Assert.False(ForkHomes.Offered(world, pc));
        ForkHomes.MarkOffered(world, pc);
        Assert.True(ForkHomes.Offered(world, pc));
        Assert.False(ForkHomes.Owned(world, pc));   // declining takes no home
    }

    [Fact]
    public void ForgettingAHomeLeavesTheCharacterWithoutOne()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var (home, _) = FurnishedHome(world, pc, this);
        ForkHomes.Save(world, pc, home);
        ForkHomes.MarkOffered(world, pc);

        Assert.True(ForkHomes.Forget(world, pc));

        Assert.False(ForkHomes.Owned(world, pc));
        Assert.False(ForkHomes.Offered(world, pc));
    }

    [Fact]
    public void TwoPiecesOfFurnitureDoNotShareTheSameSpot()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var home = ForkHomes.Enter(world, pc)!;
        world.Jump(pc, new Location(home.Id, new Vector3(6, 6, 0), 0));
        Assert.True(ForkHomes.Place(world, pc, ChairInPack(world, pc), new Location(home.Id, new Vector3(8, 5, 0), 0)));
        var second = ChairInPack(world, pc);
        Assert.False(ForkHomes.Place(world, pc, second, new Location(home.Id, new Vector3(8.1f, 5, 0), 0)));
        Assert.Contains(second, pc.Inventory);
        Assert.True(ForkHomes.Place(world, pc, second, new Location(home.Id, new Vector3(8.5f, 5, 0), 0)));
    }

    [Fact]
    public void NobodyGoesHomeInTheMiddleOfAFight()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var foe = Player(world, "foe");
        world.System<OpenWinter.Game.Combat.CombatSystem>().Attack(pc, foe);
        Assert.True(world.System<OpenWinter.Game.Combat.CombatSystem>().IsInCombat(pc), "the test fight never started");
        var startArea = pc.Area!.Id;

        Assert.Null(ForkHomes.Enter(world, pc));
        Assert.Equal(startArea, pc.Area?.Id);
        Assert.False(ForkHomes.Owned(world, pc), "a refused entry must not claim a home");
    }

    [Fact]
    public void ARoomCanBeAddedToTheHomeAndWalkedBetween()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var (home, chair) = FurnishedHome(world, pc, this);

        Assert.True(ForkHomes.AddRoom(world, pc));

        var room = pc.Area!;
        Assert.NotEqual(home.Id, room.Id);
        Assert.True(ForkHomes.Owns(world, pc, room));
        Assert.Equal(1, ForkHomes.RoomOf(room));
        Assert.Equal(1, ForkHomes.Rooms(world, pc));
        Assert.Same(home, ForkHomes.Of(world, pc));
        Assert.Empty(ForkHomes.Furniture(world, pc));

        Assert.True(ForkHomes.GoToRoom(world, pc, 0));
        Assert.Equal(home.Id, pc.Area!.Id);
        Assert.Single(ForkHomes.Furniture(world, pc));
    }

    [Fact]
    public void AddedRoomsAreCappedAndOnlyBuiltFromInsideTheHome()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        Assert.False(ForkHomes.AddRoom(world, pc), "not from the street");
        ForkHomes.Enter(world, pc);
        for (int n = 0; n < ForkHomes.MaxExtraRooms; n++) { Assert.True(ForkHomes.AddRoom(world, pc)); Assert.True(ForkHomes.GoToRoom(world, pc, 0)); }
        Assert.False(ForkHomes.AddRoom(world, pc));
        Assert.Equal(ForkHomes.MaxExtraRooms, ForkHomes.Rooms(world, pc));
        Assert.False(ForkHomes.GoToRoom(world, pc, ForkHomes.MaxExtraRooms + 1));
    }

    [Fact]
    public void FurnitureInAnAddedRoomSurvivesTheRoomClosingAndReopening()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        ForkHomes.Enter(world, pc);
        Assert.True(ForkHomes.AddRoom(world, pc));
        var room = pc.Area!;
        world.Jump(pc, new Location(room.Id, new Vector3(6, 6, 0), 0));
        Assert.True(ForkHomes.Place(world, pc, ChairInPack(world, pc), new Location(room.Id, new Vector3(8, 5, 0), 0)));
        Assert.True(ForkHomes.GoToRoom(world, pc, 0));

        // The empty room is saved and closed by the upkeep while the owner is in the main room.
        ForkHomes.Sweep(world);
        Assert.True(room.IsDestroyed);

        Assert.True(ForkHomes.GoToRoom(world, pc, 1));
        Assert.Equal(1, ForkHomes.RoomOf(pc.Area!));
        Assert.Single(ForkHomes.Furniture(world, pc));
    }

    [Fact]
    public void AddedRoomsComeBackInANewSessionAndAreForgottenWithTheHome()
    {
        var first = NewWorld();
        var pc = Player(first, "hero");
        ForkHomes.Enter(first, pc);
        Assert.True(ForkHomes.AddRoom(first, pc));
        var room = pc.Area!;
        world(first, pc, room);
        ForkHomes.Leave(first, pc);

        var next = NewWorld();
        var again = Player(next, "hero");
        ForkHomes.Enter(next, again);
        Assert.Equal(1, ForkHomes.Rooms(next, again));
        Assert.True(ForkHomes.GoToRoom(next, again, 1));
        Assert.Single(ForkHomes.Furniture(next, again));

        Assert.True(ForkHomes.Forget(next, again));
        Assert.Equal(0, ForkHomes.Rooms(next, again));
        Assert.False(ForkHomes.Owned(next, again));
    }

    static void world(World w, Creature pc, Area room)
    {
        w.Jump(pc, new Location(room.Id, new Vector3(6, 6, 0), 0));
        Assert.True(ForkHomes.Place(w, pc, ChairInPack(w, pc), new Location(room.Id, new Vector3(8, 5, 0), 0)));
        ForkHomes.Save(w, pc, room);
    }

    [Fact]
    public void GuestsAndTheMainRoomsRulesOnlyTouchTheMainRoom()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        ForkHomes.Enter(world, pc);
        Assert.True(ForkHomes.AddRoom(world, pc));
        Assert.False(ForkHomes.SetAccess(world, pc, ForkHomes.AccessOpen), "access is the main room's setting");
        Assert.False(ForkHomes.Refurbish(world, pc), "an added room is not rebuilt by itself");
        Assert.True(ForkHomes.GoToRoom(world, pc, 0));
        Assert.True(ForkHomes.SetAccess(world, pc, ForkHomes.AccessOpen));
    }

    [Fact]
    public void AHomeCutFromABareTemplateIsNotPitchDark()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var home = ForkHomes.Enter(world, pc)!;
        Assert.NotEqual(0, home.Are.GetInt("SunAmbientColor"));
        Assert.NotEqual(0, home.Are.GetInt("MoonAmbientColor"));
        Assert.Equal(0, ForkHomes.RoomOf(home));
    }

    [Fact]
    public void AddingARoomCostsGoldAndTooLittleIsRefused()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        ForkHomes.Enter(world, pc);
        pc.Gold = ForkHomes.RoomCost(world, pc) - 1;
        Assert.False(ForkHomes.AddRoom(world, pc));
        Assert.Equal(0, ForkHomes.Rooms(world, pc));
        pc.Gold = ForkHomes.RoomCost(world, pc) + 5;
        Assert.True(ForkHomes.AddRoom(world, pc));
        Assert.Equal(5, pc.Gold);
        Assert.False(ForkHomes.AddRoom(world, pc), "rooms are built from the main room");
    }

    [Fact]
    public void ThereIsNoYardWhenTheModuleHasNone()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        ForkHomes.Enter(world, pc);
        Assert.False(ForkHomes.YardOffered(world));
        Assert.False(ForkHomes.AddYard(world, pc));
        Assert.False(ForkHomes.HasYard(world, pc));
    }

    [Fact]
    public void AGuestCannotOpenTheOwnersBoxesUnlessTheOwnerAllows()
    {
        var world = NewWorld();
        var owner = Player(world, "hero");
        var guest = Player(world, "friend");
        var home = ForkHomes.Enter(world, owner)!;
        var box = Assert.Single(home.ObjectsOf<Placeable>(), p => p.Tag == ForkHomes.StoreTag);
        ForkHomes.SetAccess(world, owner, ForkHomes.AccessOpen);
        Assert.True(ForkHomes.MayOpen(world, owner, box));
        Assert.False(ForkHomes.MayOpen(world, guest, box));
        Assert.True(ForkHomes.SetGuestStore(world, owner, true));
        Assert.True(ForkHomes.MayOpen(world, guest, box));
    }

    [Fact]
    public void ACompanionCanStayHomeAndComeAlongAgain()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var home = ForkHomes.Enter(world, pc)!;
        var pal = new Creature { Tag = "pal", Name = new LocString("pal") };
        world.AddToArea(pal, home, new Vector3(8, 6, 0), 0);
        OpenWinter.Game.Society.AssociateService.Add(world, pc, pal, 2);
        Assert.True(ForkHomes.Stay(world, pc, pal));
        Assert.True(ForkHomes.Staying(world, pc, pal));
        Assert.DoesNotContain(pal, OpenWinter.Game.Society.AssociateService.AllAssociates(world, pc));
        Assert.True(ForkHomes.Recall(world, pc, pal));
        Assert.Contains(pal, OpenWinter.Game.Society.AssociateService.AllAssociates(world, pc));
    }

    /// <summary>
    /// Group report: the companions are to come back with their master. One still in the home when the house closes
    /// (its master went first and is loading the area it went to) is not closed in with it: the house waits, and the
    /// companion goes to where its master now stands.
    /// </summary>
    [Fact]
    public void CompanionsLeftInAClosingHomeGoBackToTheirMaster()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var start = pc.Area!;
        var home = ForkHomes.Enter(world, pc)!;
        var pal = new Creature { Tag = "pal", Name = new LocString("pal") };
        world.AddToArea(pal, home, new Vector3(8, 6, 0), 0);
        OpenWinter.Game.Society.AssociateService.Add(world, pc, pal, 2);

        world.ToLimbo(pc);              // between areas, as while the client loads where it went
        ForkHomes.Sweep(world);
        Assert.False(home.IsDestroyed);
        Assert.False(pal.IsDestroyed);
        Assert.Equal(home, pal.Area);

        world.AddToArea(pc, start, new Vector3(6, 6, 0), 0);
        ForkHomes.Sweep(world);
        Assert.False(pal.IsDestroyed);
        Assert.Equal(start, pal.Area);
        Assert.Contains(pal, OpenWinter.Game.Society.AssociateService.AllAssociates(world, pc));
        ForkHomes.Sweep(world);
        Assert.True(home.IsDestroyed);
    }

    /// <summary>Homes saved with the old bug hold copies of companions: they go when the home comes back, one told to stay is kept.</summary>
    [Fact]
    public void CopiesOfCompanionsSavedBeforeAreTakenAwayAndOneThatStayedIsKept()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var home = ForkHomes.Enter(world, pc)!;
        var copy = new Creature { Tag = "copy", Name = new LocString("copy") };
        world.AddToArea(copy, home, new Vector3(8, 6, 0), 0);
        var stayer = new Creature { Tag = "stayer", Name = new LocString("stayer") };
        world.AddToArea(stayer, home, new Vector3(9, 6, 0), 0);
        stayer.Locals.Strings[ForkHomes.StayLocal] = "hero-uuid";
        ForkHomes.DropStrayCopies(world, home);
        Assert.True(copy.IsDestroyed);
        Assert.False(stayer.IsDestroyed);
        Assert.False(pc.IsDestroyed);
    }

    /// <summary>
    /// Group report: "the home has two more followers". A companion that walks in with its master is with the master,
    /// not a part of the room: saving the home while it stands there must not keep a copy that waits there next time.
    /// One told to stay is part of the room and comes back.
    /// </summary>
    [Fact]
    public void FollowersAreNotSavedWithTheHomeButOneThatStaysIs()
    {
        var world = NewWorld();
        var pc = Player(world, "hero");
        var home = ForkHomes.Enter(world, pc)!;
        Creature Pal(string tag)
        {
            var pal = new Creature { Tag = tag, Name = new LocString(tag) };
            world.AddToArea(pal, home, new Vector3(8, 6, 0), 0);
            OpenWinter.Game.Society.AssociateService.Add(world, pc, pal, 2);
            return pal;
        }
        var follower = Pal("follower");
        var stayer = Pal("stayer");
        Assert.True(ForkHomes.Stay(world, pc, stayer));

        var tags = ForkHomes.Snapshot(world, home).GetStruct("GIT")!.GetList("Creature List").Select(s => s.GetString("Tag")).ToList();
        Assert.DoesNotContain("follower", tags);
        Assert.Contains("stayer", tags);
    }
}
