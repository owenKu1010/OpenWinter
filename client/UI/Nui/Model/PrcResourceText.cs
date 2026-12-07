using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OpenWinter.Client.UI.Nui.Model;

/// <summary>
/// Reading PRC8's character resources window (prc_nui_res_inc) off its binds for our own window (PrcNativeWindows):
/// PRC8 keeps computing the numbers, this only takes them apart. Godot-free, so the tests compile it.
/// </summary>
public static class PrcResourceText
{
    /// <summary>PRC8's "L0 3/4   L1 2/3" (a class's casts left of each spell level) as (level, left, most).</summary>
    public static List<(int Level, int Left, int Most)> Slots(string text) =>
        Regex.Matches(text, @"L(\d+)\s+(\d+)/(\d+)").Select(m => (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value))).ToList();

    /// <summary>PRC8's "PP 12 / 20" and "Epic Spells 2 / 3": the two numbers, or null.</summary>
    public static (int Left, int Most)? Pair(string text) =>
        Regex.Match(text, @"(\d+)\s*/\s*(\d+)") is { Success: true } m ? (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)) : null;

    /// <summary>
    /// The classes PRC8's resources window lists: (class name, the bind its slots come in), read off the window: each
    /// class row holds the class's name and a label bound to "resourceSlots_" + the class.
    /// </summary>
    public static List<(string Name, string Bind)> SlotClasses(JsonObject window)
    {
        var found = new List<(string, string)>();
        void Walk(JsonNode? n)
        {
            if (n is JsonArray a) { foreach (var c in a) Walk(c); return; }
            if (n is not JsonObject o) return;
            if (o["children"] is JsonArray kids)
            {
                string bind = "", name = "";
                foreach (var k in kids.OfType<JsonObject>())
                {
                    foreach (var key in new[] { "value", "label" })
                        if (k[key] is JsonObject b && b["bind"] is JsonValue bv && bv.TryGetValue<string>(out var bs) && bs.StartsWith("resourceSlots_")) bind = bs;
                    if (name.Length == 0 && k["type"] is JsonValue t && t.TryGetValue<string>(out var ty) && ty is "text" or "label" && k["value"] is JsonValue v && v.TryGetValue<string>(out var s)) name = s;
                }
                if (bind.Length > 0) { found.Add((name, bind)); return; }
            }
            foreach (var (_, c) in o) Walk(c);
        }
        Walk(window["root"]);
        return found;
    }

}
