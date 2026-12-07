using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Client.UI.Nui;
using OpenWinter.Client.UI.Nui.Model;
using OpenWinter.Net;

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

    /// <summary>
    /// The button that opens the resources window (spellbook and class panel title bars): it asks PRC8 for its window, as
    /// its /res did, and ours comes up over it.
    /// </summary>
    public static Control ResourcesButton(ClientSession session) => new ResourceStrip { Session = session, Name = "ResourcesButton" };

    /// <summary>
    /// The buttons that open PRC8's class windows drawn as ours (request 618, <c>prc-window</c>): runescar scribing and
    /// vestige pacts, each shown only to a character the server says can open it (abilities.turn.prcWindows).
    /// </summary>
    public static Control ClassWindowButtons(ClientSession session)
    {
        var row = new HBoxContainer { Name = "PrcClassWindows" };
        row.AddThemeConstantOverride("separation", 6);
        var rune = Ui.Ghost(UiLanguage.T("Scribe a runescar"), () => RunescarWindow.OpenFor(session));   // ours under RUNESCARS, else PRC8's
        rune.Name = "PrcWindow_runescar";
        rune.TooltipText = UiLanguage.T("Cut a new runescar: choose the place, the tier and the spell.");
        rune.Visible = false;
        row.AddChild(rune);
        var pact = Ui.Ghost(UiLanguage.T("Vestige pacts"), () => BinderWindow.OpenFor(session));   // ours under BINDING, else PRC8's
        pact.Name = "PrcWindow_binder";
        pact.TooltipText = UiLanguage.T("Contact and bind vestiges, or expel one.");
        pact.Visible = false;
        row.AddChild(pact);
        // The engine's incarnum: its soulmeld window, opened as the class panel's row opens it (ForkIncarnumPanel's act).
        var soul = Ui.Ghost(UiLanguage.T("Soulmelds"), () => session.Request("status-act", new { act = "incarnum-open", id = "incarnum/open" }));
        soul.Name = "PrcWindow_incarnum";
        soul.TooltipText = UiLanguage.T("Shape soulmelds, bind chakras and move essentia.");
        soul.Visible = false;
        row.AddChild(soul);
        // A7 / 659: the engine's shapechange window, for a character with a way to change shape (ShapeWindow asks once).
        var shape = Ui.Ghost(UiLanguage.T("Shapechange"), () => ShapeWindow.Instance?.Open());
        shape.Name = "PrcWindow_shape";
        shape.TooltipText = UiLanguage.T("Change into a form you know, set your quick slots, or turn back.");
        shape.Visible = ShapeWindow.HasShapes;
        row.AddChild(shape);
        // 686: Spell Thematics, for a character with the feat (ThematicWindow asks quietly, and again here).
        var theme = Ui.Ghost(UiLanguage.T("Spell Thematics"), () => ThematicWindow.Instance?.Open());
        theme.Name = "PrcWindow_thematic";
        theme.TooltipText = UiLanguage.T("Choose a thematic spell for each spell level, and the look of your casting.");
        theme.Visible = ThematicWindow.HasFeat;
        row.AddChild(theme);
        void Shapes()
        {
            if (!GodotObject.IsInstanceValid(row)) return;
            shape.Visible = ShapeWindow.HasShapes;
            theme.Visible = ThematicWindow.HasFeat;
            row.Visible = rune.Visible || pact.Visible || soul.Visible || shape.Visible || theme.Visible;
        }
        ShapeWindow.ShapesChanged += Shapes;
        ThematicWindow.HasFeatChanged += Shapes;
        row.TreeExiting += () => { ShapeWindow.ShapesChanged -= Shapes; ThematicWindow.HasFeatChanged -= Shapes; };
        row.Visible = shape.Visible || theme.Visible;
        ThematicWindow.Instance?.Probe();
        void OnNotify(NotifyMessage m)
        {
            if (m.Kind != "abilities" || m.Subject != session.ControlledId || !GodotObject.IsInstanceValid(row)) return;
            using var doc = System.Text.Json.JsonDocument.Parse(m.Json);
            if (!doc.RootElement.TryGetProperty("turn", out var t) || !t.TryGetProperty("prcWindows", out var list) || list.ValueKind != System.Text.Json.JsonValueKind.Array) return;
            var names = list.EnumerateArray().Select(e => e.GetString()).ToHashSet();
            rune.Visible = names.Contains("runescar");
            pact.Visible = names.Contains("binder");
            soul.Visible = names.Contains("incarnum");
            row.Visible = rune.Visible || pact.Visible || soul.Visible || shape.Visible || theme.Visible;
        }
        session.NotifyReceived += OnNotify;
        row.TreeExiting += () => session.NotifyReceived -= OnNotify;
        return row;
    }

    /// <summary>PRC8's spellbook window (prc_nui_sb_view; /sb, and what PRC8's level-up window opens when done).</summary>
    public const string PrcSpellbook = "prcSpellbookNui";

    /// <summary>
    /// Whether PRC8's spellbook is still needed by the controlled character: until the server has said what it can open
    /// (abilities.turn.prcWindows), and while it plays PRC8's incarnum ("prc-incarnum"), whose only window is that
    /// spellbook's incarnum page. Otherwise ours covers it: its spells, the runescar and soulmeld buttons in its header.
    /// </summary>
    public sealed class PrcSpellbookGate
    {
        HashSet<string>? _windows;
        uint _of;

        public PrcSpellbookGate(ClientSession session)
        {
            session.NotifyReceived += m =>
            {
                if (m.Kind != "abilities" || m.Subject != session.ControlledId) return;
                using var doc = System.Text.Json.JsonDocument.Parse(m.Json);
                if (!doc.RootElement.TryGetProperty("turn", out var t) || !t.TryGetProperty("prcWindows", out var list) || list.ValueKind != System.Text.Json.JsonValueKind.Array) return;
                _windows = list.EnumerateArray().Select(e => e.GetString() ?? "").ToHashSet();
                _of = m.Subject;
            };
            Session = session;
        }

        readonly ClientSession Session;

        public bool Needed => _windows == null || _of != Session.ControlledId || _windows.Contains("prc-incarnum");
    }

    /// <summary>
    /// The resources button: what is left at a glance (the server's ClassResources summary, kept up to date by the abilities
    /// notify): a psionic crystal with the power points (lit while focused), each spontaneous caster's rings of slots left by
    /// spell level in its magic's colour (arcane azure, divine gold), a gold star with the epic spell slots. Spent ones are
    /// dimmed. Not shown when the character has none of them. A click opens the full window (PRC8's, drawn as ours).
    /// </summary>
    public partial class ResourceStrip : Button
    {
        public ClientSession Session = null!;
        /// <summary>The verify capture's samples: the server's updates wait while set.</summary>
        public bool Hold;
        ResourceSummary? _sum;

        static readonly Color Psi = new("b073d8"), PsiGlow = new("ecd2ff"), Arcane = new("6b8ce8"), Divine = new("e0b54a"),
            Star = new("ffd27a"), Ink = Palette.Text, Muted = Palette.TextSecondary;
        const int FontSize = 13, H = 30, Gap = 8, Ring = 9;

        public override void _Ready()
        {
            Flat = true;
            AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            FocusMode = FocusModeEnum.All;
            MouseDefaultCursorShape = CursorShape.PointingHand;
            Visible = false;
            Pressed += () => { if (Host != null) ShowResources(Session, Host); };
            MouseEntered += QueueRedraw; MouseExited += QueueRedraw; FocusEntered += QueueRedraw; FocusExited += QueueRedraw;
            ButtonDown += QueueRedraw; ButtonUp += QueueRedraw;
            Session.NotifyReceived += OnNotify;
        }

        public override void _ExitTree() => Session.NotifyReceived -= OnNotify;

        void OnNotify(NotifyMessage m)
        {
            if (Hold || m.Kind != "abilities" || m.Subject != Session.ControlledId) return;
            using var doc = System.Text.Json.JsonDocument.Parse(m.Json);
            if (!doc.RootElement.TryGetProperty("turn", out var t) || t.ValueKind != System.Text.Json.JsonValueKind.Object) return;
            Show(ResourceSummary.Parse(t));
        }

        /// <summary>Shows a summary (null hides the button). Public for the verify capture.</summary>
        public void Show(ResourceSummary? sum)
        {
            _sum = sum;
            Visible = sum != null;
            TooltipText = sum == null ? "" : Tooltip(sum);
            CustomMinimumSize = new Vector2(sum == null ? 0 : Measure(sum), H);
            QueueRedraw();
        }

        /// <summary>Many levels over several casters fold each caster into one ring of all its slots.</summary>
        static bool Folded(ResourceSummary s) => s.Classes.Sum(c => c.Levels.Count) > 12;

        Font F => GetThemeDefaultFont();
        float TextW(string t) => F.GetStringSize(t, HorizontalAlignment.Left, -1, FontSize).X;

        float Measure(ResourceSummary s)
        {
            float w = 6;
            if (s.Psi is { } p) w += ChipW(18 + TextW($"{p.Left}/{p.Most}")) + Gap;
            foreach (var c in s.Classes)
                w += ChipW(TextW(c.Name) + 6 + (Folded(s) ? LevelW() : c.Levels.Count * LevelW())) + Gap;
            if (s.EpicSlots is { } e) w += ChipW(18 + TextW(EpicText(e))) + Gap;
            return w;
        }

        static float ChipW(float inner) => inner + 14;
        float LevelW() => TextW("9") + 2 * Ring + 8;
        static string EpicText(ResourceSummary.Epic e) => e.Most > 0 ? $"{e.Left}/{e.Most}" : e.Left.ToString();

        static string Tooltip(ResourceSummary s)
        {
            var lines = new List<string>();
            if (s.Psi is { } p)
            {
                lines.Add(UiLanguage.F("Power points: {0} / {1}", p.Left, p.Most));
                lines.Add(" · " + UiLanguage.T(p.Focused ? "Psionically focused" : "Not focused"));
            }
            foreach (var c in s.Classes)
            {
                lines.Add(UiLanguage.F("{0}: spell slots left", c.Name));
                foreach (var l in c.Levels) lines.Add(UiLanguage.F(" · level {0}: {1} / {2}", l.Number, l.Left, l.Most));
            }
            if (s.EpicSlots is { } e)
                lines.Add(e.Most > 0 ? UiLanguage.F("Epic spell slots: {0} / {1}", e.Left, e.Most) : UiLanguage.F("Epic spell slots: {0}", e.Left));
            lines.Add("");
            lines.Add(UiLanguage.T("Click for the full class resources window"));
            return string.Join("\n", lines);
        }

        public override void _Draw()
        {
            if (_sum is not { } s) return;
            bool hot = IsHovered() || HasFocus(), down = ButtonPressed || GetDrawMode() == DrawMode.Pressed;
            float x = 6, top = (Size.Y - 24) / 2;
            Rect2 Chip(float inner, Color edge, bool spent)
            {
                var r = new Rect2(x, top, ChipW(inner), 24);
                var box = new StyleBoxFlat { BgColor = new Color(0, 0, 0, down ? 0.75f : hot ? 0.62f : 0.5f), BorderColor = edge with { A = spent ? 0.3f : hot ? 1f : 0.6f } };
                box.SetBorderWidthAll(1); box.SetCornerRadiusAll(12); box.AntiAliasing = true;
                DrawStyleBox(box, r);
                x += r.Size.X + Gap;
                return r;
            }
            void Text(string t, float tx, Color c) => DrawString(F, new Vector2(tx, top + 17), t, HorizontalAlignment.Left, -1, FontSize, c);

            if (s.Psi is { } p)
            {
                string t = $"{p.Left}/{p.Most}";
                bool spent = p.Left <= 0;
                var r = Chip(18 + TextW(t), Psi, spent);
                var c = new Vector2(r.Position.X + 13, top + 12);
                // A crystal: an elongated hexagon, filled with light while focused.
                var hex = new[] { c + new Vector2(0, -8), c + new Vector2(5, -4), c + new Vector2(5, 4), c + new Vector2(0, 8), c + new Vector2(-5, 4), c + new Vector2(-5, -4) };
                if (p.Focused) { DrawColoredPolygon(hex, Psi with { A = 0.85f }); DrawCircle(c, 2f, PsiGlow); }
                DrawPolyline(hex.Append(hex[0]).ToArray(), (p.Focused ? PsiGlow : Psi) with { A = spent ? 0.4f : 1f }, 1.4f, true);
                Text(t, r.Position.X + 24, spent ? Muted with { A = 0.6f } : Ink);
            }
            foreach (var cl in s.Classes)
            {
                var colour = cl.Arcane ? Arcane : Divine;
                var levels = Folded(s) ? [new ResourceSummary.Level(-1, cl.Levels.Sum(l => l.Left), cl.Levels.Sum(l => l.Most))] : cl.Levels;
                bool spent = levels.All(l => l.Left <= 0);
                var r = Chip(TextW(cl.Name) + 6 + levels.Count * LevelW(), colour, spent);
                Text(cl.Name, r.Position.X + 7, spent ? Muted with { A = 0.6f } : colour.Lightened(0.35f));
                float lx = r.Position.X + 7 + TextW(cl.Name) + 6;
                foreach (var l in levels)
                {
                    bool none = l.Left <= 0;
                    // The spell level, then a ring that empties as its slots are spent, the casts left inside.
                    if (l.Number >= 0) Text(l.Number.ToString(), lx + 2, Muted with { A = none ? 0.5f : 0.9f });
                    var c = new Vector2(lx + TextW("9") + 4 + Ring, top + 12);
                    DrawArc(c, Ring, 0, Mathf.Tau, 24, colour with { A = 0.22f }, 2f, true);
                    if (l.Most > 0 && l.Left > 0)
                        DrawArc(c, Ring, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * Math.Min(1f, l.Left / (float)l.Most), 24, colour, 2f, true);
                    string n = l.Left.ToString();
                    DrawString(F, new Vector2(c.X - TextW(n) / 2, top + 17), n, HorizontalAlignment.Left, -1, FontSize, none ? Muted with { A = 0.5f } : Ink);
                    lx += LevelW();
                }
            }
            if (s.EpicSlots is { } e)
            {
                string t = EpicText(e);
                bool spent = e.Left <= 0;
                var r = Chip(18 + TextW(t), Star, spent);
                var c = new Vector2(r.Position.X + 13, top + 12);
                var star = Enumerable.Range(0, 10).Select(i => c + Vector2.FromAngle(-Mathf.Pi / 2 + i * Mathf.Pi / 5) * (i % 2 == 0 ? 8f : 3.4f)).ToArray();
                DrawColoredPolygon(star, Star with { A = spent ? 0.3f : 1f });
                Text(t, r.Position.X + 24, spent ? Muted with { A = 0.6f } : Ink);
            }
        }
    }

    /// <summary>
    /// The class resources window, ours through and through: what the server counts (ClassResources, abilities.turn.resources),
    /// kept up to date by the abilities notify. PRC8's window (prcResourceNui, /res) is shut as it opens and this one comes
    /// up instead (NuiManager.Replaced); the resources button opens it directly.
    /// </summary>
    /// <summary>Where the resources window opens (the HUD; set by Main).</summary>
    public static Node? Host;

    public static void ShowResources(ClientSession session, Node host)
    {
        if (host.GetChildren().OfType<ResourceWindow>().FirstOrDefault() is { } open) { WindowStack.Activate(open); return; }
        var w = UiTheme.Window.Create<ResourceWindow>(UiLanguage.T("Class resources"), new Vector2(400, 170), "spells");
        w.Init(session);
        host.AddChild(w);
        w.Position = new Vector2(w.GetViewportRect().Size.X - w.Size.X - 260, 120).Floor();
        w.Visible = true;
        WindowStack.Activate(w);
        session.Request("abilities");
    }

    public partial class ResourceWindow : UiTheme.Window
    {
        ClientSession _session = null!;
        ResourceSummary? _sum;
        VBoxContainer _rows = null!;
        string _focusNote = "";

        public void Init(ClientSession session)
        {
            _session = session;
            MinSize = new Vector2(360, 160);
            AddResizeHandle();
            _rows = new VBoxContainer { Name = "ResourceRows" };
            _rows.AddThemeConstantOverride("separation", 10);
            Body.AddChild(_rows);
            session.NotifyReceived += OnNotify;
            TreeExiting += () => session.NotifyReceived -= OnNotify;
            Closed += QueueFree;
            Fill();
        }

        void OnNotify(NotifyMessage m)
        {
            if (m.Kind == "psi-focus")
            {
                using var r = System.Text.Json.JsonDocument.Parse(m.Json);
                string result = r.RootElement.TryGetProperty("result", out var v) ? v.GetString() ?? "" : "";
                _focusNote = FocusText(result);
                Fill();
                if (result == "ok") _session.Request("abilities");
                return;
            }
            if (m.Kind != "abilities" || m.Subject != _session.ControlledId) return;
            using var doc = System.Text.Json.JsonDocument.Parse(m.Json);
            if (!doc.RootElement.TryGetProperty("turn", out var t) || t.ValueKind != System.Text.Json.JsonValueKind.Object) return;
            _sum = ResourceSummary.Parse(t);
            Fill();
        }

        void Fill()
        {
            if (!IsInstanceValid(this)) return;
            foreach (var c in _rows.GetChildren()) c.QueueFree();
            if (_sum?.Psi is { } pp)
            {
                var row = Line(UiLanguage.T("Power points"), $"{pp.Left} / {pp.Most}", pp.Left, pp.Most);
                // Gaining the focus (XPH: a full-round Concentration check, DC 20): the psi-focus request (接口需求 652).
                var focus = Ui.Button(pp.Focused ? UiLanguage.T("Psionically focused") : UiLanguage.T("Gain psionic focus"));
                focus.Disabled = pp.Focused;
                focus.TooltipText = pp.Focused ? UiLanguage.T("You are psionically focused.") : UiLanguage.T("A full-round action: a Concentration check against DC 20.");
                focus.Name = "FocusButton";
                focus.Pressed += () => { _focusNote = ""; _session.Request("psi-focus"); };
                row.AddChild(focus);
                _rows.AddChild(row);
                if (_focusNote != "")
                    _rows.AddChild(new Label { Text = _focusNote, AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(1, 0.9f, 0.7f) });
            }
            foreach (var cl in _sum?.Classes ?? [])
            {
                if (cl.Levels.Count == 0) continue;
                var box = new VBoxContainer();
                box.AddChild(new Label { Text = cl.Name, ThemeTypeVariation = "HeaderSmall" });
                var flow = new HFlowContainer();
                flow.AddThemeConstantOverride("h_separation", 6);
                flow.AddThemeConstantOverride("v_separation", 6);
                foreach (var l in cl.Levels) flow.AddChild(Chip(string.Format(UiLanguage.T("Circle {0}"), l.Number), $"{l.Left}/{l.Most}", l.Left == 0));
                box.AddChild(flow);
                _rows.AddChild(box);
            }
            if (_sum?.EpicSlots is { } epic)
                _rows.AddChild(Line(UiLanguage.T("Epic spells"), epic.Most > 0 ? $"{epic.Left} / {epic.Most}" : epic.Left.ToString(), epic.Left, Math.Max(epic.Most, epic.Left)));
            if (_rows.GetChildCount() == 0)
                _rows.AddChild(new Label { Text = UiLanguage.T("You have no power points, spontaneous spell slots or epic spell slots to show."), AutowrapMode = TextServer.AutowrapMode.WordSmart });
            Size = new Vector2(Size.X, 0);
            ResetSize();
        }

        static string FocusText(string result) => UiLanguage.T(result switch
        {
            "ok" => "You are now psionically focused.",
            "failed" => "Your Concentration check failed; the round is spent.",
            "focused" => "You are already psionically focused.",
            "notpsionic" => "You have no power points to focus with.",
            "noaction" => "You cannot spend a full-round action now.",
            _ => "The psionic focus could not be gained.",
        });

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
