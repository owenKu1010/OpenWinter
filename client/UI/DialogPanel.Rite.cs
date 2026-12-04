using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// PRC8's own conversations of the invoker, truenamer and shadowcaster (the server's "dialog-style" notify names the system
/// and the rite): shown as a rite card in the system's colours, centred, with the choices as a grid of numbered tablets,
/// in place of a conversation with oneself at the foot of the screen. The choices are PRC8's, sent back as replies.
/// </summary>
public partial class DialogPanel
{
    string _riteKind = "", _riteTitle = "";
    PanelContainer? _rite;
    Label _riteSystem = null!, _riteName = null!;
    RichTextLabel _riteText = null!;
    GridContainer _riteGrid = null!;
    ScrollContainer _riteScroll = null!;

    bool InRite => _riteKind.Length > 0;

    readonly record struct RiteTheme(Color Main, Color Deep, Color Ember);

    static RiteTheme RiteColours(string kind) => kind switch
    {
        "invocation" => new(new Color("c2457a"), new Color("1f0a16f4"), new Color("f2cf86")),
        "utterance" => new(new Color("d9b45a"), new Color("1d180cf4"), new Color("fff1c4")),
        "mystery" => new(new Color("8a8ce0"), new Color("111226f4"), new Color("c9cbff")),
        _ => new(Palette.Accent, new Color("15130ff4"), Palette.AccentBright),
    };

    void ListenForRites()
    {
        if (Session == null) return;
        Session.NotifyReceived += n =>
        {
            if (n.Kind != "dialog-style") return;
            using var doc = JsonDocument.Parse(n.Json);
            _riteKind = doc.RootElement.TryGetProperty("kind", out var k) ? k.GetString() ?? "" : "";
            _riteTitle = doc.RootElement.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
        };
    }

    void BuildRite()
    {
        _rite = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, Visible = false };
        // Hangs from a little above the middle and grows down with its choices.
        _rite.AnchorLeft = _rite.AnchorRight = 0.5f;
        _rite.AnchorTop = _rite.AnchorBottom = 0.16f;
        _rite.GrowHorizontal = GrowDirection.Both;
        _rite.GrowVertical = GrowDirection.End;
        AddChild(_rite);
        var box = Ui.VBox(8);
        box.MouseFilter = MouseFilterEnum.Ignore;
        _rite.AddChild(box);
        _riteSystem = Ui.Text("", Ui.TextStyle.Caption, Palette.TextSecondary, 12);
        _riteSystem.AddThemeFontOverride("font", Fonts.UiBold);
        box.AddChild(_riteSystem);
        _riteName = Ui.Text("", Ui.TextStyle.Heading, Palette.AccentBright, 22);
        _riteName.AddThemeFontOverride("font", Fonts.DisplayBold);
        box.AddChild(_riteName);
        box.AddChild(new Divider { Fade = Divider.FadeMode.End, CustomMinimumSize = new Vector2(0, 1), Name = "RiteRule" });
        _riteText = new RichTextLabel
        {
            BbcodeEnabled = true, FitContent = true, ScrollActive = false, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Pass, SelectionEnabled = false,
        };
        ReadingFonts(_riteText, 18);
        _riteText.AddThemeColorOverride("default_color", Palette.Text);
        box.AddChild(_riteText);
        _riteScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddChild(_riteScroll);
        _riteGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _riteGrid.AddThemeConstantOverride("h_separation", 8);
        _riteGrid.AddThemeConstantOverride("v_separation", 6);
        _riteScroll.AddChild(_riteGrid);
    }

    /// <summary>A step of a rite: the system and the rite's name, PRC8's line, and its choices as tablets.</summary>
    void ShowRite(DialogMessage m, bool opening)
    {
        if (_rite == null) BuildRite();
        var theme = RiteColours(_riteKind);
        _content.Visible = false;
        _rite!.Visible = true;
        _scrim.QueueRedraw();

        var frame = Styles.Box(theme.Deep, 2, theme.Main with { A = 0.5f }, 1, 22, 16, shadow: 24, shadowAlpha: 0.7f);
        frame.BorderWidthLeft = 5;
        frame.BorderColor = theme.Main with { A = 0.6f };
        _rite.AddThemeStyleboxOverride("panel", frame);
        _riteSystem.Text = UiLanguage.T(_riteKind switch
        {
            "invocation" => "Invocation rite", "utterance" => "Truename rite", "mystery" => "Shadow rite", _ => "Rite",
        });
        _riteSystem.AddThemeColorOverride("font_color", theme.Main);
        _riteName.Text = UiLanguage.T(_riteTitle);
        _riteName.AddThemeColorOverride("font_color", theme.Main.Lightened(0.25f));
        if (_rite.FindChild("RiteRule", true, false) is Divider rule) { rule.Color = theme.Main with { A = 0.55f }; rule.QueueRedraw(); }
        _riteText.Text = Markup(ChatPhrases.Dialog(m.Text, UiLanguage.T));

        foreach (var c in _riteGrid.GetChildren()) { _riteGrid.RemoveChild(c); c.QueueFree(); }
        foreach (var c in _replies.GetChildren()) { _replies.RemoveChild(c); c.QueueFree(); }
        _indexes.Clear();
        // Every choice at once (the server unpages PRC8's ten a page): a long list in three columns.
        _riteGrid.Columns = m.Replies.Count > 16 ? 3 : m.Replies.Count > 6 ? 2 : 1;
        int n = 1;
        foreach (var (index, text) in m.Replies)
        {
            int choice = index;
            _riteGrid.AddChild(Tablet(n, text, theme, () => Reply?.Invoke(choice)));
            _indexes.Add(choice);
            n++;
        }
        ShowForge(m, theme);
        Callable.From(FitRite).CallDeferred();
        GetTree().CreateTimer(0.05).Timeout += FitRite;   // again once the tablets have their wrapped height
        if (opening)
        {
            Modulate = Modulate with { A = 0 };
            var tw = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            tw.TweenProperty(this, "modulate:a", 1f, 0.2);
        }
        _speakerId = m.Speaker;
    }

    void FitRite()
    {
        if (_rite == null) return;
        float width = Math.Min(_forge is { Visible: true } ? 880 : 760, Size.X - 64);   // the forge lays more pieces in a row
        _rite.CustomMinimumSize = new Vector2(width, 0);
        _rite.OffsetLeft = -width / 2;
        _rite.OffsetRight = width / 2;
        _riteText.CustomMinimumSize = new Vector2(width - 50, 0);   // wrap at the card's width before measuring
        _riteScroll.CustomMinimumSize = new Vector2(0, Math.Min(_riteGrid.GetCombinedMinimumSize().Y, Math.Max(160, Size.Y * 0.55f)));
        _rite.OffsetTop = 0;
        _rite.OffsetBottom = 0;
        _rite.Size = Vector2.Zero;
        _rite.ResetSize();
    }

    void HideRite()
    {
        if (_rite != null) _rite.Visible = false;
        if (_forge != null) _forge.Visible = false;
        _content.Visible = true;
    }

    /// <summary>A choice: its number in the system's ember, the text; lit in the system's colour on hover.</summary>
    Control Tablet(int number, string raw, RiteTheme theme, Action chosen)
    {
        var (kind, _, text) = ParseReply(raw);
        if (kind == ReplyKind.Normal) text = ChatPhrases.Dialog(text, UiLanguage.T);
        else text = UiLanguage.T(text);
        var tablet = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var normal = Styles.Box(new Color(0, 0, 0, 0.35f), 2, theme.Main with { A = 0.3f }, 1, 10, 6);
        var hover = Styles.Box(theme.Main with { A = 0.2f }, 2, theme.Ember, 1, 10, 6);
        tablet.AddThemeStyleboxOverride("panel", normal);
        tablet.MouseEntered += () => tablet.AddThemeStyleboxOverride("panel", hover);
        tablet.MouseExited += () => tablet.AddThemeStyleboxOverride("panel", normal);
        var row = Ui.HBox(10);
        row.MouseFilter = MouseFilterEnum.Ignore;
        tablet.AddChild(row);
        if (number <= 9)
        {
            var num = Ui.Text(number.ToString(), Ui.TextStyle.Strong, theme.Ember, 13);
            num.AddThemeFontOverride("font", Fonts.DisplayBold);
            num.CustomMinimumSize = new Vector2(14, 0);
            num.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            row.AddChild(num);
        }
        var label = new RichTextLabel
        {
            BbcodeEnabled = true, FitContent = true, ScrollActive = false, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        ReadingFonts(label, 16);
        label.AddThemeColorOverride("default_color", kind == ReplyKind.Normal ? Palette.Text : Palette.TextSecondary);
        label.Text = Markup(text);
        row.AddChild(label);
        tablet.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) chosen(); };
        return tablet;
    }

    /// <summary>The scrim of a rite: the whole screen dimmed in the system's deep colour.</summary>
    bool DrawRiteScrim()
    {
        if (!InRite || _rite is not { Visible: true }) return false;
        var s = _scrim.Size;
        var deep = RiteColours(_riteKind).Deep with { A = 0.62f };
        _scrim.DrawRect(new Rect2(Vector2.Zero, s), deep);
        return true;
    }
}
