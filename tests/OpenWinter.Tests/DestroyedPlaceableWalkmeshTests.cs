using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.SaveGames;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// A placeable that blocks the walkmesh (a barricade in a doorway) leaves its footprint behind when it is removed
/// during play (DestroyObject, a script's EffectDamage), and a save made afterwards must not bring the footprint
/// back when the area's walkmesh is reused from the module.
/// </summary>
public class DestroyedPlaceableWalkmeshTests
{
    const string AreaRes = "plcwm";

    sealed class Mod : IDisposable
    {
        public readonly string Root = Path.Combine(Path.GetTempPath(), "openwinter-plcwm-" + Guid.NewGuid().ToString("N"));
        public readonly string Module;

        public Mod(int appearance)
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
                .SetList("Door List", [])
                .SetList("Placeable List", [new GffStruct()
                    .SetString("Tag", "BARRICADE").SetResRef("TemplateResRef", "nw_barricade").SetInt("Appearance", appearance)
                    .SetInt("HP", 10).SetInt("CurrentHP", 10)
                    .SetFloat("X", 10).SetFloat("Y", 10).SetFloat("Z", 0).SetFloat("Bearing", 0)])
                .SetList("WaypointList", []).SetList("TriggerList", [])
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

    static int SolidAppearance()
    {
        using var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var world = new World(rm);
        var table = world.Resources.TwoDA("placeables");
        for (int row = 0; row < table.RowCount; row++)
            if (world.Models.GetWalkmesh(table.Get(row, "ModelName"), ResType.Pwk) != null) return row;
        throw new InvalidOperationException("no placeable with a walkmesh");
    }

    static (World W, Area A, Placeable P) Load(ResMan rm)
    {
        var w = new World(rm);
        w.EnableScripts();
        w.LoadModule();
        var area = w.Areas.Single();
        var p = area.ObjectsOf<Placeable>().Single();
        return (w, area, p);
    }

    static readonly Vector3 Spot = new(10, 10, 0);

    [DataFact]
    public void DestroyingAPlaceableTakesItsFootprintOutOfTheWalkmesh()
    {
        using var mod = new Mod(SolidAppearance());
        using var rm = Open(mod.Module);
        var (w, a, p) = Load(rm);
        Assert.True(a.Walkmesh.HasOwner((int)p.Id));
        Assert.Null(a.Walkmesh.GroundHeight(Spot.X, Spot.Y, Spot.Z, 4f));

        w.Destroy(p);

        Assert.True(p.IsDestroyed);
        Assert.False(a.Objects.Contains(p));
        Assert.False(a.Walkmesh.HasOwner((int)p.Id));
        Assert.NotNull(a.Walkmesh.GroundHeight(Spot.X, Spot.Y, Spot.Z, 4f));
    }

    [DataFact]
    public void LoadingASaveWhereThePlaceableWasDestroyedDoesNotRestoreItsFootprint()
    {
        using var mod = new Mod(SolidAppearance());
        using var rm = Open(mod.Module);
        var (w, a, p) = Load(rm);
        int owner = (int)p.Id;
        w.Destroy(p);
        var snap = WorldSnapshot.Capture(w, out _);

        // A fresh world loads the module and its area: the module's own walkmesh still has the footprint.
        using var rm2 = Open(mod.Module);
        var (w2, a2, _) = Load(rm2);
        Assert.True(a2.Walkmesh.HasOwner(owner));
        WorldSnapshot.Apply(w2, snap);

        Assert.False(a2.Walkmesh.HasOwner(owner));
        Assert.NotNull(a2.Walkmesh.GroundHeight(Spot.X, Spot.Y, Spot.Z, 4f));
    }
}
