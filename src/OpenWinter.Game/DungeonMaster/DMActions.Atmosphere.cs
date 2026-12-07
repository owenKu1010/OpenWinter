using System.Numerics;
using OpenWinter.Game.Scripting.Functions;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.DungeonMaster;

/// <summary>
/// An area's atmosphere from C# (接口 512; the AI dungeon master's mood cards): sky, direction of the light, music and ambient
/// sound, next to what <see cref="SetWeather"/>, <see cref="SetFog"/>, <see cref="SetAmbient"/> (the light's colours) and
/// <see cref="SetSound"/> already do. Each takes the actor like the rest, raises NWNX_ON_DM_&lt;ACTION&gt;_BEFORE/_AFTER (AREA and the
/// values; a skip cancels it), changes what the area's scripts change (so a script's Get call reads it back) and tells the players'
/// clients at once. They return false when the action doesn't apply: a value that is no row of its 2DA, or no light direction.
/// The values are the original's 2DA rows (skyboxes.2da, ambientmusic.2da, ambientsound.2da); -1 leaves a value as it is.
/// </summary>
public static partial class DMActions
{
    static bool Row(World w, string table, int row) =>
        row == 0 || w.Resources.TwoDA(table) is not { RowCount: > 0 } sheet || row >= 0 && row < sheet.RowCount;

    /// <summary>An area's sky: a row of skyboxes.2da (0 none).</summary>
    public static bool SetSky(World w, DmActor s, Areas.Area area, int skybox)
    {
        if (skybox < 0 || !Row(w, "skyboxes", skybox)) return false;
        var data = new Dictionary<string, string> { ["AREA"] = DungeonMasterSystem.Hex(area.Id), ["SKYBOX"] = I(skybox) };
        return Single(w, s, "SET_SKY", data, () =>
        {
            AreaSettings.Of(w, area).SkyBox = skybox;
            w.Output?.Notify("area-skybox", area, new { skybox });
            return true;
        });
    }

    /// <summary>The direction the light comes from: type 0 the moon's, 1 the sun's; it need not be of length 1 (it is kept normalised, as SetAreaLightDirection does), but not zero. The clients change over in <paramref name="fadeSeconds"/>.</summary>
    public static bool SetLightDirection(World w, DmActor s, Areas.Area area, int type, Vector3 direction, float fadeSeconds = 0)
    {
        if (type is < 0 or > 1 || direction == Vector3.Zero || float.IsNaN(direction.X + direction.Y + direction.Z) || float.IsInfinity(direction.X + direction.Y + direction.Z)) return false;
        var data = new Dictionary<string, string>
        {
            ["AREA"] = DungeonMasterSystem.Hex(area.Id), ["TYPE"] = I(type), ["DIR_X"] = F(direction.X), ["DIR_Y"] = F(direction.Y), ["DIR_Z"] = F(direction.Z),
            ["FADE"] = F(fadeSeconds),
        };
        return Single(w, s, "SET_LIGHT_DIRECTION", data, () =>
        {
            var env = AreaSettings.Of(w, area);
            var dir = CoreFunctions.NormalizeVector(direction);
            if (type == 1) { env.SunDirection = dir; env.SunDirectionSet = true; }
            else { env.MoonDirection = dir; env.MoonDirectionSet = true; }
            w.Output?.Notify("area-light-direction", area, new { type, direction = SoundService.Vec(direction), fade = Math.Max(0, fadeSeconds) });
            return true;
        });
    }

    /// <summary>An area's background music: the rows of ambientmusic.2da by day, by night and in a fight (-1 leaves one as it is, 0 none); the same to the clients at once.</summary>
    public static bool SetMusic(World w, DmActor s, Areas.Area area, int day, int night, int battle)
    {
        if (day < 0 && night < 0 && battle < 0) return false;
        foreach (int row in new[] { day, night, battle })
            if (row >= 0 && !Row(w, "ambientmusic", row)) return false;
        var data = new Dictionary<string, string> { ["AREA"] = DungeonMasterSystem.Hex(area.Id), ["DAY"] = I(day), ["NIGHT"] = I(night), ["BATTLE"] = I(battle) };
        return Single(w, s, "SET_MUSIC", data, () =>
        {
            var env = AreaSettings.Of(w, area);
            if (day >= 0) env.MusicDay = day;
            if (night >= 0) env.MusicNight = night;
            if (battle >= 0) env.MusicBattle = battle;
            SoundService.NotifyAudio(w, area);
            return true;
        });
    }

    /// <summary>An area's ambient sound (the sounds around): the rows of ambientsound.2da by day and by night (-1 leaves one as it is, 0 none). The volume and whether it plays at all are <see cref="SetSound"/>'s.</summary>
    public static bool SetAmbientSound(World w, DmActor s, Areas.Area area, int day, int night)
    {
        foreach (int row in new[] { day, night })
            if (row >= 0 && !Row(w, "ambientsound", row)) return false;
        return SetSound(w, s, area, day, night, -1, -1);
    }
}
