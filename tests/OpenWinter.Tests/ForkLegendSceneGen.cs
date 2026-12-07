using OpenWinter.Aurora.Formats;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Writes the nine legendary-location scenes (request 763: ow_leg_*.are/.git/.gic) into the folder named by
/// OW_LEGEND_SCENE_GEN; does nothing when it is not set. Each is 3x3 of ttr01's plain grass (the home yard's tiles) with
/// static stock placeables around the edge and far side, the entry at the south and the middle left open for the challenge.
/// </summary>
public class ForkLegendSceneGen
{
    record Prop(int Appearance, float X, float Y, float Bearing = 0);
    record Scene(string ResRef, string TitleKey, uint Ambient, uint Diffuse, Prop[] Props);

    static readonly Scene[] Scenes =
    {
        new("ow_leg_buss", "Bussengeist Haunt", 0x504848u, 0x403838u,
            [new(302, 14.2f, 23.5f), new(302, 7.4f, 19.1f, 0.5f), new(186, 11.3f, 20.8f), new(77, 21.6f, 22.4f), new(235, 23.9f, 15.7f),
             new(337, 5.2f, 24.6f), new(338, 24.8f, 25.1f), new(110, 19.5f, 18.2f, 1.9f)]),
        new("ow_leg_crown", "Champion's Crown", 0xB0A890u, 0xE0D8B0u,
            [new(183, 15.2f, 25.4f, 3.14f), new(122, 9.3f, 24.7f), new(123, 21.2f, 24.9f), new(124, 4.6f, 16.3f), new(125, 25.5f, 15.2f),
             new(287, 4.4f, 10.8f, 1.57f), new(287, 25.7f, 9.9f, 1.57f), new(57, 12.1f, 23.2f), new(57, 18.4f, 23.4f)]),
        new("ow_leg_thief", "Court of Thieves", 0x404050u, 0x303040u,
            [new(313, 15.1f, 25.6f, 3.14f), new(9, 17.9f, 24.8f), new(7, 12.2f, 25.1f), new(423, 7.1f, 17.4f), new(97, 22.8f, 12.6f, 0.7f),
             new(61, 9.7f, 23.3f), new(61, 20.6f, 22.9f), new(344, 4.8f, 23.8f), new(341, 24.4f, 19.3f)]),
        new("ow_leg_frog", "The Frog God's Fane", 0x587860u, 0x608060u,
            [new(471, 15.0f, 24.2f), new(430, 15.3f, 27.1f, 3.14f), new(339, 8.6f, 22.4f), new(339, 21.7f, 21.8f), new(336, 6.2f, 15.1f),
             new(407, 24.9f, 16.7f), new(409, 4.7f, 25.2f), new(269, 11.8f, 22.1f), new(269, 18.3f, 22.3f)]),
        new("ow_leg_heward", "Heward's Hall", 0xB09878u, 0xC8B088u,
            [new(78, 7.8f, 25.1f), new(78, 22.4f, 25.0f), new(80, 5.1f, 18.6f), new(80, 24.9f, 18.4f), new(287, 10.6f, 9.7f),
             new(287, 19.7f, 9.4f), new(61, 11.4f, 24.1f), new(61, 18.9f, 24.0f), new(93, 15.2f, 27.0f, 3.14f)]),
        new("ow_leg_spire", "The Highest Spire", 0xA0A8B8u, 0xD0D8E8u,
            [new(236, 15.0f, 24.3f), new(290, 13.4f, 22.8f), new(345, 17.2f, 23.1f, 0.4f), new(337, 8.3f, 21.2f), new(343, 22.6f, 20.4f),
             new(187, 5.4f, 12.8f), new(129, 18.9f, 26.2f)]),
        new("ow_leg_wyrm", "Iron Wyrm Vault", 0x484850u, 0x484040u,
            [new(476, 15.1f, 26.0f, 3.14f), new(331, 10.4f, 22.6f), new(331, 20.1f, 23.0f, 2.1f), new(308, 7.2f, 17.8f), new(10, 17.4f, 24.1f),
             new(8, 12.8f, 24.4f), new(79, 5.6f, 24.2f), new(79, 24.7f, 24.0f), new(338, 24.3f, 13.1f)]),
        new("ow_leg_shell", "Olidammara's Shell", 0xA09880u, 0xD0C090u,
            [new(76, 15.0f, 23.0f), new(404, 15.0f, 23.0f), new(403, 12.7f, 22.1f, 0.8f), new(402, 17.4f, 22.3f, 2.3f), new(423, 6.9f, 18.2f),
             new(406, 24.2f, 21.3f), new(408, 4.9f, 24.7f), new(57, 10.9f, 24.6f), new(57, 19.2f, 24.5f)]),
        new("ow_leg_otyugh", "Otyugh Hole", 0x384030u, 0x303828u,
            [new(156, 11.6f, 21.4f), new(156, 18.8f, 19.7f, 1.2f), new(156, 14.1f, 24.9f, 2.6f), new(186, 8.2f, 17.3f), new(199, 21.9f, 23.8f),
             new(84, 5.3f, 22.9f), new(497, 24.6f, 17.9f), new(409, 7.4f, 26.1f), new(410, 22.7f, 26.4f), new(111, 16.6f, 17.1f, 0.9f)]),
    };

    static readonly int[] Tiles = { 109, 114, 119, 117, 127, 118, 109, 114, 119 };

    [Fact]
    public void WriteTheScenes()
    {
        string dir = Environment.GetEnvironmentVariable("OW_LEGEND_SCENE_GEN") ?? "";
        if (dir.Length == 0) return;
        Directory.CreateDirectory(dir);
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "localization", "cn.tsv"))) root = Path.GetDirectoryName(root)!;
        var cn = File.ReadAllLines(Path.Combine(root, "localization", "cn.tsv")).Select(l => l.Split('\t'))
            .Where(p => p.Length > 1).GroupBy(p => p[0]).ToDictionary(g => g.Key, g => g.Last()[1]);
        foreach (var s in Scenes)
        {
            var are = new GffStruct()
                .SetString("Tileset", "ttr01").SetInt("Width", 3).SetInt("Height", 3)
                .SetString("Tag", s.ResRef).SetString("ResRef", s.ResRef)
                .SetLocString("Name", new LocString(cn[s.TitleKey]))
                .SetString("Comments", "Legendary location scene (request 763).")
                .SetInt("Flags", 4).SetInt("NoRest", 0).SetInt("PlayerVsPlayer", 0)
                .SetInt("ModSpotCheck", 0).SetInt("ModListenCheck", 0).SetInt("LoadScreenID", 0)
                .SetInt("ChanceRain", 0).SetInt("ChanceSnow", 0).SetInt("ChanceLightning", 0).SetInt("WindPower", 0)
                .SetDWord("SunAmbientColor", s.Ambient).SetDWord("SunDiffuseColor", s.Diffuse)
                .SetDWord("MoonAmbientColor", s.Ambient).SetDWord("MoonDiffuseColor", s.Diffuse)
                .SetInt("DayNightCycle", 0).SetInt("IsNight", 0).SetInt("LightingScheme", 0).SetInt("ShadowOpacity", 60)
                .SetString("OnEnter", "").SetString("OnExit", "").SetString("OnHeartbeat", "").SetString("OnUserDefined", "")
                .SetList("Tile_List", Tiles.Select(id => new GffStruct().SetInt("Tile_ID", id).SetInt("Tile_Orientation", 0).SetInt("Tile_Height", 0)
                    .SetInt("Tile_MainLight1", 1).SetInt("Tile_MainLight2", 1).SetInt("Tile_SrcLight1", 0).SetInt("Tile_SrcLight2", 0)
                    .SetInt("Tile_AnimLoop1", 1).SetInt("Tile_AnimLoop2", 1).SetInt("Tile_AnimLoop3", 1)).ToList());
            File.WriteAllBytes(Path.Combine(dir, s.ResRef + ".are"), Gff.Write(are, "ARE "));
            var git = new GffStruct()
                .SetStruct("AreaProperties", new GffStruct().SetInt("AmbientSndDay", 0).SetInt("AmbientSndDayVol", 0).SetInt("AmbientSndNight", 0)
                    .SetInt("AmbientSndNitVol", 0).SetInt("EnvAudio", 0).SetInt("MusicBattle", 0).SetInt("MusicDay", 0).SetInt("MusicDelay", 0).SetInt("MusicNight", 0))
                .SetList("WaypointList", [new GffStruct().SetString("Tag", "OW_LEGEND_ENTRY").SetString("TemplateResRef", "nw_waypoint001")
                    .SetLocString("LocalizedName", new LocString("入口")).SetInt("HasMapNote", 0)
                    .SetFloat("XPosition", 15).SetFloat("YPosition", 4).SetFloat("ZPosition", 0).SetFloat("XOrientation", 0).SetFloat("YOrientation", 1)])
                .SetList("Placeable List", s.Props.Select(p => new GffStruct()
                    .SetString("TemplateResRef", "").SetString("Tag", "").SetInt("Appearance", p.Appearance)
                    .SetLocString("LocName", new LocString(cn[s.TitleKey])).SetLocString("LocalizedName", new LocString(cn[s.TitleKey]))
                    .SetInt("HasInventory", 0).SetInt("Useable", 0).SetInt("Static", 1).SetInt("Plot", 1)
                    .SetInt("Lockable", 0).SetInt("Locked", 0).SetInt("Faction", 1).SetInt("Type", 0).SetInt("Hardness", 10)
                    .SetInt("HP", 30).SetInt("CurrentHP", 30).SetInt("AnimationState", 0)
                    .SetFloat("X", p.X).SetFloat("Y", p.Y).SetFloat("Z", 0).SetFloat("Bearing", p.Bearing)).ToList());
            File.WriteAllBytes(Path.Combine(dir, s.ResRef + ".git"), Gff.Write(git, "GIT "));
            File.WriteAllBytes(Path.Combine(dir, s.ResRef + ".gic"), Gff.Write(new GffStruct(), "GIC "));
        }
    }
}
