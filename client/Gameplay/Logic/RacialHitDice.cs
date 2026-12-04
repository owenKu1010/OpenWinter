using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenWinter.Client.Gameplay.Logic;

/// <summary>
/// A race with racial Hit Dice (ECL.2da RaceHD, in the class RaceClass) takes those levels first: until it has them, PRC8
/// (prc_enforce_feat RacialHD) takes back a level of any other class. The level-up windows offer only the racial class
/// until then, so the player never meets that refusal. No Godot here, so the tests read it too.
/// </summary>
public static class RacialHitDice
{
    /// <summary>The racial class and how many of its levels are still owed, or (-1, 0).</summary>
    public static (int Class, int Left) Owed(int raceDice, int raceClass, IEnumerable<(int Class, int Level)> classLevels)
    {
        if (raceDice <= 0 || raceClass < 0) return (-1, 0);
        int have = classLevels.Where(c => c.Class == raceClass).Sum(c => c.Level);
        return have < raceDice ? (raceClass, raceDice - have) : (-1, 0);
    }

    /// <summary>The English text key of why another class can't be taken yet; {0} levels left, {1} the racial class.</summary>
    public const string Reason = "Your race's Hit Dice come first: {0} more level(s) of {1}.";

    /// <summary>
    /// The level-up summary ("levelup-data") with every class but the racial one made unavailable, saying why, while racial
    /// levels are owed. <paramref name="ecl"/> reads a cell of ECL.2da (row, column); <paramref name="why"/> words the reason from
    /// the levels left and the racial class. The summary as it was otherwise.
    /// </summary>
    public static JsonElement Lock(JsonElement summary, Func<int, string, string> ecl, Func<int, int, string> why, out int racialClass)
    {
        racialClass = -1;
        if (summary.ValueKind != JsonValueKind.Object || !summary.TryGetProperty("race", out var race) || !race.TryGetInt32(out int r)
            || !summary.TryGetProperty("classLevels", out var levels) || !summary.TryGetProperty("classes", out var classes)) return summary;
        int dice = int.TryParse(ecl(r, "RaceHD"), out int d) ? d : 0, cls = int.TryParse(ecl(r, "RaceClass"), out int c) ? c : -1;
        var have = levels.EnumerateArray().Select(l => (l.GetProperty("id").GetInt32(), l.GetProperty("level").GetInt32()));
        var (owed, left) = Owed(dice, cls, have);
        if (owed < 0 || !classes.EnumerateArray().Any(k => k.GetProperty("id").GetInt32() == owed)) return summary;
        racialClass = owed;
        var root = JsonNode.Parse(summary.GetRawText())!.AsObject();
        foreach (var row in root["classes"]!.AsArray().OfType<JsonObject>())
        {
            if ((int)row["id"]! == owed || !(bool)(row["available"] ?? false)) continue;
            row["available"] = false;
            var reasons = row["reasons"] as JsonArray ?? new JsonArray();
            reasons.Add(why(left, owed));
            row["reasons"] = reasons;
        }
        return JsonDocument.Parse(root.ToJsonString()).RootElement.Clone();
    }
}
