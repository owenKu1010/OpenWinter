using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Writes the engine's own paradise (ow_paradise.are/.git/.gic, the area of the Rod of Security, request 397) into the folder named by
/// OW_PARADISE_TEMPLATE_GEN (src/OpenWinter.Game/Content/ow_paradise); does nothing when it is not set. A 4 by 4 meadow of the rural tileset
/// ttr01's plain grass (tiles 109-127, no rocks), always daylight, with a fountain, a bench and trees from the original placeables.2da.
/// A module that has an area <c>ow_paradise</c> of its own is used instead.
/// </summary>
public class ForkParadiseTemplateGen
{
    static readonly int[] Grass = { 109, 114, 119, 117, 127, 118, 109, 114, 119, 117, 127, 118, 109, 114, 119, 117 };

    /// <summary>The scenery: placeables.2da row (Fountain 64, Tree 100, Bench 178), where, which way, its name.</summary>
    static readonly (int Appearance, float X, float Y, float Bearing, string Name)[] Scenery =
    {
        (64, 20f, 31f, 0f, "Fountain"), (178, 27f, 14f, 1.57f, "Bench"),
        (100, 6f, 6f, 0f, "Tree"), (100, 34f, 7f, 2f, "Tree"), (100, 7f, 34f, 4f, "Tree"), (100, 34f, 34f, 1f, "Tree"), (100, 5f, 20f, 3f, "Tree"), (100, 35f, 21f, 5f, "Tree"),
    };

    [Fact]
    public void WriteTheParadise()
    {
        string dir = Environment.GetEnvironmentVariable("OW_PARADISE_TEMPLATE_GEN") ?? "";
        if (dir.Length == 0) return;
        Directory.CreateDirectory(dir);
        var are = new GffStruct()
            .SetString("Tileset", "ttr01").SetInt("Width", 4).SetInt("Height", 4)
            .SetString("Tag", ForkRodSecurity.Blueprint).SetString("ResRef", ForkRodSecurity.Blueprint)
            .SetLocString("Name", new LocString("Paradise"))
            .SetString("Comments", "The Rod of Security's paradise. A new copy each time it is opened.")
            .SetInt("Flags", 4).SetInt("NoRest", 0).SetInt("PlayerVsPlayer", 0)
            .SetInt("ModSpotCheck", 0).SetInt("ModListenCheck", 0).SetInt("LoadScreenID", 0)
            .SetInt("ChanceRain", 0).SetInt("ChanceSnow", 0).SetInt("ChanceLightning", 0).SetInt("WindPower", 1)
            .SetDWord("SunAmbientColor", 0xB0B0B0u).SetDWord("SunDiffuseColor", 0xD8D8D0u)
            .SetDWord("MoonAmbientColor", 0xB0B0B0u).SetDWord("MoonDiffuseColor", 0xD8D8D0u)
            .SetInt("DayNightCycle", 0).SetInt("IsNight", 0).SetInt("LightingScheme", 0).SetInt("ShadowOpacity", 60)
            .SetString("OnEnter", "").SetString("OnExit", "").SetString("OnHeartbeat", "").SetString("OnUserDefined", "")
            .SetList("Tile_List", Grass.Select(id => new GffStruct().SetInt("Tile_ID", id).SetInt("Tile_Orientation", 0).SetInt("Tile_Height", 0)
                .SetInt("Tile_MainLight1", 1).SetInt("Tile_MainLight2", 1).SetInt("Tile_SrcLight1", 0).SetInt("Tile_SrcLight2", 0)
                .SetInt("Tile_AnimLoop1", 1).SetInt("Tile_AnimLoop2", 1).SetInt("Tile_AnimLoop3", 1)).ToList());
        File.WriteAllBytes(Path.Combine(dir, ForkRodSecurity.Blueprint + ".are"), Gff.Write(are, "ARE "));
        var git = new GffStruct()
            .SetStruct("AreaProperties", new GffStruct().SetInt("AmbientSndDay", 0).SetInt("AmbientSndDayVol", 0).SetInt("AmbientSndNight", 0)
                .SetInt("AmbientSndNitVol", 0).SetInt("EnvAudio", 0).SetInt("MusicBattle", 0).SetInt("MusicDay", 0).SetInt("MusicDelay", 0).SetInt("MusicNight", 0))
            .SetList("WaypointList", [new GffStruct().SetString("Tag", ForkRodSecurity.EntryTag).SetString("TemplateResRef", "nw_waypoint001")
                .SetLocString("LocalizedName", new LocString("Meadow")).SetInt("HasMapNote", 0)
                .SetFloat("XPosition", 20).SetFloat("YPosition", 20).SetFloat("ZPosition", 0).SetFloat("XOrientation", 0).SetFloat("YOrientation", 1)])
            .SetList("Placeable List", Scenery.Select(s => new GffStruct()
                .SetString("TemplateResRef", "").SetString("Tag", "OW_PARADISE_SCENERY").SetInt("Appearance", s.Appearance)
                .SetLocString("LocName", new LocString(s.Name)).SetLocString("LocalizedName", new LocString(s.Name))
                .SetFloat("X", s.X).SetFloat("Y", s.Y).SetFloat("Z", 0).SetFloat("Bearing", s.Bearing)
                .SetInt("HasInventory", 0).SetInt("Useable", 0).SetInt("Static", 1).SetInt("Plot", 1)
                .SetInt("Lockable", 0).SetInt("Locked", 0).SetInt("Faction", 1).SetInt("Type", 0).SetInt("Hardness", 10).SetInt("HP", 30).SetInt("CurrentHP", 30)
                .SetInt("AutoRemoveKey", 0).SetInt("KeyRequired", 0).SetInt("BodyBag", 0).SetInt("AnimationState", 0)
                .SetString("Conversation", "").SetString("Description", "").SetList("ItemList", [])).ToList());
        File.WriteAllBytes(Path.Combine(dir, ForkRodSecurity.Blueprint + ".git"), Gff.Write(git, "GIT "));
        File.WriteAllBytes(Path.Combine(dir, ForkRodSecurity.Blueprint + ".gic"), Gff.Write(new GffStruct(), "GIC "));
    }
}
