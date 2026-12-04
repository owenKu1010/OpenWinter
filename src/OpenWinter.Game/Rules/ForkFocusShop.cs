using System.Text.Json.Nodes;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;

namespace OpenWinter.Game.Rules;

/// <summary>
/// G10: the small window that lets a player buy the focus a spell lacks (PHB 3.5 p.174: an item that costs gold, held and
/// not spent). It opens when a cast is refused because the focus is missing and fork_focus has the item
/// (<see cref="ForkFocus.Buy"/> takes the gold and gives it). Not a shop: no stock, no seller; it is the engine's stand-in
/// until a module sells the items.
/// </summary>
public static class ForkFocusShop
{
    public const string WindowId = "ow_focusbuy";
    const int DescWidth = 19;   // characters that fit a line of the card, to size the description's box

    /// <summary>The fork_focus label of the focus this spell needs and the caster lacks (of the alternatives the class may use, the first the table has), or null.</summary>
    public static string? Lacking(World w, Creature c, int spell, int spellClass = -1)
    {
        string focus = Spells.SpellTable.ComponentFocus(w, spell);
        if (focus.Length == 0 || ForkPreCast.HasFocus(w, c, spell, spellClass)) return null;
        return ForkFocus.Allowed(w, focus, spellClass, c).FirstOrDefault(l => ForkFocus.Find(w, l) >= 0);
    }

    // Palette (design guide §4): the window itself is the engine's dark one; gold is the one accent, parchment the text,
    // a muted tan the second line, and a rust red only for a shortfall.
    static JsonObject Rgb(int r, int g, int b) => new() { ["r"] = r, ["g"] = g, ["b"] = b, ["a"] = 255 };
    static readonly (int R, int G, int B) Gold = (240, 176, 40), Parchment = (232, 217, 176), Tan = (168, 146, 106), Rust = (201, 102, 72);
    const float CardWidth = 380f;

    static JsonObject Tint(JsonObject node, (int R, int G, int B) c) { node["foreground_color"] = Rgb(c.R, c.G, c.B); return node; }

    // font_size, font_bold and wordwrap are the client's NUI extensions (a stock NUI ignores them and draws the plain label).
    static JsonObject Text(string text, (int R, int G, int B) color, float h = 24f, int halign = 0, int size = 0, bool bold = false, bool wrap = false)
    {
        var o = Tint(new JsonObject { ["type"] = "label", ["value"] = text, ["text_halign"] = halign, ["text_valign"] = wrap ? 1 : 0, ["height"] = h, ["width"] = CardWidth }, color);
        if (size > 0) o["font_size"] = size;
        if (bold) o["font_bold"] = 1;
        if (wrap) o["wordwrap"] = true;
        return o;
    }

    static JsonObject Rect(float x, float y, float w, float h) => new() { ["x"] = x, ["y"] = y, ["w"] = w, ["h"] = h };

    // NUI draw-list items: 0 polyline, 2 circle, 4 text, 6 line, 7 rect (anchored at the element's top-left).
    static JsonObject Item(int type, (int R, int G, int B) c, JsonObject extra, bool fill = false, float thick = 1.5f)
    {
        var o = new JsonObject { ["type"] = type, ["color"] = Rgb(c.R, c.G, c.B), ["fill"] = fill ? 1 : 0, ["line_thickness"] = thick, ["order"] = 1, ["render"] = 0 };
        foreach (var kv in extra) o[kv.Key] = kv.Value?.DeepClone();
        return o;
    }

    static JsonObject Point(float x, float y) => new() { ["x"] = x, ["y"] = y };

    /// <summary>The rule under the title: two gold lines and a diamond in the middle, the mark of a scroll's heading.</summary>
    static JsonObject Rule()
    {
        float mid = CardWidth / 2, y = 7f;
        return new JsonObject
        {
            ["type"] = "spacer", ["width"] = CardWidth, ["height"] = 14f,
            ["draw_list"] = new JsonArray
            {
                (JsonNode)Item(6, Gold, new JsonObject { ["a"] = Point(16, y), ["b"] = Point(mid - 12, y) }),
                (JsonNode)Item(6, Gold, new JsonObject { ["a"] = Point(mid + 12, y), ["b"] = Point(CardWidth - 16, y) }),
                (JsonNode)Item(0, Gold, new JsonObject { ["points"] = new JsonArray { mid - 7f, y, mid, y - 6f, mid + 7f, y, mid, y + 6f, mid - 7f, y } }, thick: 1.5f),
            },
        };
    }

    /// <summary>The price line: a gold coin and the cost on the left, the purse on the right (rust red when it is short).</summary>
    static JsonObject Price(int cost, int purse)
    {
        var purseColor = purse >= cost ? Tan : Rust;
        return new JsonObject
        {
            ["type"] = "spacer", ["width"] = CardWidth, ["height"] = 34f,
            ["draw_list"] = new JsonArray
            {
                (JsonNode)Item(2, Gold, new JsonObject { ["rect"] = Rect(12, 5, 24, 24) }, fill: true),                    // a coin: gold disc, darker rim ring
                (JsonNode)Item(2, (150, 100, 20), new JsonObject { ["rect"] = Rect(17, 10, 14, 14) }, thick: 1.5f),
                (JsonNode)Item(4, Gold, new JsonObject { ["rect"] = Rect(46, 5, 170, 26), ["text"] = $"{cost} 金币", ["font_size"] = 20, ["font_bold"] = 1 }),
                (JsonNode)Item(4, purseColor, new JsonObject { ["rect"] = Rect(236, 8, 140, 22), ["text"] = $"身上有 {purse}" }),
            },
        };
    }

    /// <summary>Shows the buy window for the focus the spell lacks, to the caster's player; nothing if no focus is lacking.</summary>
    public static void Offer(World w, Creature c, int spell, int spellClass = -1)
    {
        if ((c.IsPC ? c : null) is not { } player || Lacking(w, c, spell, spellClass) is not { } label) return;
        var t = w.Resources.TwoDA(ForkFocus.Table);
        int row = ForkFocus.Find(w, label), cost = Math.Max(0, t.GetInt(row, "Cost", 0));
        bool enough = cost <= c.Gold;
        var nui = w.System<NuiService>();
        var rows = new JsonArray
        {
            (JsonNode)Text($"施放《{Progression.ProgressionRules.SpellName(w, spell)}》要带着", Tan, 22f),
            Text(t.Get(row, "Name"), Gold, 36f, 0, 26, bold: true),
            Rule(),
        };
        string desc = t.Get(row, "Desc");
        int lines = Math.Max(1, (desc.Length + DescWidth - 1) / DescWidth);
        rows.Add((JsonNode)Text(desc, Parchment, 22f * lines + 6f, 1, wrap: true));
        rows.Add((JsonNode)Price(cost, c.Gold));
        if (!enough) rows.Add((JsonNode)Text($"还差 {cost - c.Gold} 金币，先去赚够再回来", Rust, 22f));
        rows.Add((JsonNode)new JsonObject
        {
            ["type"] = "button", ["id"] = $"buy_{label}", ["label"] = enough ? $"付 {cost} 金币购买" : "金币不够",
            ["enabled"] = enough, ["width"] = CardWidth, ["height"] = 36f,
        });
        float height = 22f + 36f + 14f + 22f * lines + 6f + 34f + (enough ? 0f : 22f) + 36f + 80f;   // rows plus the title bar and padding
        var window = new JsonObject
        {
            ["version"] = 1, ["title"] = "器材", ["geometry"] = new JsonObject { ["x"] = -1f, ["y"] = -1f, ["w"] = 420f, ["h"] = height },
            ["resizable"] = true, ["collapsed"] = false, ["closable"] = true, ["transparent"] = false, ["border"] = true,
            ["root"] = new JsonObject
            {
                ["type"] = "col",
                ["children"] = new JsonArray { (JsonNode)new JsonObject { ["type"] = "group", ["border"] = false, ["scrollbars"] = 2,
                    ["children"] = new JsonArray { (JsonNode)new JsonObject { ["type"] = "col", ["children"] = rows } } } },
            },
        };
        nui.Create(player, window, "", WindowId, "");
    }

    /// <summary>A click in the window: "buy_&lt;label&gt;" buys it, and the window closes.</summary>
    public static void Clicked(World w, Creature player, string type, string element)
    {
        if (type != "click" || !element.StartsWith("buy_")) return;
        string label = element[4..];
        var nui = w.System<NuiService>();
        if (ForkFocus.Buy(w, player, label))
            w.Output?.SendMessage(player, $"买下了 {ForkFocus.NameOf(w, label)}。");
        else
            w.Output?.SendMessage(player, "买不了这件法器（金币不够，或已经带着）。");
        if (nui.Find(player, WindowId) is { } win) nui.Destroy(player, win.Token);
    }
}
