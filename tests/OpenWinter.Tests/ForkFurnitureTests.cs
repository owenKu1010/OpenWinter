using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Spells;
using OpenWinter.Game.WorldObjects;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 395: furniture by locals on any placeable: OW_REST (bed), OW_CRAFT (station) and OW_LIGHT (switch, kept in the area).</summary>
public class ForkFurnitureTests : IDisposable
{
    const string Start = "furn_start";
    readonly string _root = Path.Combine(Path.GetTempPath(), "openwinter-furn-" + Guid.NewGuid().ToString("N"));
    readonly List<World> _worlds = new();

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

    World NewWorld()
    {
        Directory.CreateDirectory(Path.Combine(_root, "modules"));
        string module = Path.Combine(_root, "modules", "furn.mod");
        var info = new GffStruct()
            .SetLocString("Mod_Name", new LocString("Furn"))
            .SetResRef("Mod_Entry_Area", Start)
            .SetFloat("Mod_Entry_X", 6).SetFloat("Mod_Entry_Y", 6).SetFloat("Mod_Entry_Dir_X", 1)
            .SetList("Mod_Area_list", [new GffStruct().SetResRef("Area_Name", Start)]);
        var are = new GffStruct()
            .SetString("Tileset", "tde01").SetInt("Width", 2).SetInt("Height", 2)
            .SetString("Tag", Start).SetLocString("Name", new LocString(Start))
            .SetList("Tile_List", Enumerable.Range(0, 4).Select(_ => new GffStruct().SetInt("Tile_ID", 4)).ToList());
        File.WriteAllBytes(module, Erf.Write([
            new ErfEntry("module", ResType.Ifo, Gff.Write(info, "IFO ")),
            new ErfEntry(Start, ResType.Are, Gff.Write(are, "ARE ")),
            new ErfEntry(Start, ResType.Git, Gff.Write(new GffStruct(), "GIT ")),
        ], "MOD "));
        var world = new World(ResMan.ForModule(new GamePaths(_root, _root), module));
        _worlds.Add(world);
        world.LoadModule();
        world.System<PersistenceSystem>().RootOverride = Path.Combine(_root, "writes");
        return world;
    }

    static Creature Player(World world, float x = 6, float y = 6)
    {
        var start = world.Areas.First(a => a.ResRef == Start);
        var c = new Creature
        {
            Tag = "hero", Name = new LocString("hero"),
            Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "hero" },
        };
        world.AddToArea(c, start, new Vector3(x, y, 0), 0);
        return c;
    }

    static Placeable Furniture(World world, Area area, float x, float y, Action<Placeable> locals)
    {
        var p = new Placeable { Useable = true, Tag = "OW_FURN_test", Template = new GffStruct() };
        world.Register(p);
        world.AddToArea(p, area, new Vector3(x, y, 0), 0);
        locals(p);
        return p;
    }

    [DataFact]
    public void UsingABedWalksLiesDownRestsAndGetsUp()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var world = new World(rm);
        world.Register(world.Module);
        var area = new Area { ResRef = "furnrest", Width = 2, Height = 2 };
        world.Register(area);
        world.Areas.Add(area);
        var pc = world.Creatures.FromTemplate(new GffStruct());
        world.Register(pc);
        world.AddToArea(pc, area, new Vector3(5, 5, 0), 0);
        pc.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "hero" };
        var bed = Furniture(world, area, 5.5f, 5, p => p.Locals.Ints[ForkFurniture.RestLocal] = 1);
        Assert.Equal(ForkSeats.Kind.Lie, ForkSeats.KindOf(bed));
        ForkFurniture.Use(world, bed, pc);
        Assert.IsType<RestOnAction>(Assert.Single(pc.Actions));
        bool lay = false;
        for (int i = 0; i < 400 && pc.Actions.Count > 0; i++)
        {
            var status = pc.Actions[0].Step(world, pc, 1f);
            lay |= pc.SittingOn == bed.Id && pc.IsResting;
            if (status != ActionStatus.InProgress) pc.Actions.RemoveAt(0);
        }
        Assert.True(lay);
        Assert.Empty(pc.Actions);
        Assert.False(pc.IsResting);
        Assert.Equal(GameObject.InvalidId, pc.SittingOn);
        Assert.Equal(GameObject.InvalidId, bed.Sitter);
    }

    [Fact]
    public void UsingTheBedAgainCancelsTheRestAndGetsUp()
    {
        var world = NewWorld();
        var pc = Player(world);
        var bed = Furniture(world, pc.Area!, 6.5f, 6, p => p.Locals.Ints[ForkFurniture.RestLocal] = 1);
        ForkFurniture.Use(world, bed, pc);
        for (int i = 0; i < 5; i++) pc.Actions[0].Step(world, pc, 0.5f);
        Assert.Equal(bed.Id, pc.SittingOn);
        Assert.True(pc.IsResting);
        ForkFurniture.Use(world, bed, pc);
        Assert.Equal(GameObject.InvalidId, pc.SittingOn);
        Assert.False(pc.IsResting);
        Assert.Empty(pc.Actions);
    }

    [Fact]
    public void AnEnemyNearRefusesTheBedAndANonBedDoesNothing()
    {
        var world = NewWorld();
        var pc = Player(world);
        var plain = Furniture(world, pc.Area!, 6.5f, 6, _ => { });
        ForkFurniture.Use(world, plain, pc);
        Assert.Empty(pc.Actions);
        Assert.False(ForkSeats.HasData(plain));
        // A bed that is also a seat rests rather than just sitting.
        var both = Furniture(world, pc.Area!, 7, 6, p => { p.Locals.Ints[ForkFurniture.RestLocal] = 1; p.Locals.Ints[ForkSeats.SitLocal] = 1; });
        ForkSeats.Use(world, both, pc);
        Assert.Empty(pc.Actions);
        // Taken by another.
        var other = Player(world, 5, 5);
        Assert.True(DoorService.Sit(world, other, both));
        ForkFurniture.Use(world, both, pc);
        Assert.Empty(pc.Actions);
    }

    [Fact]
    public void CraftKindReadsAnIntOrAString()
    {
        var world = NewWorld();
        var area = world.Areas.First(a => a.ResRef == Start);
        var a = Furniture(world, area, 3, 3, p => p.Locals.Ints[ForkFurniture.CraftLocal] = 4);
        var b = Furniture(world, area, 4, 3, p => p.Locals.Strings[ForkFurniture.CraftLocal] = " forge ");
        var c = Furniture(world, area, 5, 3, _ => { });
        Assert.Equal("4", ForkFurniture.CraftKind(a));
        Assert.Equal("forge", ForkFurniture.CraftKind(b));
        Assert.Null(ForkFurniture.CraftKind(c));
        ForkFurniture.Use(world, a, Player(world));   // no output in tests: must not fail
    }

    [Fact]
    public void ALightSwitchIsKeptInTheAreaAndTakenUpAgain()
    {
        var world = NewWorld();
        var pc = Player(world);
        var area = pc.Area!;
        var lamp = Furniture(world, area, 3, 3, p => p.Locals.Ints[ForkFurniture.LightLocal] = 1);
        var other = Furniture(world, area, 4, 3, p => p.Locals.Ints[ForkFurniture.LightLocal] = 1);
        Assert.True(lamp.Illuminated);
        ForkFurniture.Use(world, lamp, pc);
        Assert.False(lamp.Illuminated);
        Assert.True(other.Illuminated);
        Assert.Contains(ForkFurniture.LightKey(lamp), area.Locals.Strings[ForkFurniture.AreaOffLocal]);
        Assert.DoesNotContain(ForkFurniture.LightKey(other), area.Locals.Strings[ForkFurniture.AreaOffLocal]);
        // The same furniture set down again reads the area's list.
        lamp.Illuminated = true;
        ForkFurniture.Restore(world, lamp);
        Assert.False(lamp.Illuminated);
        Assert.True(ForkFurniture.IsOff(lamp));
        ForkFurniture.Use(world, lamp, pc);
        Assert.True(lamp.Illuminated);
        Assert.False(area.Locals.Strings.ContainsKey(ForkFurniture.AreaOffLocal));
    }
}
