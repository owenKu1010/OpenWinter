using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Client.UI.Nui;
using OpenWinter.Client.UI.Nui.Model;

namespace OpenWinter.Client.UI;

/// <summary>
/// The PRC8 windows that were drawn as PRC builds them (C-PRC舊介面盤點, "部分") and now open a window of ours:
/// the spell description (prc_nui_dsc_view), the character sheet (prc_playerinfo) and the character resources
/// (prc_nui_res_view). The spell description and the sheet carry no live state, so ours replaces them outright. The
/// resources window keeps PRC8's window open but unseen: its script goes on setting the numbers (binds) and hears the
/// focus button, so no PRC8 rule is copied here; ours only shows them.
/// </summary>
public static partial class PrcNativeWindows
{
    public const string SpellDescription = "NUI_Spell_Description", CharacterSheet = "char_sheet_window", Resources = "prcResourceNui";

    /// <summary>Every string value of the given element type in a NUI window, in layout order.</summary>
    static IEnumerable<string> Values(JsonNode? n, string type)
    {
        if (n is JsonObject o)
        {
            if (o["type"] is JsonValue t && t.TryGetValue<string>(out var ty) && ty == type && o["value"] is JsonValue v && v.TryGetValue<string>(out var s))
                yield return s;
            foreach (var (_, c) in o) foreach (var x in Values(c, type)) yield return x;
        }
        else if (n is JsonArray a) foreach (var c in a) foreach (var x in Values(c, type)) yield return x;
    }

    static string Title(JsonObject? w) => w?["title"] is JsonValue t && t.TryGetValue<string>(out var s) ? s : "";

    /// <summary>PRC8's spell description: the spell's icon, name and text in a window of ours.</summary>
    public static bool ShowSpell(Node host, ClientSession session, JsonObject? window)
    {
        if (window == null) return false;
        string name = Title(window), icon = Values(window["root"], "image").FirstOrDefault() ?? "", text = Values(window["root"], "text").FirstOrDefault() ?? "";
        foreach (var old in host.GetChildren().OfType<SpellCard>()) old.QueueFree();
        var w = UiTheme.Window.Create<SpellCard>(name.Length > 0 ? name : UiLanguage.T("Spell"), new Vector2(520, 420), "book");
        w.MinSize = new Vector2(380, 240);
        w.AddResizeHandle();
        var row = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 14);
        if (icon.Length > 0)
        {
            var pic = UiTheme.Icon(session.Content, [icon], 1, 56);
            pic.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
            row.AddChild(pic);
        }
        var body = new RichTextLabel
        {
            BbcodeEnabled = false, Text = text.Trim().Length > 0 ? NwnText.Strip(text) : UiLanguage.T("No description."), FitContent = false, ScrollActive = true,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, Name = "SpellText",
        };
        row.AddChild(body);
        w.Body.AddChild(row);
        var ok = Ui.Button(UiLanguage.T("OK"), () => w.Close());
        ok.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        w.Body.AddChild(ok);
        host.AddChild(w);
        w.Position = ((w.GetViewportRect().Size - w.Size) / 2).Floor();
        w.Visible = true;
        WindowStack.Activate(w);
        return true;
    }

    public partial class SpellCard : UiTheme.Window { }

    /// <summary>
    /// PRC8's character sheet: ours is the character panel. A sheet of another creature (PRC8 shows the one being examined)
    /// is left to PRC8's window, as our panel shows only the player's own character.
    /// </summary>
    public static bool ShowSheet(ClientSession session, JsonObject? window, Action openOwn)
    {
        var labels = window == null ? [] : Values(window["root"], "label").ToList();
        int at = labels.IndexOf("Name:");
        string shown = at >= 0 && at + 1 < labels.Count ? labels[at + 1] : "";
        string own = session.Controlled?.DisplayName ?? "";
        if (shown.Length > 0 && own.Length > 0 && NwnText.Strip(shown) != own) return false;
        openOwn();
        return true;
    }

    /// <summary>Our resources window over PRC8's (kept open, unseen). Closing ours closes PRC8's.</summary>
    public static Control ShowResources(NuiManager nui, NuiWindowView prc)
    {
        foreach (var old in nui.GetChildren().OfType<ResourceWindow>()) old.QueueFree();
        var w = UiTheme.Window.Create<ResourceWindow>(UiLanguage.T("Class resources"), new Vector2(400, 170), "spells");
        w.Init(nui, prc);
        nui.AddChild(w);
        w.Position = new Vector2(w.GetViewportRect().Size.X - w.Size.X - 260, 120).Floor();
        w.Visible = true;
        WindowStack.Activate(w);
        return w;
    }

    public partial class ResourceWindow : UiTheme.Window
    {
        NuiManager _nui = null!;
        NuiWindowView _prc = null!;
        List<(string Name, string Bind)> _classes = [];
        VBoxContainer _rows = null!;
        bool _closing;

        public void Init(NuiManager nui, NuiWindowView prc)
        {
            _nui = nui; _prc = prc;
            _classes = PrcResourceText.SlotClasses(prc.Json);
            MinSize = new Vector2(360, 160);
            AddResizeHandle();
            _rows = new VBoxContainer { Name = "ResourceRows" };
            _rows.AddThemeConstantOverride("separation", 10);
            Body.AddChild(_rows);
            prc.Binds.Changed += _ => Callable.From(Fill).CallDeferred();
            prc.TreeExiting += () => { if (IsInstanceValid(this) && !_closing) { _closing = true; QueueFree(); } };
            Closed += () => { if (_closing) return; _closing = true; if (IsInstanceValid(_prc)) _nui.CloseByUser(_prc); };
            Fill();
        }

        string Text(string bind) => _prc.Binds.Get(bind) is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";

        void Fill()
        {
            if (!IsInstanceValid(this) || !IsInstanceValid(_prc)) return;
            foreach (var c in _rows.GetChildren()) c.QueueFree();
            if (PrcResourceText.Pair(Text("resourcePowerPoints")) is { } pp)
            {
                var row = Line(UiLanguage.T("Power points"), $"{pp.Left} / {pp.Most}", pp.Left, pp.Most);
                bool focused = Text("resourceFocusStatus") == "Focused";
                bool can = _prc.Binds.Get("resourceFocusEnabled") is JsonValue e && e.TryGetValue<bool>(out var b) && b;
                var focus = Ui.Button(focused ? UiLanguage.T("Psionically focused") : UiLanguage.T("Gain psionic focus"),
                    () => _nui.SendEvent(_prc.Token, "mouseup", "resourceFocusButton", -1, null));
                focus.Disabled = focused || !can;
                focus.TooltipText = focused ? UiLanguage.T("You are psionically focused.") : can ? UiLanguage.T("Attempt to gain Psionic Focus") : UiLanguage.T("You have no power points to gain focus with.");
                focus.Name = "FocusButton";
                row.AddChild(focus);
                _rows.AddChild(row);
            }
            foreach (var (name, bind) in _classes)
            {
                var slots = PrcResourceText.Slots(Text(bind));
                if (slots.Count == 0) continue;
                var box = new VBoxContainer();
                box.AddChild(new Label { Text = name, ThemeTypeVariation = "HeaderSmall" });
                var flow = new HFlowContainer();
                flow.AddThemeConstantOverride("h_separation", 6);
                flow.AddThemeConstantOverride("v_separation", 6);
                foreach (var (level, left, most) in slots) flow.AddChild(Chip(string.Format(UiLanguage.T("Circle {0}"), level), $"{left}/{most}", left == 0));
                box.AddChild(flow);
                _rows.AddChild(box);
            }
            if (PrcResourceText.Pair(Text("resourceEpicSpells")) is { } epic)
                _rows.AddChild(Line(UiLanguage.T("Epic spells"), $"{epic.Left} / {epic.Most}", epic.Left, epic.Most));
            if (_rows.GetChildCount() == 0)
                _rows.AddChild(new Label { Text = UiLanguage.T("You have no power points, spontaneous spell slots or epic spell slots to show."), AutowrapMode = TextServer.AutowrapMode.WordSmart });
            Size = new Vector2(Size.X, 0);
            ResetSize();
        }

        static HBoxContainer Line(string what, string value, int left, int most)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 10);
            row.AddChild(new Label { Text = what, CustomMinimumSize = new Vector2(90, 0) });
            var bar = new ProgressBar { MinValue = 0, MaxValue = Math.Max(1, most), Value = left, ShowPercentage = false, CustomMinimumSize = new Vector2(120, 14), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
            row.AddChild(bar);
            row.AddChild(new Label { Text = value, CustomMinimumSize = new Vector2(64, 0), HorizontalAlignment = HorizontalAlignment.Right });
            return row;
        }

        static Control Chip(string level, string value, bool spent)
        {
            var chip = new PanelContainer();
            chip.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.35f), 4, spent ? new Color(1, 1, 1, 0.15f) : UiTheme.Gold with { A = 0.5f }, 1, 8, 3));
            var col = new VBoxContainer();
            col.AddChild(new Label { Text = level, HorizontalAlignment = HorizontalAlignment.Center, Modulate = new Color(1, 1, 1, 0.7f) });
            col.AddChild(new Label { Text = value, HorizontalAlignment = HorizontalAlignment.Center, Modulate = spent ? new Color(1, 1, 1, 0.45f) : Colors.White });
            chip.AddChild(col);
            return chip;
        }
    }
}
