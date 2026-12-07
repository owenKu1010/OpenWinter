using Godot;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// The crafting windows' look: an artificer's bench. The frame is dark tooled leather; the order on the right is a sheet
/// of parchment pinned to the bench, written in ink, with a wax seal stamped on its corner — gold "准" when the work can
/// start, red "缺" when something is missing. The parchment slip is the one thing that stands out; the rest stays quiet.
/// </summary>
public static partial class CraftArt
{
    public static readonly Color Leather = new("1c1510"), LeatherLight = new("2a2017"), Stitch = new("8c6c36");
    public static readonly Color Parchment = new("e8d6ad"), ParchmentEdge = new("b8975e");
    public static readonly Color Ink = new("33240f"), InkMuted = new("6e5634"), InkGold = new("8a5a12"), InkXp = new("5b3a8a"), InkRed = new("8e2b22");
    public static readonly Color WaxRed = new("9a2a20"), WaxGold = new("c79a3e");

    /// <summary>The window: tooled leather with a stitched gold seam inside the edge.</summary>
    public static StyleBox Window()
    {
        var s = Styles.Box(Leather, 8, Stitch with { A = 0.85f }, 2, 20, 18, shadow: 24, shadowAlpha: 0.6f);
        return s;
    }

    /// <summary>A leather pocket for a column (darker, no border).</summary>
    public static StyleBox Pocket(int pad = 10) => Styles.Box(new Color(0, 0, 0, 0.26f), 6, new Color(1, 1, 1, 0.05f), 1, pad);

    /// <summary>A title in the Display face with a small icon in front, as a brass plate on the bench.</summary>
    public static Control Plate(string icon, string title, string sub)
    {
        var row = Ui.HBox(Palette.Space3);
        if (Icons.Get(icon, 64) is { } tex)
            row.AddChild(new TextureRect { Texture = tex, CustomMinimumSize = new Vector2(30, 30), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, Modulate = Palette.AccentBright, MouseFilter = Control.MouseFilterEnum.Ignore });
        var words = Ui.VBox(0);
        words.AddChild(Ui.Text(title, Ui.TextStyle.Title, Palette.AccentBright, 22));
        if (sub.Length > 0) words.AddChild(Ui.Text(sub, Ui.TextStyle.Caption, Palette.TextSecondary));
        row.AddChild(words);
        return row;
    }

    /// <summary>A heading with a thin stitched line after it, for the leather columns.</summary>
    public static Control Heading(string text)
    {
        var row = Ui.HBox(8);
        row.AddChild(Ui.Text(text, Ui.TextStyle.Heading, Palette.Accent, 15));
        row.AddChild(new Stitching { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(0, 4) });
        return row;
    }

    /// <summary>A recipe on the workshop page: a leather tile with an icon, a name and one line on what it makes.</summary>
    public static Button Recipe(string icon, string title, string sub, Action pressed, bool chosen = false)
    {
        var b = new Button { FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 58), Flat = false, ClipText = true };
        foreach (var (state, bg, edge) in new[] { ("normal", chosen ? LeatherLight.Lerp(Palette.Accent, 0.18f) : LeatherLight, chosen ? Palette.AccentBright : Stitch with { A = 0.45f }), ("hover", LeatherLight.Lightened(0.08f), Palette.AccentBright),
            ("pressed", LeatherLight.Darkened(0.2f), Palette.Accent), ("disabled", LeatherLight with { A = 0.5f }, Stitch with { A = 0.2f }), ("focus", LeatherLight, Palette.AccentBright) })
            b.AddThemeStyleboxOverride(state, Styles.Box(bg, 6, edge, 1, 10, 6));
        var row = Ui.HBox(10);
        row.MouseFilter = Control.MouseFilterEnum.Ignore;
        row.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        row.OffsetLeft = 10; row.OffsetRight = -8;
        if (Icons.Get(icon, 64) is { } tex)
            row.AddChild(new TextureRect { Texture = tex, CustomMinimumSize = new Vector2(34, 34), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, Modulate = chosen ? Palette.AccentBright : Palette.Accent, MouseFilter = Control.MouseFilterEnum.Ignore });
        var words = Ui.VBox(0);
        words.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        words.MouseFilter = Control.MouseFilterEnum.Ignore;
        words.AddChild(Ui.Text(title, Ui.TextStyle.Strong, Palette.Text, 15));
        if (sub.Length > 0)
        {
            var s = Ui.Text(sub, Ui.TextStyle.Small, Palette.TextSecondary, 12);
            s.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            words.AddChild(s);
        }
        row.AddChild(words);
        b.AddChild(row);
        b.Pressed += pressed;
        return b;
    }

    /// <summary>A line on a list (an item, a spell, an ability): flat until hovered, gold when it's the one chosen.</summary>
    public static Button Line(string text, Action pressed, bool chosen = false, string? badge = null)
    {
        var b = new TipButton { Text = badge == null ? text : $"{badge}   {text}", FocusMode = Control.FocusModeEnum.None, Alignment = HorizontalAlignment.Left, ClipText = true };
        b.AddThemeStyleboxOverride("normal", Styles.Box(chosen ? Palette.AccentGlow : Colors.Transparent, 4, chosen ? Palette.Accent : null, 1, 10, 5));
        b.AddThemeStyleboxOverride("hover", Styles.Box(new Color(1, 1, 1, 0.06f), 4, Stitch with { A = 0.6f }, 1, 10, 5));
        b.AddThemeStyleboxOverride("pressed", Styles.Box(Palette.AccentGlow, 4, Palette.Accent, 1, 10, 5));
        b.AddThemeStyleboxOverride("disabled", Styles.Box(Palette.AccentGlow, 4, Palette.Accent, 1, 10, 5));
        b.AddThemeColorOverride("font_color", chosen ? Palette.AccentBright : Palette.Text);
        b.AddThemeColorOverride("font_hover_color", Palette.AccentBright);
        b.AddThemeColorOverride("font_disabled_color", Palette.AccentBright);
        b.Pressed += pressed;
        return b;
    }

    /// <summary>Ink text on the parchment.</summary>
    public static Label InkText(string text, Color? color = null, int size = 15, bool wrap = true, Ui.TextStyle style = Ui.TextStyle.Reading)
    {
        var l = Ui.Text(text, style, color ?? Ink, size);
        if (wrap) l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return l;
    }

    /// <summary>A ledger line on the parchment: the item, a dotted leader, the sum.</summary>
    public static Control Ledger(string label, string value, Color? color = null)
    {
        var row = Ui.HBox(6);
        row.AddChild(InkText(label, InkMuted, 14, wrap: false));
        row.AddChild(new Leader { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkEnd, CustomMinimumSize = new Vector2(12, 8) });
        var v = InkText(value, color ?? Ink, 16, wrap: false, style: Ui.TextStyle.Strong);
        row.AddChild(v);
        return row;
    }

    /// <summary>A short ink rule across the parchment.</summary>
    public static Control Rule() => new Leader { Solid = true, CustomMinimumSize = new Vector2(0, 6) };

    /// <summary>The dotted line between a ledger item and its sum.</summary>
    public partial class Leader : Control
    {
        public bool Solid;
        public override void _Ready() { MouseFilter = MouseFilterEnum.Ignore; Resized += QueueRedraw; }
        public override void _Draw()
        {
            float y = Size.Y - 3;
            if (Solid) { DrawLine(new Vector2(0, Size.Y / 2), new Vector2(Size.X, Size.Y / 2), InkMuted with { A = 0.45f }, 1); return; }
            for (float x = 2; x < Size.X - 2; x += 5) DrawCircle(new Vector2(x, y), 0.9f, InkMuted with { A = 0.6f });
        }
    }

    /// <summary>A stitched seam: short gold dashes.</summary>
    public partial class Stitching : Control
    {
        public override void _Ready() { MouseFilter = MouseFilterEnum.Ignore; Resized += QueueRedraw; }
        public override void _Draw()
        {
            float y = Size.Y / 2;
            for (float x = 0; x < Size.X; x += 9) DrawLine(new Vector2(x, y), new Vector2(Math.Min(x + 5, Size.X), y), Stitch with { A = 0.55f }, 1.4f);
        }
    }
}

/// <summary>
/// The order slip: parchment with a ragged edge, pinned at the top, a seal on the lower right. Put its words in
/// <see cref="Body"/>. <see cref="Stamp"/> sets the seal; a new verdict presses it down once (the window's one movement).
/// </summary>
public partial class ParchmentSlip : PanelContainer
{
    public enum Seal { None, Ready, Missing }

    public VBoxContainer Body { get; private set; } = null!;
    Seal _seal = Seal.None;
    float _press = 1f;
    readonly float[] _jitter = new float[64];

    public Seal Current => _seal;

    public override void _Ready()
    {
        var pad = new StyleBoxEmpty { ContentMarginLeft = 20, ContentMarginRight = 20, ContentMarginTop = 24, ContentMarginBottom = 48 };
        AddThemeStyleboxOverride("panel", pad);
        Body = Ui.VBox(Palette.Space2);
        AddChild(Body);
        var rng = new Random(1337);
        for (int i = 0; i < _jitter.Length; i++) _jitter[i] = (float)rng.NextDouble();
        Resized += QueueRedraw;
    }

    public void Clear() { foreach (var c in Body.GetChildren()) c.QueueFree(); }

    public void Stamp(Seal seal)
    {
        if (seal == _seal) return;
        _seal = seal;
        if (seal == Seal.None) { QueueRedraw(); return; }
        _press = 1.7f;
        var t = CreateTween();
        t.TweenMethod(Callable.From<float>(v => { _press = v; QueueRedraw(); }), 1.7f, 1f, 0.2).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
    }

    Vector2[] Outline(Rect2 r)
    {
        var pts = new List<Vector2>();
        int n = 14;
        float J(int i) => (_jitter[i % _jitter.Length] - 0.5f) * 3.2f;
        for (int i = 0; i < n; i++) pts.Add(new Vector2(r.Position.X + r.Size.X * i / n, r.Position.Y + J(i)));
        for (int i = 0; i < n; i++) pts.Add(new Vector2(r.End.X + J(i + 14), r.Position.Y + r.Size.Y * i / n));
        for (int i = 0; i < n; i++) pts.Add(new Vector2(r.End.X - r.Size.X * i / n, r.End.Y + J(i + 28)));
        for (int i = 0; i < n; i++) pts.Add(new Vector2(r.Position.X + J(i + 42), r.End.Y - r.Size.Y * i / n));
        return pts.ToArray();
    }

    public override void _Draw()
    {
        var r = new Rect2(Vector2.Zero, Size).Grow(-3);
        // a soft shadow under the sheet, then the sheet
        DrawColoredPolygon(Outline(new Rect2(r.Position + new Vector2(3, 5), r.Size)), new Color(0, 0, 0, 0.35f));
        var sheet = Outline(r);
        DrawColoredPolygon(sheet, CraftArt.Parchment);
        // age: a darker band near the edges, and two faint stains
        DrawRect(new Rect2(r.Position, new Vector2(r.Size.X, 10)), CraftArt.ParchmentEdge with { A = 0.18f });
        DrawRect(new Rect2(r.Position + new Vector2(0, r.Size.Y - 12), new Vector2(r.Size.X, 12)), CraftArt.ParchmentEdge with { A = 0.22f });
        DrawCircle(r.Position + new Vector2(r.Size.X * 0.78f, r.Size.Y * 0.32f), 34, CraftArt.ParchmentEdge with { A = 0.07f });
        DrawCircle(r.Position + new Vector2(r.Size.X * 0.2f, r.Size.Y * 0.7f), 22, CraftArt.ParchmentEdge with { A = 0.06f });
        DrawPolyline([.. sheet, sheet[0]], CraftArt.ParchmentEdge, 1.5f, true);
        // the pin that holds it to the bench
        var pin = new Vector2(Size.X / 2, 9);
        DrawCircle(pin + new Vector2(1, 2), 5.5f, new Color(0, 0, 0, 0.35f));
        DrawCircle(pin, 5.5f, new Color("6b4a1c"));
        DrawCircle(pin - new Vector2(1.5f, 1.5f), 2.2f, Palette.AccentBright);
        if (_seal != Seal.None) DrawSeal(new Vector2(Size.X - 34, Size.Y - 22));
    }

    void DrawSeal(Vector2 c)
    {
        bool ok = _seal == Seal.Ready;
        var wax = ok ? CraftArt.WaxGold : CraftArt.WaxRed;
        float r = 26 * _press;
        DrawSetTransform(c, -0.22f, Vector2.One);
        var blob = new Vector2[28];
        for (int i = 0; i < blob.Length; i++)
        {
            float a = i / (float)blob.Length * MathF.Tau;
            float k = 1 + (_jitter[(i * 3) % _jitter.Length] - 0.5f) * 0.16f;
            blob[i] = new Vector2(MathF.Cos(a), MathF.Sin(a)) * r * k;
        }
        DrawColoredPolygon(blob.Select(p => p + new Vector2(2, 3)).ToArray(), new Color(0, 0, 0, 0.3f));
        DrawColoredPolygon(blob, wax);
        DrawArc(Vector2.Zero, r * 0.74f, 0, MathF.Tau, 32, wax.Darkened(0.35f), 2f, true);
        DrawArc(new Vector2(-r * 0.15f, -r * 0.2f), r * 0.55f, 3.6f, 5.0f, 12, wax.Lightened(0.35f) with { A = 0.6f }, 2f, true);
        string glyph = UiLanguage.T(ok ? "Seal: ready" : "Seal: missing");
        var font = Fonts.DisplayBold;
        int size = (int)(22 * _press);
        var w = font.GetStringSize(glyph, HorizontalAlignment.Left, -1, size);
        DrawString(font, new Vector2(-w.X / 2, size * 0.36f), glyph, HorizontalAlignment.Left, -1, size, ok ? new Color("3b2508") : new Color("f3c9b8"));
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}
