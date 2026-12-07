using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// Narration (the <c>narrate</c> notify {text, style, from}; request 488): story text from the dungeon master or a
/// module script, shown across the upper middle of the screen as a storyteller's caption between two thin rules,
/// apart from the chat (which keeps the same text as its record). One passage at a time; the next waits its turn.
/// Style 0 is plain narration, 1 a scene title, 2 a whisper meant for this player alone. A click puts the passage away.
/// </summary>
public partial class NarrationBanner : Control
{
    public required ClientSession Session;

    /// <summary>How many passages may wait; a flood beyond that drops the oldest (the chat still has them).</summary>
    public const int MaxWaiting = 6;

    readonly Queue<(string Text, int Style, string From)> _waiting = new();
    PanelContainer _band = null!;
    Label _text = null!, _note = null!;
    Divider _above = null!, _below = null!;
    double _left;
    bool _leaving;
    Tween? _tween;

    /// <summary>The passage on screen, for captures and tests of the layout.</summary>
    public string Showing => _band.Visible ? _text.Text : "";

    public override void _Ready()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        Name = "NarrationBanner";
        // A column in the upper middle: wide enough for a sentence, narrow enough to read at a glance.
        AnchorLeft = 0.27f; AnchorRight = 0.73f; AnchorTop = AnchorBottom = 0.19f;
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = GameTheme.Theme;
        _band = new PanelContainer { AnchorRight = 1, Visible = false, MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand };
        _band.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(Palette.Bg0, 0.78f), ContentMarginLeft = 28, ContentMarginRight = 28, ContentMarginTop = 0, ContentMarginBottom = 0,
            ShadowColor = new Color(0, 0, 0, 0.35f), ShadowSize = 18,
        });
        _band.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Leave(); };
        AddChild(_band);
        var column = Ui.VBox(Palette.Space3);
        column.MouseFilter = MouseFilterEnum.Ignore;
        _band.AddChild(column);
        _above = new Divider { Color = Palette.Accent, Fade = Divider.FadeMode.Both, CustomMinimumSize = new Vector2(0, 1) };
        column.AddChild(_above);
        _text = Ui.Text("", Ui.TextStyle.Reading);
        _text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _text.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_text);
        _note = Ui.Text("", Ui.TextStyle.Caption, Palette.TextMuted);
        _note.HorizontalAlignment = HorizontalAlignment.Center;
        _note.Visible = false;
        column.AddChild(_note);
        _below = new Divider { Color = Palette.Accent, Fade = Divider.FadeMode.Both, CustomMinimumSize = new Vector2(0, 1) };
        column.AddChild(_below);
        Session.NotifyReceived += OnNotify;
    }

    public override void _ExitTree() => Session.NotifyReceived -= OnNotify;

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind != "narrate") return;
        using var doc = JsonDocument.Parse(m.Json);
        var d = doc.RootElement;
        string text = d.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "";
        if (text.Trim().Length == 0) return;
        int style = d.TryGetProperty("style", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetInt32() : 0;
        string from = d.TryGetProperty("from", out var f) ? f.GetString() ?? "" : "";
        _waiting.Enqueue((text.Trim(), style, from));
        while (_waiting.Count > MaxWaiting) _waiting.Dequeue();
        if (!_band.Visible) Next();
    }

    void Next()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        if (_waiting.Count == 0) { _band.Visible = false; return; }
        var (text, style, from) = _waiting.Dequeue();
        bool title = style == 1, whisper = style == 2;
        Ui.Style(_text, title ? Ui.TextStyle.Display : whisper ? Ui.TextStyle.ReadingItalic : Ui.TextStyle.Reading, whisper ? Palette.ChatDm : title ? Palette.AccentBright : Palette.Text);
        _text.Text = text;
        // Who speaks is said only when it tells the player something: a whisper is theirs alone, and a script may narrate under another name.
        string name = from is "" or "城主" ? "" : from;
        _note.Text = whisper ? UiLanguage.T("Only you hear this") : name;
        _note.Visible = _note.Text.Length > 0;
        _above.Color = _below.Color = whisper ? Palette.ChatDm : Palette.Accent;
        _band.Size = new Vector2(Size.X, 0);
        _band.Visible = true;
        _leaving = false;
        // Long enough to read at an unhurried pace; shorter when more is waiting.
        _left = Math.Clamp(2.5 + text.Length * 0.12, 4, 16) * (_waiting.Count > 0 ? 0.7 : 1);
        _tween?.Kill();
        _band.Modulate = Colors.Transparent;
        _tween = CreateTween();
        _tween.TweenProperty(_band, "modulate", Colors.White, 0.3);
    }

    void Leave()
    {
        if (_leaving || !_band.Visible) return;
        _leaving = true;
        _tween?.Kill();
        _tween = CreateTween();
        _tween.TweenProperty(_band, "modulate", Colors.Transparent, 0.45);
        _tween.TweenCallback(Callable.From(Next));
    }

    public override void _Process(double delta)
    {
        if (_band.Visible && !_leaving && (_left -= delta) <= 0) Leave();
    }
}
