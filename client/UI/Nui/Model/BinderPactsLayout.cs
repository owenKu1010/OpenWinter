using System.Text.Json.Nodes;

namespace OpenWinter.Client.UI.Nui.Model;

/// <summary>
/// PRC8's binder pact window (prc_nui_bnd_view, "prc_binder_pacts") read off its layout for our own window. PRC8 rebuilds it
/// on every step: the home view (a status line, the vestiges that can be bound, those bound now, Close) or one step of a pact
/// (a heading, PRC8's instructions, maybe a list of choices, Cancel Pact / Reset Choices / Continue). Element ids are fixed;
/// texts go through the window's binds (the 507 build writes them translated, some as strrefs). Godot-free for the tests.
/// </summary>
public sealed class BinderPactsLayout
{
    public const string WindowId = "prc_binder_pacts";
    public const string BindList = "binderHomeBindList", BoundList = "binderHomeBoundList", ChoiceList = "binderChoiceList";
    public const string Continue = "binderContinue", Reset = "binderReset", Cancel = "binderCancel", Close = "binderClose";

    public sealed record Button(string Id, string Label, bool Enabled, string Tooltip);
    public sealed record ListOf(string Id, string Heading, string NamesBind, string Tooltip);

    /// <summary>The home view (it has the two vestige lists) or a step of a pact.</summary>
    public bool Home => Lists.Any(l => l.Id == BindList);
    /// <summary>Headings and texts in layout order (a heading's Kind is "label", a text's "text").</summary>
    public List<(string Kind, string Text)> Lines { get; } = [];
    public List<ListOf> Lists { get; } = [];
    public Dictionary<string, Button> Buttons { get; } = [];

    static string Str(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";
    static bool Bool(JsonNode? n, bool absent) => n is JsonValue v && v.TryGetValue<bool>(out var b) ? b : absent;

    public static BinderPactsLayout Parse(JsonObject window, NuiBinds? binds = null)
    {
        var l = new BinderPactsLayout();
        string T(JsonNode? n) => binds != null ? binds.Text(n) : Str(n);
        string lastHeading = "";
        void Walk(JsonNode? n)
        {
            if (n is JsonArray a) { foreach (var c in a) Walk(c); return; }
            if (n is not JsonObject o) return;
            string type = Str(o["type"]), id = Str(o["id"]);
            if (type == "list")
            {
                // The template's one button: its id says which list, its label is bound to the names.
                var cell = o["row_template"] is JsonArray rt && rt.Count > 0 && rt[0] is JsonArray c0 && c0.Count > 0 ? c0[0] as JsonObject : null;
                if (cell != null && NuiBinds.IsBind(cell["label"], out var names))
                    l.Lists.Add(new ListOf(Str(cell["id"]), lastHeading, names, T(cell["tooltip"])));
                return;
            }
            if (type == "button" && id.Length > 0)
                l.Buttons[id] = new Button(id, T(o["label"]), Bool(o["enabled"], true), T(o["tooltip"]));
            else if (type is "label" or "text")
            {
                string s = T(o["value"]);
                if (s.Length > 0) { l.Lines.Add((type, s)); if (type == "label") lastHeading = s; }
            }
            foreach (var (k, c) in o)
                if (k is not ("type" or "id" or "value" or "label" or "tooltip")) Walk(c);
        }
        Walk(window["root"]);
        return l;
    }

    /// <summary>A list's names, from its bind (strings or strrefs, read through the binds when given).</summary>
    public static List<string> Names(JsonNode? bind, NuiBinds? binds = null) =>
        bind is JsonArray a ? a.Select(n => binds != null ? binds.Text(n) : Str(n)).ToList() : [];
}
