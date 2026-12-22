using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.SaveGames;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// A module area's walkmesh comes from the module: a door removed during play (DestroyObject in the module's own
/// scripts, limbo, moved away) takes its closed slab and open leaves with it, and a save made after the removal
/// loads without the slab blocking the doorway again.
/// </summary>
public class DestroyedDoorWalkmeshTests
{
    const string AreaRes = "doorwm";

    sealed class Mod : IDisposable
    {
        public readonly string Root = Path.Combine(Path.GetTempPath(), "openwinter-doorwm-" + Guid.NewGuid().ToString("N"));
        public readonly string Module;

        public Mod()
        {
            Directory.CreateDirectory(Path.Combine(Root, "modules"));
            Module = Path.Combine(Root, "modules", AreaRes + ".mod");
            var ifo = new GffStruct().SetLocString("Mod_Name", new LocString(AreaRes)).SetResRef("Mod_Entry_Area", AreaRes)
                .SetFloat("Mod_Entry_X", 5).SetFloat("Mod_Entry_Y", 5).SetFloat("Mod_Entry_Dir_X", 1)
                .SetList("Mod_Area_list", [new GffStruct().SetResRef("Area_Name", AreaRes)]);
            var are = new GffStruct().SetString("Tileset", "tde01").SetInt("Width", 2).SetInt("Height", 2)
                .SetString("Tag", AreaRes).SetLocString("Name", new LocString(AreaRes))
                .SetList("Tile_List", Enumerable.Range(0, 4).Select(_ => new GffStruct().SetInt("Tile_ID", 4)).ToList());
            var git = new GffStruct()
                .SetList("AreaProperties", new List<GffStruct>())
                .SetList("Door List", [new GffStruct()
                    .SetString("Tag", "DOOR").SetResRef("TemplateResRef", "nw_door_normal").SetInt("Appearance", 0)
                    .SetInt("GenericType_New", 0).SetInt("HP", 10).SetInt("CurrentHP", 10)
                    .SetFloat("X", 10).SetFloat("Y", 10).SetFloat("Z", 0).SetFloat("Bearing", 0)])
                .SetList("Placeable List", []).SetList("WaypointList", []).SetList("TriggerList", [])
                .SetList("SoundList", []).SetList("List", []).SetList("Encounter List", []);
            File.WriteAllBytes(Module, Erf.Write([
                new ErfEntry("module", ResType.Ifo, Gff.Write(ifo, "IFO ")),
                new ErfEntry(AreaRes, ResType.Are, Gff.Write(are, "ARE ")),
                new ErfEntry(AreaRes, ResType.Git, Gff.Write(git, "GIT ")),
            ], "MOD "));
        }

        public void Dispose() { try { Directory.Delete(Root, true); } catch (IOException) { } }
    }

    static ResMan Open(string module) =>
        ResMan.ForModule(new GamePaths(TestData.Paths.GameRoot, "", "en"), module);

    static (World W, Area A, Door D) Load(ResMan rm)
    {
        var w = new World(rm);
        w.EnableScripts();
        w.LoadModule();
        var area = w.Areas.Single();
        var door = area.ObjectsOf<Door>().Single();
        // Walls either side of the 2.1 m doorway: the only way across y = 10 is through the door.
        foreach (var (x0, x1) in new[] { (0f, 9f), (11f, 20f) })
        {
            area.Walkmesh.Add(new(x0, 9.85f, 1), new(x1, 9.85f, 1), new(x1, 10.15f, 1), 7, false);
            area.Walkmesh.Add(new(x0, 9.85f, 1), new(x1, 10.15f, 1), new(x0, 10.15f, 1), 7, false);
        }
        return (w, area, door);
    }

    static readonly Vector3 Doorway = new(10, 10, 0);

    [DataFact]
    public void DestroyingADoorOpensItsDoorwayForWalkers()
    {
        using var mod = new Mod();
        using var rm = Open(mod.Module);
        var (w, a, d) = Load(rm);
        int owner = d.WalkmeshOwner;
        Assert.True(a.Walkmesh.HasOwner(owner));
        Assert.NotEqual(0, a.Walkmesh.ClosedDoorAt(Doorway, 0.5f));
        // The walls either side leave the closed door as the only way across.
        Assert.True(a.Walkmesh.Trace(new Vector3(10, 5, 0), new Vector3(10, 15, 0)) < 0.999f);

        w.Destroy(d);

        Assert.True(d.IsDestroyed);
        Assert.False(a.Objects.Contains(d));
        Assert.False(a.Walkmesh.HasOwner(owner));
        Assert.Equal(0, a.Walkmesh.ClosedDoorAt(Doorway, 0.5f));
        Assert.NotNull(a.Walkmesh.GroundHeight(Doorway.X, Doorway.Y, Doorway.Z, 4f));
        Assert.Equal(1f, a.Walkmesh.Trace(new Vector3(10, 5, 0), new Vector3(10, 15, 0)), 3);
    }

    [DataFact]
    public void ScriptDestroyObjectTakesTheDoorWalkmeshWithIt()
    {
        using var mod = new Mod();
        using var rm = Open(mod.Module);
        var (w, a, d) = Load(rm);
        int owner = d.WalkmeshOwner;
        var bytes = NssCompiler.Compile("void main(){DestroyObject(OBJECT_SELF);}", "destroy_door",
            w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(bytes != null, error);
        w.Scripts.Register("destroy_door", new NcsProgram("destroy_door", bytes!));
        w.Scripts.Run("destroy_door", d.Id);
        w.Step(0.1f);

        Assert.True(d.IsDestroyed);
        Assert.False(a.Walkmesh.HasOwner(owner));
        Assert.Equal(0, a.Walkmesh.ClosedDoorAt(Doorway, 0.5f));
    }

    [DataFact]
    public void DoorMovedToLimboOrAnotherAreaTakesItsWalkmeshAlong()
    {
        using var mod = new Mod();
        using var rm = Open(mod.Module);
        var (w, a, d) = Load(rm);
        int owner = d.WalkmeshOwner;

        w.ToLimbo(d);
        Assert.Null(d.Area);
        Assert.False(a.Walkmesh.HasOwner(owner));
        Assert.Equal(0, a.Walkmesh.ClosedDoorAt(Doorway, 0.5f));

        var b = new Area { ResRef = "doorwm2", Tag = "doorwm2", Width = 2, Height = 2, Tileset = "tde01" };
        b.Tiles = Enumerable.Range(0, 4).Select(_ => new OpenWinter.Net.TileInfo { Id = 4 }).ToArray();
        w.Register(b);
        w.Areas.Add(b);
        WalkmeshBuilder.Rebuild(w, b);
        w.AddToArea(d, b, Doorway, 0);
        Assert.True(b.Walkmesh.HasOwner(owner));
        Assert.NotEqual(0, b.Walkmesh.ClosedDoorAt(Doorway, 0.5f));
    }

    [DataFact]
    public void LoadingASaveWhereTheDoorWasDestroyedDoesNotRestoreItsSlab()
    {
        using var mod = new Mod();
        using var rm = Open(mod.Module);
        var (w, a, d) = Load(rm);
        int owner = d.WalkmeshOwner;
        w.Destroy(d);
        var snap = WorldSnapshot.Capture(w, out _);

        // A fresh world loads the module and its area: the module's own walkmesh still has the closed door.
        using var rm2 = Open(mod.Module);
        var (w2, a2, _) = Load(rm2);
        Assert.True(a2.Walkmesh.HasOwner(owner));
        WorldSnapshot.Apply(w2, snap);

        Assert.False(a2.Walkmesh.HasOwner(owner));
        Assert.Equal(0, a2.Walkmesh.ClosedDoorAt(Doorway, 0.5f));
        Assert.NotNull(a2.Walkmesh.GroundHeight(Doorway.X, Doorway.Y, Doorway.Z, 4f));
    }
}
