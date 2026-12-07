using Godot;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// The lycanthrope's block in the class panel: three silver medallions on a chain (human, hybrid, animal), the one the character
/// wears lit, and under each the check it takes to change into it; under the chain the moon's disc and its name. On a full-moon day the
/// rings of the forms you are not in turn dark red. A medallion is the button for its form. Built from the group's rows
/// (the server's Lycanthrope group in ClassPanels.Lycan.cs), so the rows stay the source of truth.
/// </summary>
public partial class LycanForms : Control
{
    static readonly Color Dim = new("5B6275"), Ink = new("111319");
    const float Radius = 27;

    readonly Medallion[] _medals = new Medallion[3];
    readonly Color _theme;

    /// <summary>The panel's theme colour by animal: wolf steel blue, bear brown, boar rust, rat dusty olive, tiger amber (moon silver stays the moon's).</summary>
    public static Color ThemeOf(string animal) => animal switch
    {
        "Wolf" => new Color("8FA7C2"), "Bear" => new Color("B07F52"), "Boar" => new Color("B4573A"), "Rat" => new Color("9A9A6C"), "Tiger" => new Color("DDA23C"),
        _ => MoonDial.Silver,
    };

    /// <summary>A form's lines under its medallion: the ability changes, the damage reduction, what it fights with and whether it casts.</summary>
    static IEnumerable<string> TraitLines(string[] a)
    {
        if (a.Length < 7) yield break;
        var stats = new List<string>();
        foreach (var (key, v) in new[] { ("Str", a[0]), ("Dex", a[1]), ("Con", a[2]) })
            if (int.TryParse(v, out int n) && n != 0) stats.Add($"{UiLanguage.T(key)}{(n > 0 ? "+" : "")}{n}");
        if (stats.Count > 0) yield return string.Join("  ", stats);
        if (a[3].Length > 0) yield return string.Format(UiLanguage.T("DR {0}/{1}"), a[3], UiLanguage.T(a[4].Length > 0 ? a[4] : "magic"));
        if (a[5].Length > 0) yield return UiLanguage.T(a[5]);
        if (a[6].Length > 0) yield return UiLanguage.T(a[6]);
    }

    public LycanForms(int current, bool full, int phase, string moonName, string?[] checks, string?[] reasons, Action?[] press, Color theme, string[][] traits)
    {
        _theme = theme;
        MouseFilter = MouseFilterEnum.Ignore;
        var box = Ui.VBox(6);
        box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(box);
        box.SetAnchorsPreset(LayoutPreset.FullRect);

        var row = Ui.HBox(0);
        row.MouseFilter = MouseFilterEnum.Ignore;
        row.CustomMinimumSize = new Vector2(0, 172);
        box.AddChild(row);
        string[] names = ["Human form", "Hybrid form", "Animal form"];
        for (int i = 0; i < 3; i++)
        {
            var col = Ui.VBox(2);
            col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            col.MouseFilter = MouseFilterEnum.Ignore;
            var m = new Medallion(i, i == current, full, Radius, reasons[i], press[i], names[i], theme);
            m.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            _medals[i] = m;
            col.AddChild(m);
            var name = Ui.Text(UiLanguage.T(names[i]), Ui.TextStyle.Small, i == current ? theme.Lightened(0.25f) : Palette.TextSecondary);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            col.AddChild(name);
            var check = Ui.Text(checks[i] ?? "", Ui.TextStyle.Caption, full && i != current ? new Color("C0564F") : Palette.TextMuted);
            check.HorizontalAlignment = HorizontalAlignment.Center;
            col.AddChild(check);
            foreach (var line in TraitLines(traits[i]))
            {
                var t = Ui.Text(line, Ui.TextStyle.Caption, i == current ? Palette.Text : Palette.TextMuted);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                col.AddChild(t);
            }
            row.AddChild(col);
        }

        // The moon hangs under the chain.
        var moon = Ui.HBox(8);
        moon.Alignment = BoxContainer.AlignmentMode.Center;
        moon.MouseFilter = MouseFilterEnum.Ignore;
        var disc = new MoonDisc(phase, full);
        moon.AddChild(disc);
        var text = Ui.Text(UiLanguage.T(moonName), Ui.TextStyle.Small, full ? new Color("C0564F") : Palette.TextSecondary);
        text.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        moon.AddChild(text);
        box.AddChild(moon);

        // The rules that the medallions do not say, in plain lines.
        box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6), MouseFilter = MouseFilterEnum.Ignore });
        string[] notes = checks[0] == UiLanguage.T("at will")
            ? ["A change takes a standard action.", "A form larger than you ruins what you wear."]
            : ["A change takes a standard action.", "A form larger than you ruins what you wear.", "If you fail to return to human shape, you stay as you are until dawn."];
        foreach (var n in notes)
        {
            var l = Ui.Text("· " + UiLanguage.T(n), Ui.TextStyle.Caption, Palette.TextMuted);
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            box.AddChild(l);
        }
        CustomMinimumSize = new Vector2(0, 172 + 6 + 40 + 6 + 70);
    }

    /// <summary>The chain: a thin silver line through the three medallions' centres, drawn behind them.</summary>
    public override void _Draw()
    {
        if (_medals[0] == null || !IsInsideTree()) return;
        var a = _medals[0].GetGlobalRect().GetCenter() - GetGlobalRect().Position;
        var b = _medals[2].GetGlobalRect().GetCenter() - GetGlobalRect().Position;
        DrawLine(a, b, new Color(_theme, 0.55f), 2f, true);
        DrawLine(a + new Vector2(0, 5), b + new Vector2(0, 5), new Color(_theme, 0.2f), 1f, true);
    }

    public override void _Process(double delta) => QueueRedraw();

    sealed partial class MoonDisc : Control
    {
        readonly int _phase; readonly bool _full;
        public MoonDisc(int phase, bool full) { _phase = phase; _full = full; CustomMinimumSize = new Vector2(36, 36); MouseFilter = MouseFilterEnum.Ignore; }
        public override void _Draw() => MoonDial.Paint(this, new Vector2(18, 18), 13, _phase, _full);
    }

    sealed partial class Medallion : Control
    {
        readonly int _kind; readonly bool _current, _full; readonly float _r; readonly Action? _press; readonly Color _theme;
        bool _hover;

        public Medallion(int kind, bool current, bool full, float r, string? reason, Action? press, string name, Color theme)
        {
            _theme = theme;
            _kind = kind; _current = current; _full = full; _r = r; _press = reason is { Length: > 0 } ? null : press;
            CustomMinimumSize = new Vector2(r * 2 + 10, r * 2 + 10);
            MouseFilter = MouseFilterEnum.Stop;
            FocusMode = FocusModeEnum.All;
            MouseDefaultCursorShape = _press != null ? CursorShape.PointingHand : CursorShape.Arrow;
            TooltipText = reason is { Length: > 0 } ? UiLanguage.T(reason) : UiLanguage.T(name);
            MouseEntered += () => { _hover = true; QueueRedraw(); };
            MouseExited += () => { _hover = false; QueueRedraw(); };
            FocusEntered += QueueRedraw; FocusExited += QueueRedraw;
        }

        public override void _GuiInput(InputEvent e)
        {
            bool click = e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left };
            bool key = e.IsActionPressed("ui_accept");
            if ((click || key) && _press != null) { _press(); AcceptEvent(); }
        }

        public override void _Draw()
        {
            var c = Size / 2;
            Color ring = _current ? _theme : _full ? new Color("8C2F2B") : Dim;
            DrawCircle(c, _r, Ink, true, -1, true);
            DrawCircle(c, _r - 3, _current ? MoonDial.Night : new Color("171B26"), true, -1, true);
            if (_current) DrawArc(c, _r + 3.5f, 0, MathF.Tau, 64, new Color(_theme, 0.30f), 2f, true);   // the lit one glows
            DrawArc(c, _r, 0, MathF.Tau, 64, ring, _current ? 2.6f : 1.8f, true);
            if (_hover && _press != null || HasFocus()) DrawArc(c, _r + 2.5f, 0, MathF.Tau, 64, Palette.AccentBright, 1.4f, true);
            var ink = _current ? _theme.Lightened(0.15f) : (_press != null ? new Color("8E96A8") : Dim);
            switch (_kind)
            {
                case 0: Bust(c, ink, false); break;
                case 1: Bust(c, ink, true); break;
                default: Paw(c, ink); break;
            }
        }

        /// <summary>A head and shoulders; the hybrid's has pointed ears and a muzzle.</summary>
        void Bust(Vector2 c, Color ink, bool beast)
        {
            DrawCircle(c + new Vector2(0, -6), 7.5f, ink, true, -1, true);
            DrawColoredPolygon([c + new Vector2(-14, 15), c + new Vector2(-11, 5), c + new Vector2(11, 5), c + new Vector2(14, 15)], ink);
            if (!beast) return;
            DrawColoredPolygon([c + new Vector2(-7, -9), c + new Vector2(-5.5f, -19), c + new Vector2(-1, -12)], ink);
            DrawColoredPolygon([c + new Vector2(7, -9), c + new Vector2(5.5f, -19), c + new Vector2(1, -12)], ink);
            DrawColoredPolygon([c + new Vector2(-3, -4), c + new Vector2(3, -4), c + new Vector2(0, 2)], new Color(MoonDial.Night, 0.9f));
        }

        /// <summary>A paw print: the big pad and four toes.</summary>
        void Paw(Vector2 c, Color ink)
        {
            DrawColoredPolygon(Pad(c + new Vector2(0, 7), 10, 7.5f), ink);
            foreach (var (dx, dy, rx, ry) in new[] { (-11f, -4f, 3.6f, 4.6f), (-4f, -11f, 3.6f, 4.8f), (4f, -11f, 3.6f, 4.8f), (11f, -4f, 3.6f, 4.6f) })
                DrawColoredPolygon(Pad(c + new Vector2(dx, dy), rx, ry), ink);
        }

        static Vector2[] Pad(Vector2 c, float rx, float ry)
        {
            var p = new Vector2[16];
            for (int i = 0; i < p.Length; i++) { float a = MathF.Tau * i / p.Length; p[i] = c + new Vector2(MathF.Cos(a) * rx, MathF.Sin(a) * ry); }
            return p;
        }
    }
}
