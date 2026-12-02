using System.Text.Json.Nodes;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Progression;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Skills;

/// <summary>
/// Using Survival on purpose (tabletop rules, PH p.83; a fork addition): a window asks what for.
/// Track (<see cref="ForkTrails"/>); predict the weather, DC 15 for the next 24 hours and one more day for each 5 over,
/// once a day, outdoors (the forecast is real: the area's coming weather rolls are drawn then and kept); find true north,
/// automatic with 5 ranks, else DC 15. Getting along in the wild and the weather bonus are ForkWeatherSystem's; the game has
/// no getting lost, so nothing avoids it.
/// </summary>
public static class ForkSurvival
{
    public const string WindowId = "ow_survival", ForecastLocal = "OW_FORECAST_AT";
    public const int Dc = 15, Step = 5, NorthRanks = 5;

    public static bool Offer(World w, Creature c, int skill)
    {
        if ((c.IsPC ? c : HenchmanChoice.IsManual(c) ? w.Get<Creature>(c.Master) : null) is not { IsPC: true } player) return false;
        var rows = new JsonArray();
        void Button(string id, string text) => rows.Add((JsonNode)new JsonObject { ["type"] = "button", ["id"] = $"{id}{skill}_{c.Id}", ["label"] = text, ["width"] = 340f, ["height"] = 30f });
        if (c != player) rows.Add((JsonNode)new JsonObject { ["type"] = "label", ["value"] = c.Name.Resolve(w.Resources.Talk), ["text_halign"] = 1, ["height"] = 26f });
        Button("track", "追踪");
        Button("weather", "预测天气");
        Button("north", "辨认方向");
        var window = new JsonObject
        {
            ["version"] = 1, ["title"] = "生存", ["geometry"] = new JsonObject { ["x"] = -1f, ["y"] = -1f, ["w"] = 380f, ["h"] = 200f },
            ["resizable"] = true, ["collapsed"] = false, ["closable"] = true, ["transparent"] = false, ["border"] = true,
            ["root"] = new JsonObject { ["type"] = "col", ["children"] = rows },
        };
        w.System<NuiService>().Create(player, window, "", WindowId, "");
        return true;
    }

    public static void Clicked(World w, Creature player, string type, string element)
    {
        if (type != "click") return;
        int at = element.LastIndexOf('_');
        if (at < 0 || !uint.TryParse(element[(at + 1)..], out uint id) || w.Get<Creature>(id) is not { } c
            || c != player && (c.Master != player.Id || !HenchmanChoice.IsManual(c))) return;
        string what = element[..at].TrimEnd("0123456789".ToCharArray());
        if (!int.TryParse(element[what.Length..at], out int skill) || skill != w.System<SkillSystem>().Added(SkillSystem.SkillSurvival)) return;
        var nui = w.System<NuiService>();
        if (nui.Find(player, WindowId) is { } open) nui.Destroy(player, open.Token);
        switch (what)
        {
            case "track": w.System<ForkTrails>().Begin(c, skill); break;
            case "weather": Forecast(w, c, skill); break;
            case "north": North(w, c, skill); break;
        }
    }

    static void Tell(World w, Creature c, string text)
    {
        var player = c.IsPC ? c : w.Get<Creature>(c.Master) is { IsPC: true } m ? m : null;
        if (player != null) w.Output?.SendMessage(player, text);
    }

    static readonly string[] Names = ["晴", "雨", "雪"];

    /// <summary>Predicts the weather of the creature's area; returns the days forecast (0 failed or not possible).</summary>
    public static int Forecast(World w, Creature c, int skill)
    {
        if (c.Area is not { } area || area.IsInterior) { Tell(w, c, "在室内看不到天色，无法预测天气。"); return 0; }
        double day = w.Clock.HourMs / 1000.0 * 24;
        if (c.Locals.Floats.TryGetValue(ForecastLocal, out float last) && last > 0 && w.Time - last < day)
        {
            Tell(w, c, "你今天已经预测过天气了。");
            return 0;
        }
        c.Locals.Floats[ForecastLocal] = (float)Math.Max(w.Time, 0.001);
        c.Locals.Touch(ForecastLocal);
        var r = w.System<SkillSystem>().Check(c, skill, Dc);
        if (!r.Success) { Tell(w, c, "你看不准接下来的天气。"); return 0; }
        int days = 1 + (r.Total - Dc) / Step;
        var env = AreaSettings.Of(w, area);
        int perDay = Math.Max(1, (int)Math.Ceiling(day / WeatherSystem.RollInterval));
        while (env.Forecast.Count < days * perDay) env.Forecast.Add(WeatherSystem.Draw(env));
        var lines = new List<string> { $"你预测了接下来 {days} 天的天气：" };
        for (int d = 0; d < days; d++)
        {
            var part = env.Forecast.Skip(d * perDay).Take(perDay).ToList();
            var shown = new List<int> { d == 0 ? WeatherSystem.Current(area, env) : part[0] };
            foreach (int x in part) if (x != shown[^1]) shown.Add(x);
            lines.Add($"第 {d + 1} 天：{string.Join("转", shown.Select(x => Names[Math.Clamp(x, 0, 2)]))}");
        }
        if (env.WeatherOverride >= 0) lines.Add("（此地的天气另有安排，未必如你所料。）");
        Tell(w, c, string.Join("\n", lines));
        return days;
    }

    /// <summary>Where north is from the creature's facing: automatic with 5 ranks, else a DC 15 check. Null when it fails.</summary>
    public static string? North(World w, Creature c, int skill)
    {
        if (SkillSystem.Ranks(c, skill) < NorthRanks && !w.System<SkillSystem>().Check(c, skill, Dc).Success)
        {
            Tell(w, c, "你分不清方向。");
            return null;
        }
        // Facing is a bearing in radians from +X (east), +Y being north.
        float turn = MathF.PI / 2 - c.Facing;
        int i = ((int)MathF.Round(turn / (MathF.PI / 4)) % 8 + 8) % 8;
        string[] sides = ["正前方", "左前方", "左方", "左后方", "正后方", "右后方", "右方", "右前方"];
        string facing = SkillSystem.Compass(new System.Numerics.Vector3(MathF.Cos(c.Facing), MathF.Sin(c.Facing), 0));
        string text = $"北方在你的{sides[i]}（你面朝{facing}）。";
        Tell(w, c, text);
        return sides[i];
    }
}
