using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;
using Xunit.Abstractions;

namespace OpenWinter.Tests;

/// <summary>
/// The default home template shipped in k_wish (ow_home.are/.git/.gic, ow_store.utp): put in a module with the real
/// tilesets, a player can enter the home, stands on walkable floor, and the room has its storage box. Set
/// OW_HOME_TEMPLATE_DIR to the folder holding the four files.
/// </summary>
public class ForkHomeTemplateRealTests : IDisposable
{
    readonly ITestOutputHelper _o;
    readonly string _root = Path.Combine(Path.GetTempPath(), "openwinter-homet-" + Guid.NewGuid().ToString("N"));
    public ForkHomeTemplateRealTests(ITestOutputHelper o) => _o = o;
    public void Dispose() { try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { } }

    [DataFact]
    public void TheShippedHomeTemplateCanBeEntered()
    {
        string dir = Environment.GetEnvironmentVariable("OW_HOME_TEMPLATE_DIR") ?? "";
        if (!File.Exists(Path.Combine(dir, "ow_home.are"))) return;
        string module = Path.Combine(_root, "modules", "homet.mod");
        Directory.CreateDirectory(Path.Combine(_root, "modules"));
        var start = new GffStruct().SetString("Tileset", "tin01").SetInt("Width", 2).SetInt("Height", 2).SetString("Tag", "start")
            .SetLocString("Name", new LocString("start")).SetInt("Flags", 1)
            .SetList("Tile_List", new[] { 177, 178, 175, 176 }.Select(i => new GffStruct().SetInt("Tile_ID", i)).ToList());
        var ifo = new GffStruct().SetLocString("Mod_Name", new LocString("t")).SetResRef("Mod_Entry_Area", "start")
            .SetFloat("Mod_Entry_X", 6).SetFloat("Mod_Entry_Y", 6).SetFloat("Mod_Entry_Dir_X", 1)
            .SetList("Mod_Area_list", [new GffStruct().SetResRef("Area_Name", "start")]);
        File.WriteAllBytes(module, Erf.Write([
            new ErfEntry("module", ResType.Ifo, Gff.Write(ifo, "IFO ")),
            new ErfEntry("start", ResType.Are, Gff.Write(start, "ARE ")),
            new ErfEntry("start", ResType.Git, Gff.Write(new GffStruct(), "GIT ")),
            new ErfEntry("ow_home", ResType.Are, File.ReadAllBytes(Path.Combine(dir, "ow_home.are"))),
            new ErfEntry("ow_home", ResType.Git, File.ReadAllBytes(Path.Combine(dir, "ow_home.git"))),
            new ErfEntry("ow_home", ResType.Gic, File.ReadAllBytes(Path.Combine(dir, "ow_home.gic"))),
            new ErfEntry("ow_store", ResType.Utp, File.ReadAllBytes(Path.Combine(dir, "ow_store.utp"))),
        ], "MOD "));
        var paths = TestData.Paths;
        var world = new World(ResMan.ForModule(new GamePaths(paths.GameRoot, _root, paths.Language), module));
        world.LoadModule();
        world.System<PersistenceSystem>().RootOverride = Path.Combine(_root, "writes");
        var c = new Creature { Tag = "hero", Name = new LocString("hero"), Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "hero" } };
        world.AddToArea(c, world.Areas.First(a => a.ResRef == "start"), new Vector3(6, 6, 0), 0);
        var home = ForkHomes.Enter(world, c);
        Assert.NotNull(home);
        Assert.Same(home, c.Area);
        Assert.Contains(home!.ObjectsOf<Placeable>(), p => p.Tag == ForkHomes.StoreTag);
        int walk = 0, total = 0;
        for (float x = 1; x < 20; x += 1) for (float y = 1; y < 20; y += 1)
        { total++; if (home.Walkmesh.NearestWalkable(new Vector3(x, y, 0), 0.3f) != null) walk++; }
        _o.WriteLine($"walkable samples {walk}/{total}; player at {c.Position}");
        Assert.True(walk > total / 4, $"too little floor: {walk}/{total}");
        Assert.NotNull(home.Walkmesh.NearestWalkable(c.Position, 0.5f));
    }

    sealed class NullConnection : OpenWinter.Net.IConnection
    {
        public int Id => 1;
        public bool IsConnected => true;
        public void Send(byte[] message, bool reliable = true) { }
        public bool TryReceive(out byte[] message) { message = Array.Empty<byte>(); return false; }
        public void Disconnect() { }
    }
}
