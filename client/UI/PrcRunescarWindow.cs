using System.Text.Json.Nodes;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Client.UI.Nui;
using OpenWinter.Client.UI.Nui.Model;

namespace OpenWinter.Client.UI;

/// <summary>
/// Our runescar scribing window over PRC8's (prc_nui_rb_view, kept open and unseen; NuiManager.Skinned): a body chart of
/// the seven places a runescar can be cut, the five rune tiers with the cuts left today, the tier's spells, then the chosen
/// rune with its caster level, cost and PRC8's word on whether it can be scribed. Every click goes back to PRC8 by the
/// element's id, so its rules (Wisdom, uses, gold, XP, the 1d6 a tier of scribing damage) stay its own. PRC8 rebuilds its
/// window on every change; each rebuild opens this window anew where the last one stood.
/// </summary>
public partial class PrcRunescarWindow : UiTheme.Window
{
    static Vector2? _lastPosition;
    static readonly Color Scar = new("d0563c"), ScarGlow = new("ffd2a8");

    NuiManager _nui = null!;
    NuiWindowView _prc = null!;
    RunescarScribeLayout _layout = null!;
    bool _closing;

    public static Control Show(NuiManager nui, NuiWindowView prc)
    {
        foreach (var old in nui.GetChildren().OfType<PrcRunescarWindow>()) { old._closing = true; old.QueueFree(); }
        var w = Create<PrcRunescarWindow>(UiLanguage.T("Scribe a runescar"), new Vector2(760, 470), "spells");
        w.Name = "PrcRunescarWindow";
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
        _layout = RunescarScribeLayout.Parse(prc.Json, prc.Binds);
        prc.TreeExiting += () => { if (IsInstanceValid(this) && !_closing) { _closing = true; _lastPosition = Position; QueueFree(); } };
        Closed += () => { if (_closing) return; _closing = true; _lastPosition = Position; if (IsInstanceValid(_prc)) _nui.CloseByUser(_prc); };
        prc.Binds.Changed += b => { if (b == RunescarScribeLayout.SpellNamesBind) Callable.From(FillSpells).CallDeferred(); };
        Build();
    }

    VBoxContainer _spells = null!;

    void Build()
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        Body.AddChild(row);

        // The body chart.
        var left = new VBoxContainer { CustomMinimumSize = new Vector2(200, 0) };
        left.AddChild(Heading(UiLanguage.T("Where to cut it")));
        left.AddChild(new BodyChart { Window = this, Places = _layout.Locations, CustomMinimumSize = new Vector2(200, 300) });
        row.AddChild(left);

        // Tiers and spells.
        var mid = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        mid.AddThemeConstantOverride("separation", 8);
        mid.AddChild(Heading(UiLanguage.T("Rune tier (cuts left today)")));
        var tiers = new HBoxContainer();
        tiers.AddThemeConstantOverride("separation", 6);
        foreach (var t in _layout.Tiers)
        {
            int uses = int.TryParse(System.Text.RegularExpressions.Regex.Match(t.Label, @"x(\d+)").Groups[1].Value, out int u) ? u : 0;
            var b = Ui.Button(UiLanguage.F("Tier {0} ×{1}", t.Value, uses), () => Click(t.Id));
            b.Name = "Tier" + t.Value;
            b.Disabled = !t.Enabled;
            b.TooltipText = Say(t.Tooltip);
            b.CustomMinimumSize = new Vector2(70, 32);
            if (t.Picked) b.AddThemeColorOverride("font_color", ScarGlow);
            if (t.Picked) b.AddThemeStyleboxOverride("normal", Styles.Box(Scar with { A = 0.35f }, 4, Scar, 1, 8, 4));
            tiers.AddChild(b);
        }
        mid.AddChild(tiers);
        mid.AddChild(Heading(UiLanguage.T("Spells of this tier")));
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 220), SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _spells = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Name = "Spells" };
        _spells.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(_spells);
        mid.AddChild(scroll);
        row.AddChild(mid);
        FillSpells();

        // The chosen rune.
        var right = new VBoxContainer { CustomMinimumSize = new Vector2(250, 0) };
        right.AddThemeConstantOverride("separation", 8);
        right.AddChild(Heading(UiLanguage.T("The rune")));
        if (_layout.SpellName.Length > 0)
        {
            var named = new HBoxContainer();
            named.AddThemeConstantOverride("separation", 8);
            if (_layout.SpellIcon.Length > 0 && _nui.Session.Content is { } content) named.AddChild(UiTheme.Icon(content, [_layout.SpellIcon], 1, 44));
            named.AddChild(new Label { Text = _layout.SpellName, ThemeTypeVariation = "HeaderSmall", AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center, CustomMinimumSize = new Vector2(180, 0) });
            right.AddChild(named);
        }
        else right.AddChild(Note(UiLanguage.T("Pick a place, a tier and a spell.")));
        if (_layout.CasterDown != null && _layout.CasterUp != null)
        {
            var cl = new HBoxContainer();
            cl.AddThemeConstantOverride("separation", 6);
            cl.AddChild(new Label { Text = UiLanguage.T("Caster level"), SizeFlagsHorizontal = SizeFlags.ExpandFill });
            cl.AddChild(Step("−", _layout.CasterDown, "CasterDown"));
            cl.AddChild(new Label { Text = _layout.CasterLevel, CustomMinimumSize = new Vector2(36, 0), HorizontalAlignment = HorizontalAlignment.Center });
            cl.AddChild(Step("+", _layout.CasterUp, "CasterUp"));
            right.AddChild(cl);
        }
        foreach (var n in _layout.Notes) right.AddChild(Note(Say(n)));
        row.AddChild(right);

        var bottom = new HBoxContainer();
        bottom.AddThemeConstantOverride("separation", 10);
        bottom.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        if (_layout.Cancel is { } cancel) bottom.AddChild(Ui.Ghost(UiLanguage.T("Cancel"), () => Click(cancel.Id)));
        if (_layout.Save is { } save)
        {
            var go = Ui.Button(UiLanguage.T("Scribe the runescar"), () => Click(save.Id));
            go.Name = "Scribe";
            go.Disabled = !save.Enabled;
            go.TooltipText = Say(save.Tooltip);
            bottom.AddChild(go);
        }
        Body.AddChild(bottom);
    }

    void FillSpells()
    {
        if (!IsInstanceValid(this) || !IsInstanceValid(_prc)) return;
        foreach (var c in _spells.GetChildren()) c.QueueFree();
        var names = RunescarScribeLayout.SpellNames(_prc.Binds.Get(RunescarScribeLayout.SpellNamesBind), _prc.Binds);
        if (names.Count == 0) { _spells.AddChild(Note(UiLanguage.T("Pick a tier to see its spells."))); return; }
        for (int i = 0; i < names.Count; i++)
        {
            int index = i;
            var b = new SpellRow { Text = names[i], Alignment = HorizontalAlignment.Left, CustomMinimumSize = new Vector2(0, 32) };
            b.Pick = button => Click(_layout.SpellListId, index, button);
            b.TooltipText = UiLanguage.T("Left-click to choose; right-click for the spell's description.");
            if (names[i] == _layout.SpellName) b.AddThemeColorOverride("font_color", ScarGlow);
            _spells.AddChild(b);
        }
    }

    /// <summary>A spell's row: the left button picks it, the right opens its description (PRC8's, drawn as ours).</summary>
    partial class SpellRow : Button
    {
        public Action<int> Pick = _ => { };
        public override void _GuiInput(InputEvent e)
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: false }) { Pick(1); AcceptEvent(); }
        }
        public override void _Ready() => Pressed += () => Pick(0);
    }

    Button Step(string text, RunescarScribeLayout.Choice c, string name)
    {
        var b = Ui.Ghost(text, () => Click(c.Id));
        b.Name = name;
        b.Disabled = !c.Enabled;
        b.TooltipText = Say(c.Tooltip);
        b.CustomMinimumSize = new Vector2(34, 30);
        return b;
    }

    static Label Heading(string text) => new() { Text = text, ThemeTypeVariation = "HeaderSmall", Modulate = new Color("dcb969") };
    static Label Note(string text) => new() { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200, 0) };

    /// <summary>
    /// The body seen from the front (the character's left on the right): a figure drawn in lines with the seven places
    /// marked. An empty place is a ring that can be clicked, a scarred one a filled mark (its rune in the tooltip), the
    /// chosen one glows.
    /// </summary>
    partial class BodyChart : Control
    {
        public PrcRunescarWindow Window = null!;
        public List<RunescarScribeLayout.Choice> Places = [];
        int _hover = -1;

        static readonly Dictionary<int, Vector2> Spot = new()
        {
            [1] = new(0.5f, 0.11f),                                        // face
            [5] = new(0.25f, 0.36f), [2] = new(0.75f, 0.36f),              // right arm, left arm
            [6] = new(0.4f, 0.33f), [3] = new(0.6f, 0.33f),                // right chest, left chest
            [7] = new(0.14f, 0.6f), [4] = new(0.86f, 0.6f),                // right hand, left hand
        };

        Vector2 At(int place) => Spot.TryGetValue(place, out var s) ? s * Size : Vector2.Zero;

        int PlaceAt(Vector2 p)
        {
            foreach (var c in Places) if (At(c.Value).DistanceTo(p) <= 16) return c.Value;
            return -1;
        }

        public override void _GuiInput(InputEvent e)
        {
            if (e is InputEventMouseMotion m)
            {
                int h = PlaceAt(m.Position);
                if (h != _hover) { _hover = h; MouseDefaultCursorShape = h >= 0 ? CursorShape.PointingHand : CursorShape.Arrow; QueueRedraw(); }
            }
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } b && PlaceAt(b.Position) is >= 0 and var place
                && Places.FirstOrDefault(c => c.Value == place) is { Enabled: true } choice)
                Window.Click(choice.Id);
        }

        public override string _GetTooltip(Vector2 at)
        {
            int place = PlaceAt(at);
            return Places.FirstOrDefault(c => c.Value == place) is { } c ? Say(c.Tooltip) : "";
        }

        public override void _Draw()
        {
            var ink = new Color(0.86f, 0.8f, 0.68f, 0.5f);
            float w = Size.X, h = Size.Y;
            Vector2 P(float x, float y) => new(x * w, y * h);
            // Head, neck, shoulders, torso, arms and legs, in a few strokes.
            DrawArc(P(0.5f, 0.11f), h * 0.075f, 0, Mathf.Tau, 32, ink, 1.6f, true);
            DrawLine(P(0.5f, 0.185f), P(0.5f, 0.22f), ink, 1.6f, true);
            DrawPolyline([P(0.32f, 0.25f), P(0.68f, 0.25f), P(0.63f, 0.55f), P(0.37f, 0.55f), P(0.32f, 0.25f)], ink, 1.6f, true);
            DrawPolyline([P(0.32f, 0.25f), P(0.22f, 0.42f), P(0.14f, 0.58f)], ink, 1.6f, true);
            DrawPolyline([P(0.68f, 0.25f), P(0.78f, 0.42f), P(0.86f, 0.58f)], ink, 1.6f, true);
            DrawPolyline([P(0.42f, 0.55f), P(0.4f, 0.78f), P(0.38f, 0.97f)], ink, 1.6f, true);
            DrawPolyline([P(0.58f, 0.55f), P(0.6f, 0.78f), P(0.62f, 0.97f)], ink, 1.6f, true);
            var font = GetThemeDefaultFont();
            foreach (var c in Places)
            {
                var at = At(c.Value);
                bool hot = c.Value == _hover && c.Enabled;
                if (c.Picked) { DrawCircle(at, 15, Scar with { A = 0.35f }); DrawArc(at, 11, 0, Mathf.Tau, 24, ScarGlow, 2.2f, true); DrawCircle(at, 5, ScarGlow); }
                else if (c.Enabled) DrawArc(at, 10, 0, Mathf.Tau, 24, hot ? ScarGlow : Scar, hot ? 2.4f : 1.8f, true);
                else
                {
                    // Already scarred: a cut rune.
                    DrawCircle(at, 9, Scar with { A = 0.8f });
                    DrawLine(at + new Vector2(-4, -5), at + new Vector2(3, 5), new Color(0.1f, 0.05f, 0.04f), 1.6f, true);
                    DrawLine(at + new Vector2(3, -5), at + new Vector2(-1, 1), new Color(0.1f, 0.05f, 0.04f), 1.6f, true);
                }
                string name = UiLanguage.T(PlaceName(c.Value));
                var size = font.GetStringSize(name, HorizontalAlignment.Left, -1, 13);
                float y = c.Value is 6 or 3 ? at.Y + 26 : at.Y - 15;
                DrawString(font, new Vector2(at.X - size.X / 2, y), name, HorizontalAlignment.Left, -1, 13, c.Enabled || c.Picked ? new Color(0.93f, 0.88f, 0.78f) : new Color(0.7f, 0.62f, 0.55f, 0.8f));
            }
        }

        static string PlaceName(int place) => place switch
        {
            1 => "Face", 2 => "Left Arm", 3 => "Left Chest", 4 => "Left Hand", 5 => "Right Arm", 6 => "Right Chest", 7 => "Right Hand", _ => "",
        };
    }
}
