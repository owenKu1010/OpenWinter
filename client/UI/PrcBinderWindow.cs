using System.Text.Json.Nodes;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Client.UI.Nui;
using OpenWinter.Client.UI.Nui.Model;

namespace OpenWinter.Client.UI;

/// <summary>
/// Our vestige pact window over PRC8's (prc_nui_bnd_view, kept open and unseen; NuiManager.Skinned). Home: the binder's
/// standing (PRC8's status line), the vestiges that answer the call and those bound now, each marked by its own seal. A
/// step of a pact: PRC8's heading and instructions, its choices, and its buttons. Every click goes back to PRC8 by the
/// element's id (a right click on a vestige asks PRC8 for its description, which it writes in the chat), so the binding
/// check, the rituals' timers and the pact rules stay PRC8's. PRC8 rebuilds its window on every step; each rebuild opens
/// this window anew where the last one stood.
/// </summary>
public partial class PrcBinderWindow : UiTheme.Window
{
    static Vector2? _lastPosition;
    static readonly Color Teal = new("5fae9a"), TealGlow = new("c8f0e2"), Deep = new("0c1a17");

    NuiManager _nui = null!;
    NuiWindowView _prc = null!;
    BinderPactsLayout _layout = null!;
    readonly Dictionary<string, VBoxContainer> _lists = [];
    bool _closing;

    public static Control Show(NuiManager nui, NuiWindowView prc)
    {
        foreach (var old in nui.GetChildren().OfType<PrcBinderWindow>()) { old._closing = true; old.QueueFree(); }
        var w = Create<PrcBinderWindow>(UiLanguage.T("Vestige pacts"), new Vector2(760, 520), "spells");
        w.Name = "PrcBinderWindow";
        w.Init(nui, prc);
        nui.AddChild(w);
        var view = w.GetViewportRect().Size;
        w.Position = (_lastPosition ?? (view - w.Size) / 2).Clamp(Vector2.Zero, (view - w.Size).Max(Vector2.Zero)).Floor();
        w.Visible = true;
        WindowStack.Activate(w);
        return w;
    }

    static string Say(string prc) => ChatPhrases.Dialog(prc, UiLanguage.T);

    void Click(string id, int index = -1, int button = 0)
    {
        if (id.Length == 0 || !IsInstanceValid(_prc)) return;
        _lastPosition = Position;
        _nui.SendEvent(_prc.Token, "mouseup", id, index, new JsonObject { ["mouse_btn"] = button });
    }

    void Init(NuiManager nui, NuiWindowView prc)
    {
        _nui = nui; _prc = prc;
        _layout = BinderPactsLayout.Parse(prc.Json, prc.Binds);
        prc.TreeExiting += () => { if (IsInstanceValid(this) && !_closing) { _closing = true; _lastPosition = Position; QueueFree(); } };
        Closed += () => { if (_closing) return; _closing = true; _lastPosition = Position; if (IsInstanceValid(_prc)) _nui.CloseByUser(_prc); };
        prc.Binds.Changed += _ => Callable.From(FillLists).CallDeferred();
        if (_layout.Home) BuildHome(); else BuildStep();
        FillLists();
    }

    void BuildHome()
    {
        // The status line: "Effective Binder level 5 | Vestige level up to 3 | Bound 1/2 | ..." as chips.
        var status = _layout.Lines.FirstOrDefault(l => l.Kind == "text").Text ?? "";
        var chips = new HFlowContainer { Name = "Standing" };
        chips.AddThemeConstantOverride("h_separation", 6);
        chips.AddThemeConstantOverride("v_separation", 6);
        foreach (var part in status.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var chip = new PanelContainer();
            chip.AddThemeStyleboxOverride("panel", Styles.Box(Deep with { A = 0.85f }, 10, Teal with { A = 0.55f }, 1, 10, 3));
            chip.AddChild(new Label { Text = Say(part), Modulate = TealGlow });
            chips.AddChild(chip);
        }
        Body.AddChild(chips);
        foreach (var note in _layout.Lines.Where(l => l.Kind == "text").Skip(1)) Body.AddChild(Note(Say(note.Text)));

        var row = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 14);
        foreach (var list in _layout.Lists)
            row.AddChild(Column(list.Heading.Length > 0 ? list.Heading : UiLanguage.T(list.Id == BinderPactsLayout.BoundList ? "Bound now" : "Vestiges"),
                list, list.Id == BinderPactsLayout.BoundList));
        Body.AddChild(row);
        Body.AddChild(Buttons());
    }

    void BuildStep()
    {
        var heading = _layout.Lines.FirstOrDefault(l => l.Kind == "label").Text ?? "";
        var title = new Label { Text = Say(heading), ThemeTypeVariation = "HeaderLarge", Modulate = TealGlow, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(680, 0) };
        Body.AddChild(title);
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 120), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var texts = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var t in _layout.Lines.Where(l => l.Kind == "text")) texts.AddChild(Note(Say(t.Text)));
        scroll.AddChild(texts);
        Body.AddChild(scroll);
        foreach (var list in _layout.Lists) Body.AddChild(Column("", list, false));
        Body.AddChild(Buttons());
    }

    Control Column(string heading, BinderPactsLayout.ListOf list, bool bound)
    {
        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 6);
        if (heading.Length > 0) col.AddChild(new Label { Text = Say(heading), ThemeTypeVariation = "HeaderSmall", Modulate = new Color("dcb969") });
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 200), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Name = list.Id };
        rows.AddThemeConstantOverride("separation", 4);
        rows.SetMeta("bound", bound);
        scroll.AddChild(rows);
        col.AddChild(scroll);
        _lists[list.Id] = rows;
        return col;
    }

    void FillLists()
    {
        if (!IsInstanceValid(this) || !IsInstanceValid(_prc)) return;
        foreach (var list in _layout.Lists)
        {
            if (!_lists.TryGetValue(list.Id, out var rows)) continue;
            foreach (var c in rows.GetChildren()) c.QueueFree();
            var names = BinderPactsLayout.Names(_prc.Binds.Get(list.NamesBind), _prc.Binds);
            bool bound = (bool)rows.GetMeta("bound");
            bool vestiges = list.Id != BinderPactsLayout.ChoiceList;
            if (names.Count == 0)
            {
                rows.AddChild(Note(UiLanguage.T(bound ? "No vestige is bound to you." : vestiges ? "No vestige answers your call now." : "Nothing to choose.")));
                continue;
            }
            for (int i = 0; i < names.Count; i++)
            {
                int index = i;
                var b = new PactRow { Text = names[i], Alignment = HorizontalAlignment.Left, CustomMinimumSize = new Vector2(0, 36), Seal = vestiges, Bound = bound };
                b.Pick = button => Click(list.Id, index, button);
                b.TooltipText = Say(list.Tooltip);
                rows.AddChild(b);
            }
        }
    }

    Control Buttons()
    {
        var bottom = new HBoxContainer();
        bottom.AddThemeConstantOverride("separation", 10);
        foreach (var id in new[] { BinderPactsLayout.Cancel, BinderPactsLayout.Reset })
            if (_layout.Buttons.TryGetValue(id, out var b)) bottom.AddChild(Make(b, ghost: true));
        bottom.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        foreach (var id in new[] { BinderPactsLayout.Close, BinderPactsLayout.Continue })
            if (_layout.Buttons.TryGetValue(id, out var b)) bottom.AddChild(Make(b, ghost: id == BinderPactsLayout.Close));
        return bottom;
    }

    Button Make(BinderPactsLayout.Button b, bool ghost)
    {
        string text = Say(b.Label);
        var button = ghost ? Ui.Ghost(text, () => Click(b.Id)) : Ui.Button(text, () => Click(b.Id));
        button.Name = b.Id;
        button.Disabled = !b.Enabled;
        if (b.Tooltip.Length > 0) button.TooltipText = Say(b.Tooltip);
        if (!ghost) button.AddThemeStyleboxOverride("normal", Styles.Box(Teal with { A = 0.3f }, 4, Teal, 1, 14, 6));
        return button;
    }

    static Label Note(string text) => new() { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(240, 0) };

    /// <summary>
    /// A row of a list: the left button picks it, the right asks for its description. A vestige's row carries its seal: a
    /// ring with a sigil drawn from its name (the same vestige, the same seal), lit when the vestige is bound.
    /// </summary>
    partial class PactRow : Button
    {
        public Action<int> Pick = _ => { };
        public bool Seal, Bound;

        public override void _Ready()
        {
            Pressed += () => Pick(0);
            if (Seal) AddThemeConstantOverride("icon_max_width", 0);
            if (Seal) Text = "      " + Text;
            if (Bound) AddThemeColorOverride("font_color", TealGlow);
        }

        public override void _GuiInput(InputEvent e)
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: false }) { Pick(1); AcceptEvent(); }
        }

        public override void _Draw()
        {
            if (!Seal) return;
            var c = new Vector2(20, Size.Y / 2);
            float r = 11;
            var ink = Bound ? TealGlow : Teal with { A = 0.85f };
            if (Bound) DrawCircle(c, r + 2, Teal with { A = 0.3f });
            DrawArc(c, r, 0, Mathf.Tau, 28, ink, 1.4f, true);
            // A sigil from the name: three to six points on the ring joined in a fixed skipping order.
            int hash = Text.Trim().Aggregate(17, (h, ch) => unchecked(h * 31 + ch));
            int points = 3 + Math.Abs(hash % 4), skip = 1 + Math.Abs((hash >> 3) % Math.Max(1, points - 1));
            float turn = (hash >> 6 & 0xff) / 255f * Mathf.Tau;
            var pts = Enumerable.Range(0, points).Select(i => c + Vector2.FromAngle(turn + i * Mathf.Tau / points) * (r - 3)).ToArray();
            for (int i = 0; i < points; i++) DrawLine(pts[i * skip % points], pts[(i + 1) * skip % points], ink, 1.3f, true);
            DrawCircle(c, 1.8f, ink);
        }
    }
}
