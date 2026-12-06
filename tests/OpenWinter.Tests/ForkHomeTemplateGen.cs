using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Writes the default home template (ow_home.are/.git/.gic and ow_store.utp) into the folder named by OW_HOME_TEMPLATE_GEN;
/// does nothing when it is not set. The room is the interior tileset tin01's closed 2x2 house "HomeLower01" (tiles 175-178).
/// <see cref="ForkHomeTemplateRealTests"/> then checks the files the way the engine reads them.
/// </summary>
public class ForkHomeTemplateGen
{
    [Fact]
    public void WriteTheTemplate()
    {
        string dir = Environment.GetEnvironmentVariable("OW_HOME_TEMPLATE_GEN") ?? "";
        if (dir.Length == 0) return;
        Directory.CreateDirectory(dir);
        int[] ids = { 177, 178, 175, 176 };   // index y*Width+x with y to the north: bottom row 177,178, top row 175,176
        var are = new GffStruct()
            .SetString("Tileset", "tin01").SetInt("Width", 2).SetInt("Height", 2)
            .SetString("Tag", "ow_home").SetString("ResRef", "ow_home")
            .SetLocString("Name", new LocString("家"))
            .SetString("Comments", "Default home template. A private copy per player.")
            .SetInt("Flags", 1).SetInt("NoRest", 0).SetInt("PlayerVsPlayer", 0)
            .SetInt("ModSpotCheck", 0).SetInt("ModListenCheck", 0).SetInt("LoadScreenID", 0)
            .SetInt("ChanceRain", 0).SetInt("ChanceSnow", 0).SetInt("ChanceLightning", 0).SetInt("WindPower", 0)
            .SetDWord("SunAmbientColor", 0xA0A0A0u).SetDWord("SunDiffuseColor", 0x808080u)
            .SetDWord("MoonAmbientColor", 0xA0A0A0u).SetDWord("MoonDiffuseColor", 0x808080u)
            .SetInt("DayNightCycle", 0).SetInt("IsNight", 0).SetInt("LightingScheme", 0).SetInt("ShadowOpacity", 60)
            .SetString("OnEnter", "").SetString("OnExit", "").SetString("OnHeartbeat", "").SetString("OnUserDefined", "")
            .SetList("Tile_List", ids.Select(id => new GffStruct().SetInt("Tile_ID", id).SetInt("Tile_Orientation", 0).SetInt("Tile_Height", 0)
                .SetInt("Tile_MainLight1", 1).SetInt("Tile_MainLight2", 1).SetInt("Tile_SrcLight1", 0).SetInt("Tile_SrcLight2", 0)
                .SetInt("Tile_AnimLoop1", 1).SetInt("Tile_AnimLoop2", 1).SetInt("Tile_AnimLoop3", 1)).ToList());
        File.WriteAllBytes(Path.Combine(dir, "ow_home.are"), Gff.Write(are, "ARE "));
        var git = new GffStruct()
            .SetStruct("AreaProperties", new GffStruct().SetInt("AmbientSndDay", 0).SetInt("AmbientSndDayVol", 0).SetInt("AmbientSndNight", 0)
                .SetInt("AmbientSndNitVol", 0).SetInt("EnvAudio", 0).SetInt("MusicBattle", 0).SetInt("MusicDay", 0).SetInt("MusicDelay", 0).SetInt("MusicNight", 0))
            .SetList("WaypointList", [new GffStruct().SetString("Tag", ForkHomes.EntryTag).SetString("TemplateResRef", "nw_waypoint001")
                .SetLocString("LocalizedName", new LocString("入口")).SetInt("HasMapNote", 0)
                .SetFloat("XPosition", 10).SetFloat("YPosition", 6).SetFloat("ZPosition", 0).SetFloat("XOrientation", 0).SetFloat("YOrientation", 1)]);
        File.WriteAllBytes(Path.Combine(dir, "ow_home.git"), Gff.Write(git, "GIT "));
        File.WriteAllBytes(Path.Combine(dir, "ow_home.gic"), Gff.Write(new GffStruct(), "GIC "));
        var utp = new GffStruct()
            .SetString("TemplateResRef", ForkHomes.StoreBlueprint).SetString("Tag", ForkHomes.StoreTag).SetInt("Appearance", 7)
            .SetLocString("LocName", new LocString("储物箱")).SetLocString("LocalizedName", new LocString("储物箱"))
            .SetInt("HasInventory", 1).SetInt("Useable", 1).SetInt("Static", 0).SetInt("Plot", 1)
            .SetInt("Lockable", 0).SetInt("Locked", 0).SetInt("Faction", 1).SetInt("Type", 0).SetInt("Hardness", 10).SetInt("HP", 30).SetInt("CurrentHP", 30)
            .SetInt("AutoRemoveKey", 0).SetInt("KeyRequired", 0).SetInt("BodyBag", 0).SetInt("AnimationState", 0)
            .SetString("Conversation", "").SetString("Description", "").SetString("Comment", "Home storage box; saved with the room, cannot be picked up.")
            .SetList("ItemList", []);
        File.WriteAllBytes(Path.Combine(dir, "ow_store.utp"), Gff.Write(utp, "UTP "));
        WriteYard(dir);
        WriteDoor(dir);
        WriteFurniture(dir);
    }

    // The yard: 3x3 of the rural tileset ttr01's plain grass (o01-o07, no rocks or trees), outdoors, lit by the area itself.
    // The names the home engine (zh-homes, ForkHomes.YardBlueprint / DoorBlueprint) looks for.
    const string YardName = "ow_home_yard", DoorName = "ow_home_door";

    static readonly int[] YardTiles = { 109, 114, 119, 117, 127, 118, 109, 114, 119 };

    static void WriteYard(string dir)
    {
        var are = new GffStruct()
            .SetString("Tileset", "ttr01").SetInt("Width", 3).SetInt("Height", 3)
            .SetString("Tag", YardName).SetString("ResRef", YardName)
            .SetLocString("Name", new LocString("庭院"))
            .SetString("Comments", "Default home yard. A private copy per player.")
            .SetInt("Flags", 4).SetInt("NoRest", 0).SetInt("PlayerVsPlayer", 0)
            .SetInt("ModSpotCheck", 0).SetInt("ModListenCheck", 0).SetInt("LoadScreenID", 0)
            .SetInt("ChanceRain", 0).SetInt("ChanceSnow", 0).SetInt("ChanceLightning", 0).SetInt("WindPower", 0)
            .SetDWord("SunAmbientColor", 0xA0A0A0u).SetDWord("SunDiffuseColor", 0xC0C0C0u)
            .SetDWord("MoonAmbientColor", 0x606880u).SetDWord("MoonDiffuseColor", 0x404868u)
            .SetInt("DayNightCycle", 0).SetInt("IsNight", 0).SetInt("LightingScheme", 0).SetInt("ShadowOpacity", 60)
            .SetString("OnEnter", "").SetString("OnExit", "").SetString("OnHeartbeat", "").SetString("OnUserDefined", "")
            .SetList("Tile_List", YardTiles.Select(id => new GffStruct().SetInt("Tile_ID", id).SetInt("Tile_Orientation", 0).SetInt("Tile_Height", 0)
                .SetInt("Tile_MainLight1", 1).SetInt("Tile_MainLight2", 1).SetInt("Tile_SrcLight1", 0).SetInt("Tile_SrcLight2", 0)
                .SetInt("Tile_AnimLoop1", 1).SetInt("Tile_AnimLoop2", 1).SetInt("Tile_AnimLoop3", 1)).ToList());
        File.WriteAllBytes(Path.Combine(dir, YardName + ".are"), Gff.Write(are, "ARE "));
        var git = new GffStruct()
            .SetStruct("AreaProperties", new GffStruct().SetInt("AmbientSndDay", 0).SetInt("AmbientSndDayVol", 0).SetInt("AmbientSndNight", 0)
                .SetInt("AmbientSndNitVol", 0).SetInt("EnvAudio", 0).SetInt("MusicBattle", 0).SetInt("MusicDay", 0).SetInt("MusicDelay", 0).SetInt("MusicNight", 0))
            .SetList("WaypointList", [new GffStruct().SetString("Tag", ForkHomes.EntryTag).SetString("TemplateResRef", "nw_waypoint001")
                .SetLocString("LocalizedName", new LocString("入口")).SetInt("HasMapNote", 0)
                .SetFloat("XPosition", 15).SetFloat("YPosition", 5).SetFloat("ZPosition", 0).SetFloat("XOrientation", 0).SetFloat("YOrientation", 1)]);
        File.WriteAllBytes(Path.Combine(dir, YardName + ".git"), Gff.Write(git, "GIT "));
        File.WriteAllBytes(Path.Combine(dir, YardName + ".gic"), Gff.Write(new GffStruct(), "GIC "));
    }

    // The door between rooms: placeables.2da 15036 "Door - Wooden 1", usable, plot (cannot be broken). No tag: the engine names it.
    static void WriteDoor(string dir)
    {
        var utp = Placeable(DoorName, 15036, "房门", useable: true);
        File.WriteAllBytes(Path.Combine(dir, DoorName + ".utp"), Gff.Write(utp, "UTP "));
    }

    static GffStruct Placeable(string resref, int appearance, string name, bool useable) => new GffStruct()
        .SetString("TemplateResRef", resref).SetString("Tag", "").SetInt("Appearance", appearance)
        .SetLocString("LocName", new LocString(name)).SetLocString("LocalizedName", new LocString(name))
        .SetInt("HasInventory", 0).SetInt("Useable", useable ? 1 : 0).SetInt("Static", 0).SetInt("Plot", 1)
        .SetInt("Lockable", 0).SetInt("Locked", 0).SetInt("Faction", 1).SetInt("Type", 0).SetInt("Hardness", 10).SetInt("HP", 30).SetInt("CurrentHP", 30)
        .SetInt("AutoRemoveKey", 0).SetInt("KeyRequired", 0).SetInt("BodyBag", 0).SetInt("AnimationState", 0)
        .SetString("Conversation", "").SetString("Description", "").SetString("Comment", "Home furniture; the engine gives it its use.")
        .SetList("ItemList", []);

    /// <summary>The furniture shop: blueprint, name, cost, function. The look is a stock placeables.2da row.</summary>
    static readonly (string Resref, int Appearance, string Name, int Cost, string Function)[] Furniture =
    {
        ("ow_fn_bed", 50, "单人床", 300, "Rest"),
        ("ow_fn_bedfancy", 286, "华丽的床", 900, "Rest"),
        ("ow_fn_lamp", 73, "落地灯", 120, "Light"),
        ("ow_fn_candle", 15401, "烛台", 40, "Light"),
        ("ow_fn_forge", 63, "锻造炉", 800, "Craft:forge"),
        ("ow_fn_anvil", 48, "铁砧", 400, "Craft:anvil"),
        ("ow_fn_loom", 323, "织布机", 500, "Craft:loom"),
        ("ow_fn_deskwizard", 303, "法师书桌", 700, "Craft:arcane"),
        ("ow_fn_table", 97, "桌子", 80, "****"),
        ("ow_fn_chair", 179, "椅子", 40, "****"),
        ("ow_fn_bookcase", 301, "书柜", 150, "****"),
        ("ow_fn_fireplace", 15043, "壁炉", 350, "****"),
    };

    static void WriteFurniture(string dir)
    {
        foreach (var f in Furniture)
            File.WriteAllBytes(Path.Combine(dir, f.Resref + ".utp"), Gff.Write(Placeable(f.Resref, f.Appearance, f.Name, useable: false), "UTP "));
        var rows = Furniture.Select((f, i) => $"{i}    {f.Resref}    {f.Name}    {f.Cost}    {f.Function}    ****");
        File.WriteAllText(Path.Combine(dir, "fork_furniture.2da"),
            "2DA V2.0\r\n\r\n     Placeable    Name    Cost    Function    Item\r\n" + string.Join("\r\n", rows) + "\r\n");
    }
}
