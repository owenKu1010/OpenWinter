using System.Text.Json;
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

/// <summary>
/// The server's resources summary (ClassResources, the abilities notify's turn.resources) as the resources button draws it:
/// power points, each spontaneous caster's slots left of each spell level, the epic spell slots. Null: none of them.
/// </summary>
public sealed record ResourceSummary(ResourceSummary.Points? Psi, List<ResourceSummary.CasterClass> Classes, ResourceSummary.Epic? EpicSlots)
{
    public sealed record Points(int Left, int Most, bool Focused);
    public sealed record Level(int Number, int Left, int Most);
    public sealed record CasterClass(int Class, string Name, bool Arcane, List<Level> Levels);
    public sealed record Epic(int Left, int Most);

    public static ResourceSummary? Parse(JsonElement turn)
    {
        if (!turn.TryGetProperty("resources", out var r) || r.ValueKind != JsonValueKind.Object) return null;
        static int I(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.TryGetInt32(out int x) ? x : 0;
        static bool B(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;
        Points? psi = r.TryGetProperty("points", out var p) && p.ValueKind == JsonValueKind.Object ? new(I(p, "left"), I(p, "max"), B(p, "focused")) : null;
        var classes = new List<CasterClass>();
        if (r.TryGetProperty("classes", out var cs) && cs.ValueKind == JsonValueKind.Array)
            foreach (var c in cs.EnumerateArray())
                classes.Add(new(I(c, "cls"), c.TryGetProperty("name", out var nm) ? nm.GetString() ?? "" : "", B(c, "arcane"),
                    c.TryGetProperty("levels", out var ls) && ls.ValueKind == JsonValueKind.Array
                        ? ls.EnumerateArray().Select(l => new Level(I(l, "level"), I(l, "left"), I(l, "max"))).ToList() : []));
        Epic? epic = r.TryGetProperty("epic", out var e) && e.ValueKind == JsonValueKind.Object ? new(I(e, "left"), I(e, "max")) : null;
        return psi == null && classes.Count == 0 && epic == null ? null : new(psi, classes, epic);
    }
}
