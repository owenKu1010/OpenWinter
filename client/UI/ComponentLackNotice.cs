using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// A spell held back for want of its material components (request 444; the user, 12-05: "施法材料默認開吧 然後有開的話一樣跳出
/// 視窗提醒 可以勾選不要再跳出"). The server's <c>component-lack</c> notify {spell, name, items:[{kind:"pouch"|"symbol", name,
/// price, canBuy}], short, tags, matmode, gold} says what is missing; this card offers each item to buy
/// (<c>component-buy</c> {kind}), the gold still short in components with a way to the Curio Bazaar (<c>bazaar</c>), and
/// "Don't remind me again" (<c>component-remind</c> {off}, kept on the character, so the server stops sending). The
/// bazaar's component shelf can turn the reminder back on.
/// </summary>
public partial class ComponentLackNotice : PanelContainer
{
    const float Wide = 480;
    static readonly Color Leather = new("c9a46a"), Pale = new("ffe6b8");

    public sealed record Item(string Kind, string Name, int Price, bool CanBuy);

    readonly ClientSession _session;
    readonly string _spell;
    readonly List<Item> _items;
    readonly int _short, _gold;
    readonly string _matmode;
    readonly List<string> _tags;

    ComponentLackNotice(ClientSession session, string spell, List<Item> items, int shortGold, string matmode, List<string> tags, int gold)
    {
        _session = session; _spell = spell; _items = items; _short = shortGold; _matmode = matmode; _tags = tags; _gold = gold;
    }

    public static void Watch(ClientSession session, Node over)
    {
        session.NotifyReceived += m =>
        {
            if (m.Kind != "component-lack") return;
            using var doc = JsonDocument.Parse(m.Json);
            var d = doc.RootElement;
            static string Str(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? NwnText.Strip(v.GetString() ?? "") : "";
            static int Int(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.TryGetInt32(out int i) ? i : 0;
            var items = new List<Item>();
            if (d.TryGetProperty("items", out var list) && list.ValueKind == JsonValueKind.Array)
                foreach (var it in list.EnumerateArray())
                    items.Add(new Item(Str(it, "kind"), Str(it, "name"), Int(it, "price"),
                        !it.TryGetProperty("canBuy", out var cb) || cb.ValueKind != JsonValueKind.False));
            var tags = new List<string>();
            if (d.TryGetProperty("tags", out var t) && t.ValueKind == JsonValueKind.Array)
                foreach (var tag in t.EnumerateArray()) if (tag.ValueKind == JsonValueKind.String) tags.Add(tag.GetString() ?? "");
            string spell = Str(d, "name");
            Show(session, over, spell, items, Int(d, "short"), Str(d, "matmode"), tags, Int(d, "gold"));
        };
    }

    /// <summary>Shows the card now (also --verify-components).</summary>
    public static void Show(ClientSession session, Node over, string spell, List<Item> items, int shortGold, string matmode, List<string> tags, int gold)
    {
        over.GetNodeOrNull("ComponentLackNotice")?.Free();
        over.AddChild(new ComponentLackNotice(session, spell, items, shortGold, matmode, tags, gold) { Name = "ComponentLackNotice" });
    }

    public override void _Ready()
    {
        Theme = GameTheme.Theme;
        ZIndex = 92;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(Wide, 0);
        var frame = Styles.Box(new Color(0.07f, 0.055f, 0.04f, 0.97f), 8, Leather with { A = 0.8f }, 1, 20, 16);
        frame.BorderWidthTop = 3;
        AddThemeStyleboxOverride("panel", frame);
        AnchorLeft = AnchorRight = 0.5f;
        OffsetLeft = -Wide / 2; OffsetRight = Wide / 2; OffsetTop = 140;

        var column = Ui.VBox(Palette.Space3);
        AddChild(column);
        var head = Ui.HBox(Palette.Space2);
        head.AddChild(new OptionEmblem { Kind = "pouch", Main = Leather, Ember = Pale, CustomMinimumSize = new Vector2(52, 52), SizeFlagsVertical = SizeFlags.ShrinkCenter });
        var titles = Ui.VBox(0);
        titles.AddChild(Ui.Text(UiLanguage.T("Material components missing"), Ui.TextStyle.Caption, Leather, 13));
        titles.AddChild(Ui.Text(_spell.Length > 0 ? _spell : UiLanguage.T("The spell"), Ui.TextStyle.Title, Pale));
        head.AddChild(titles);
        column.AddChild(head);

        Line(column, _matmode == "book"
            ? "The spell wasn't cast: it needs the components its book names, carried in your pack."
            : "The spell wasn't cast: it needs a spell component pouch, or a holy symbol for a divine focus.", Palette.Text);
        if (_tags.Count > 0)
            Line(column, UiLanguage.F("Components: {0}", string.Join("、", _tags.Select(TagName))), Palette.TextSecondary);

        // What can be bought here and now.
        foreach (var item in _items)
        {
            var row = Ui.HBox(10);
            row.AddChild(new OptionEmblem { Kind = item.Kind == "symbol" ? "soul" : "pouch", Main = Leather, Ember = Pale, CustomMinimumSize = new Vector2(40, 40), SizeFlagsVertical = SizeFlags.ShrinkCenter });
            var words = Ui.VBox(0);
            words.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            words.AddChild(Ui.Text(item.Name.Length > 0 ? item.Name : UiLanguage.T(item.Kind == "symbol" ? "Holy symbol" : "Spell component pouch"), Ui.TextStyle.Strong, Pale, 14));
            words.AddChild(Ui.Text(UiLanguage.F("{0} gold", item.Price), Ui.TextStyle.Small, Palette.TextSecondary, 12));
            row.AddChild(words);
            string kind = item.Kind;
            var buy = Ui.Primary("Buy", () => { _session.Request("component-buy", new { kind }); QueueFree(); });
            buy.Name = "Buy_" + kind;
            buy.Disabled = !item.CanBuy;
            if (!item.CanBuy) buy.TooltipText = UiLanguage.T("Not enough gold.");
            row.AddChild(buy);
            column.AddChild(row);
        }

        // Components worth more than an item here: the bazaar's component shelf sells them.
        if (_short > 0)
        {
            var row = Ui.HBox(10);
            var words = Ui.Text(UiLanguage.F("Still short {0} gold of components.", _short), Ui.TextStyle.Secondary, Leather);
            words.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            words.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            row.AddChild(words);
            var bazaar = Ui.Button("Open the Curio Bazaar", () => { _session.Request("bazaar"); QueueFree(); });
            bazaar.Name = "OpenBazaar";
            row.AddChild(bazaar);
            column.AddChild(row);
        }
        Line(column, UiLanguage.F("You have {0} gold.", _gold), Palette.TextSecondary);

        var bottom = Ui.HBox(Palette.Space2);
        var never = new CheckBox { Text = UiLanguage.T("Don't remind me again"), FocusMode = FocusModeEnum.None, Name = "NeverAgain" };
        never.Toggled += on => _session.Request("component-remind", new { off = on });
        bottom.AddChild(never);
        bottom.AddChild(Ui.Spacer());
        bottom.AddChild(Ui.Button("Got it", QueueFree));
        column.AddChild(bottom);
    }

    /// <summary>A component tag as the book names it (M, F, DF, XP), or the tag itself.</summary>
    string TagName(string tag) => UiLanguage.T(tag.ToUpperInvariant() switch
    {
        "M" => "Material component",
        "F" => "Focus component",
        "DF" => "Divine focus",
        "XP" => "Experience cost",
        "V" => "Verbal component",
        "S" => "Somatic component",
        _ => ItemName(tag),
    });

    /// <summary>A component item's name from its blueprint (the server sends their tags, mc_diamonddust), or the tag.</summary>
    string ItemName(string tag)
    {
        try
        {
            if (_session.Content?.Resources is { } rm && rm.ReadGff(tag.ToLowerInvariant(), OpenWinter.Aurora.Resources.ResType.Uti) is { } uti)
            {
                string name = NwnText.Strip(uti.GetLocString("LocalizedName").Resolve(rm.Talk)).Trim();
                if (name.Length > 0) return name;
            }
        }
        catch (Exception) { }
        return tag;
    }

    static void Line(Control into, string text, Color colour)
    {
        var label = Ui.Text(UiLanguage.T(text), Ui.TextStyle.Secondary, colour);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(Wide - 50, 0);
        into.AddChild(label);
    }
}
