using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OpenWinter.Client.UI.Nui.Model;

/// <summary>
/// PRC8's runescar scribing window (prc_nui_rb_view, "prc_runescar_scribe") read off its layout for our own window: the
/// window is rebuilt on every change with its values written in, so each layout is one state of the draft. Element ids
/// carry the layout generation ("runeScribeTier_3_g12"), which is sent back as it is. Godot-free, so the tests compile it.
/// </summary>
public sealed class RunescarScribeLayout
{
    public const string WindowId = "prc_runescar_scribe";
    public const string SpellNamesBind = "rb_sp_name";

    public sealed record Choice(int Value, string Label, string Id, bool Enabled, bool Picked, string Tooltip);

    /// <summary>The seven body locations (1 face … 7 right hand).</summary>
    public List<Choice> Locations { get; } = [];
    /// <summary>The five rune tiers: Label is PRC8's "L2  x1", Value the tier.</summary>
    public List<Choice> Tiers { get; } = [];
    /// <summary>The spell list's button id (its rows send it with their index), or "".</summary>
    public string SpellListId { get; private set; } = "";
    public string SpellIcon { get; private set; } = "";
    public string SpellName { get; private set; } = "";
    /// <summary>The selection panel's texts in order: location and tier, cost and damage, and the validation line.</summary>
    public List<string> Notes { get; } = [];
    public string CasterLevel { get; private set; } = "";
    public Choice? CasterDown { get; private set; }
    public Choice? CasterUp { get; private set; }
    public Choice? Cancel { get; private set; }
    public Choice? Save { get; private set; }

    static string Str(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";
    static bool Bool(JsonNode? n, bool absent) => n is JsonValue v && v.TryGetValue<bool>(out var b) ? b : absent;

    /// <summary>
    /// Reads one state. Texts go through the window's binds, which also turn PRC8's {"strref": n} into words (the 507 build
    /// writes most of them translated); the chosen rune's panel is what follows the spell list.
    /// </summary>
    public static RunescarScribeLayout Parse(JsonObject window, NuiBinds? binds = null)
    {
        var l = new RunescarScribeLayout();
        string T(JsonNode? n) => binds != null ? binds.Text(n) : Str(n);
        Choice Read(JsonObject o, int value)
        {
            bool enabled = Bool(o["enabled"], true);
            string tip = !enabled && T(o["disabled_tooltip"]) is { Length: > 0 } d ? d : T(o["tooltip"]);
            return new Choice(value, T(o["label"]), Str(o["id"]), enabled, Bool(o["encouraged"], false), tip);
        }
        bool inSelection = false;
        void Walk(JsonNode? n)
        {
            if (n is JsonArray a) { foreach (var c in a) Walk(c); return; }
            if (n is not JsonObject o) return;
            string type = Str(o["type"]), id = Str(o["id"]);
            if (id.Length > 0)
            {
                if (Regex.Match(id, @"^runeScribeLocation_(\d+)_g") is { Success: true } m) l.Locations.Add(Read(o, int.Parse(m.Groups[1].Value)));
                else if (Regex.Match(id, @"^runeScribeTier_(\d+)_g") is { Success: true } t) l.Tiers.Add(Read(o, int.Parse(t.Groups[1].Value)));
                else if (id.StartsWith("runeScribeSpell_g")) { l.SpellListId = id; inSelection = true; }
                else if (id.StartsWith("runeScribeCasterDown_g")) l.CasterDown = Read(o, -1);
                else if (id.StartsWith("runeScribeCasterUp_g")) l.CasterUp = Read(o, 1);
                else if (id.StartsWith("runeScribeCancel_g")) l.Cancel = Read(o, 0);
                else if (id.StartsWith("runeScribeSave_g")) l.Save = Read(o, 0);
            }
            else if (inSelection && type == "image") l.SpellIcon = T(o["value"]);
            else if (inSelection && type == "label")
            {
                // The panel's heading, the spell's name (after its icon), "Caster level", then the level between − and +.
                string s = T(o["value"]);
                if (l.CasterDown != null) { if (l.CasterLevel.Length == 0 && int.TryParse(s, out _)) l.CasterLevel = s; }
                else if (l.SpellIcon.Length > 0 && l.SpellName.Length == 0) l.SpellName = s;
            }
            else if (inSelection && type == "text") l.Notes.Add(T(o["value"]));
            foreach (var (k, c) in o)
                if (k is not ("type" or "id" or "value" or "label")) Walk(c);
        }
        Walk(window["root"]);
        return l;
    }

    /// <summary>The spell list's names, from its bind (an array of strings or strrefs, read through the binds when given).</summary>
    public static List<string> SpellNames(JsonNode? bind, NuiBinds? binds = null) =>
        bind is JsonArray a ? a.Select(n => binds != null ? binds.Text(n) : Str(n)).ToList() : [];
}
