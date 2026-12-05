using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// Fate's Proof (命运之证, Luckstealer 10, request 100 under OW_FATE_WHEN 3): a blow about to land on the player is held for a
/// few seconds while the server asks (<c>fate-ask</c> {attacker, name, amount, seconds}) whether to make the attacker roll
/// again. This card asks: who strikes, for how much, and an eye of fate ringed by the time left; "Reroll" answers use,
/// "Let it land" or the time running out answers no (<c>fate-answer</c> {use}). A save cannot wait to be asked, so the card
/// also holds the standing answer for saves (<c>fate-save</c> {use}, kept in GameplaySettings.FateSaveUse and sent on each
/// area). Same under both interfaces.
/// </summary>
public partial class FatePrompt : PanelContainer
{
    const float Wide = 460;
    static readonly Color Gold = new("e3c26a"), Deep = new("120e1cf2"), Violet = new("8f7ad8");

    readonly ClientSession _session;
    readonly string _name;
    readonly int _amount;
    readonly float _seconds;
    float _left;
    bool _answered;
    FateEye _eye = null!;
    Label _time = null!;

    FatePrompt(ClientSession session, string name, int amount, float seconds)
    {
        _session = session; _name = name; _amount = amount; _seconds = _left = Math.Max(1, seconds);
    }

    public static void Watch(ClientSession session, Node over)
    {
        session.NotifyReceived += m =>
        {
            if (m.Kind != "fate-ask" || m.Subject != session.ControlledId) return;
            using var doc = JsonDocument.Parse(m.Json);
            var d = doc.RootElement;
            string name = d.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? NwnText.Strip(n.GetString() ?? "") : "";
            int amount = d.TryGetProperty("amount", out var a) && a.TryGetInt32(out int v) ? v : 0;
            float seconds = d.TryGetProperty("seconds", out var s) && s.TryGetSingle(out float f) ? f : 6;
            Show(session, over, name, amount, seconds);
        };
        // The standing answer for saves lives on the character on the server; the player's choice here is sent again on
        // each area, so a character made elsewhere follows it too.
        session.AreaLoaded += () => session.Request("fate-save", new { use = Settings.Current.Gameplay.FateSaveUse });
    }

    /// <summary>Shows the card now (also --verify-fate).</summary>
    public static void Show(ClientSession session, Node over, string name, int amount, float seconds)
    {
        over.GetNodeOrNull("FatePrompt")?.Free();
        over.AddChild(new FatePrompt(session, name, amount, seconds) { Name = "FatePrompt" });
    }

    public override void _Ready()
    {
        Theme = GameTheme.Theme;
        ZIndex = 95;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(Wide, 0);
        var frame = Styles.Box(Deep, 6, Gold with { A = 0.7f }, 1, 18, 14);
        frame.BorderWidthTop = 3;
        AddThemeStyleboxOverride("panel", frame);
        AnchorLeft = AnchorRight = 0.5f;
        OffsetLeft = -Wide / 2; OffsetRight = Wide / 2; OffsetTop = 150;

        var row = Ui.HBox(16);
        AddChild(row);
        _eye = new FateEye { CustomMinimumSize = new Vector2(92, 92), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        row.AddChild(_eye);
        var column = Ui.VBox(8);
        column.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(column);

        var caption = Ui.Text("A vision of your fate", Ui.TextStyle.Caption, Violet.Lightened(0.25f), 12);
        column.AddChild(caption);
        var title = Ui.Text("Fate's Proof", Ui.TextStyle.Heading, Gold, 24);
        title.AddThemeFontOverride("font", Fonts.DisplayBold);
        column.AddChild(title);
        string who = _name.Length > 0 ? _name : UiLanguage.T("Your foe");
        var body = Ui.Text(_amount > 0 ? UiLanguage.F("{0}'s blow is about to deal {1} damage to you.", who, _amount)
            : UiLanguage.F("{0}'s blow is about to land on you.", who), Ui.TextStyle.Body, Palette.Text, 15);
        body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.CustomMinimumSize = new Vector2(Wide - 160, 0);
        column.AddChild(body);
        var ask = Ui.Text("Make them roll the attack again? The new roll stands, even if worse.", Ui.TextStyle.Caption, Palette.TextSecondary, 13);
        ask.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        ask.CustomMinimumSize = new Vector2(Wide - 160, 0);
        column.AddChild(ask);

        var buttons = Ui.HBox(8);
        var use = Ui.Button("Reroll it", () => Answer(true));
        use.Name = "Reroll";
        use.CustomMinimumSize = new Vector2(120, 38);
        use.AddThemeStyleboxOverride("normal", Styles.Box(Gold with { A = 0.28f }, 3, Gold, 1, 14, 6));
        use.AddThemeStyleboxOverride("hover", Styles.Box(Gold with { A = 0.48f }, 3, Gold.Lightened(0.3f), 1, 14, 6));
        use.AddThemeColorOverride("font_color", Gold.Lightened(0.35f));
        use.AddThemeFontSizeOverride("font_size", 16);
        buttons.AddChild(use);
        buttons.AddChild(Ui.Ghost("Let it land", () => Answer(false)));
        buttons.AddChild(Ui.Spacer());
        _time = Ui.Text("", Ui.TextStyle.Caption, Violet.Lightened(0.3f), 13);
        _time.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        buttons.AddChild(_time);
        column.AddChild(buttons);

        var saves = new CheckBox
        {
            Text = UiLanguage.T("Use it on my failed saves too (they can't wait to ask)"), FocusMode = FocusModeEnum.None,
            ButtonPressed = Settings.Current.Gameplay.FateSaveUse, Disabled = Settings.Locked,
        };
        saves.AddThemeFontSizeOverride("font_size", 12);
        saves.Toggled += on =>
        {
            Settings.Update(s => s.Gameplay.FateSaveUse = on);
            _session.Request("fate-save", new { use = on });
        };
        column.AddChild(saves);

        Modulate = Modulate with { A = 0 };
        CreateTween().TweenProperty(this, "modulate:a", 1f, 0.15);
    }

    public override void _Process(double delta)
    {
        if (_answered) return;
        _left -= (float)delta;
        _eye.Left = Math.Clamp(_left / _seconds, 0, 1);
        _time.Text = UiLanguage.F("{0} s", Math.Max(0, (int)MathF.Ceiling(_left)));
        // The server counts the silence as no; the card goes with it.
        if (_left <= 0) { _answered = true; Leave(); }
    }

    void Answer(bool use)
    {
        if (_answered) return;
        _answered = true;
        _session.Request("fate-answer", new { use });
        _eye.Seen = use;
        Leave();
    }

    void Leave()
    {
        var tw = CreateTween();
        tw.TweenProperty(this, "modulate:a", 0f, 0.25).SetDelay(0.15);
        tw.TweenCallback(Callable.From(QueueFree));
    }

    /// <summary>An eye of fate: an open eye in a seven-pointed star, ringed by the time left, a gold arc draining away.</summary>
    sealed partial class FateEye : Control
    {
        float _left = 1;
        bool _seen;
        public float Left { get => _left; set { _left = value; QueueRedraw(); } }
        public bool Seen { get => _seen; set { _seen = value; QueueRedraw(); } }

        public FateEye() => MouseFilter = MouseFilterEnum.Ignore;

        public override void _Draw()
        {
            var c = Size / 2;
            float r = Math.Min(Size.X, Size.Y) / 2 - 3;
            DrawCircle(c, r, Violet with { A = 0.12f });
            DrawArc(c, r, 0, Mathf.Tau, 64, Violet with { A = 0.35f }, 2, true);
            // The time left: a gold arc from the top, going round as it drains.
            if (_left > 0) DrawArc(c, r, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * _left, 64, _left < 0.34f ? new Color("e0603c") : Gold, 4, true);
            // A seven-pointed star joined every third point.
            var pts = Enumerable.Range(0, 7).Select(i => c + new Vector2(Mathf.Cos(-Mathf.Pi / 2 + i * Mathf.Tau / 7), Mathf.Sin(-Mathf.Pi / 2 + i * Mathf.Tau / 7)) * r * 0.74f).ToArray();
            for (int i = 0; i < 7; i++) DrawLine(pts[i], pts[(i + 3) % 7], Violet with { A = 0.55f }, 1.2f, true);
            // The eye: two lids, an iris, a pupil (gold once the vision is taken).
            float w = r * 0.62f, h = r * 0.34f;
            var upper = new Vector2[17];
            var lower = new Vector2[17];
            for (int i = 0; i <= 16; i++)
            {
                float t = i / 16f, x = (t - 0.5f) * 2 * w, y = Mathf.Sin(t * Mathf.Pi) * h;
                upper[i] = c + new Vector2(x, -y);
                lower[i] = c + new Vector2(x, y);
            }
            DrawColoredPolygon([.. upper, .. lower.Reverse().Skip(1).SkipLast(1)], Deep with { A = 1 });
            DrawPolyline(upper, Gold, 2, true);
            DrawPolyline(lower, Gold, 2, true);
            DrawCircle(c, h * 0.78f, _seen ? Gold : Violet);
            DrawCircle(c, h * 0.34f, Deep with { A = 1 });
            DrawCircle(c + new Vector2(-h * 0.25f, -h * 0.25f), h * 0.14f, Colors.White with { A = 0.8f });
        }
    }
}
