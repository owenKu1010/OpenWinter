using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// PRC8 asks some things by listening to what the player says next (its chat hook, prc_chat_hook): Dimension Door's
/// distance, a crafted item's new name, a teleport mark's name. The server tells us when it starts and stops listening
/// (request 595: <c>chat-prompt</c> {script, done, seconds?}); this card asks the question with a box to answer in, the time
/// left, and quick answers where they fit. The answer goes as an ordinary chat line (what PRC8 hears); giving up sends
/// <c>chat-prompt-cancel</c>. A hook that listens for good (the command chest's xchst_chat) asks nothing, so it shows no card.
/// </summary>
public partial class ChatPrompt : PanelContainer
{
    const float Wide = 440;
    static readonly Color Gold = new("e3c26a"), Deep = new("100f18f2"), Sky = new("6ac6d6");

    /// <summary>What each listening script asks: title, question, the seconds it waits when the server does not say, quick answers.</summary>
    public sealed record Ask(string Title, string Question, float Seconds, string[] Quick, bool Number);

    public static readonly Dictionary<string, Ask> Asks = new()
    {
        ["prc_dimdoor_aux"] = new("Dimension Door", "How far, in metres, in the direction you face?", 10, ["5", "10", "20", "30"], true),
        ["prc_craft_listen"] = new("Name the item", "Type the item's new name.", 30, [], false),
        ["prc_telep_lname"] = new("Mark this place", "Type a name for this place, to teleport back to it later.", 30, [], false),
    };

    readonly ClientSession _session;
    readonly Ask _ask;
    readonly float _seconds;
    float _left;
    bool _done;
    LineEdit _input = null!;
    Label _time = null!;
    ProgressBar _bar = null!;

    ChatPrompt(ClientSession session, Ask ask, float seconds) { _session = session; _ask = ask; _seconds = _left = Math.Max(1, seconds); }

    public static void Watch(ClientSession session, Node over)
    {
        session.NotifyReceived += m =>
        {
            if (m.Kind != "chat-prompt" || m.Subject != session.ControlledId && m.Subject != 0) return;
            using var doc = JsonDocument.Parse(m.Json);
            var d = doc.RootElement;
            if (d.TryGetProperty("done", out var done) && done.ValueKind == JsonValueKind.True) { Hide(over); return; }
            string script = d.TryGetProperty("script", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() ?? "" : "";
            if (!Asks.TryGetValue(script, out var ask)) return;
            float seconds = d.TryGetProperty("seconds", out var t) && t.TryGetSingle(out float f) && f > 0 ? f : ask.Seconds;
            Show(session, over, ask, seconds);
        };
    }

    /// <summary>Shows the card now (also the verify capture).</summary>
    public static void Show(ClientSession session, Node over, Ask ask, float seconds)
    {
        over.GetNodeOrNull("ChatPrompt")?.Free();
        over.AddChild(new ChatPrompt(session, ask, seconds) { Name = "ChatPrompt" });
    }

    static void Hide(Node over)
    {
        if (over.GetNodeOrNull("ChatPrompt") is ChatPrompt p && !p._done) { p._done = true; p.Leave(); }
    }

    public override void _Ready()
    {
        Theme = GameTheme.Theme;
        ZIndex = 95;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(Wide, 0);
        var frame = Styles.Box(Deep, 6, Sky with { A = 0.7f }, 1, 18, 14);
        frame.BorderWidthTop = 3;
        AddThemeStyleboxOverride("panel", frame);
        AnchorLeft = AnchorRight = 0.5f;
        OffsetLeft = -Wide / 2; OffsetRight = Wide / 2; OffsetTop = 150;

        var column = Ui.VBox(8);
        AddChild(column);
        var head = Ui.HBox(8);
        var title = Ui.Text(_ask.Title, Ui.TextStyle.Heading, Gold, 22);
        title.AddThemeFontOverride("font", Fonts.DisplayBold);
        head.AddChild(title);
        head.AddChild(Ui.Spacer());
        _time = Ui.Text("", Ui.TextStyle.Caption, Sky.Lightened(0.3f), 14);
        _time.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(_time);
        column.AddChild(head);
        _bar = new ProgressBar { MinValue = 0, MaxValue = 1, Value = 1, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 4) };
        _bar.AddThemeStyleboxOverride("fill", Styles.Box(Sky, 2));
        _bar.AddThemeStyleboxOverride("background", Styles.Box(new Color(1, 1, 1, 0.08f), 2));
        column.AddChild(_bar);
        var q = Ui.Text(_ask.Question, Ui.TextStyle.Body, Palette.Text, 15);
        q.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        q.CustomMinimumSize = new Vector2(Wide - 40, 0);
        column.AddChild(q);

        if (_ask.Quick.Length > 0)
        {
            var quick = Ui.HBox(6);
            foreach (var a in _ask.Quick)
            {
                var b = Ui.Ghost(_ask.Number ? UiLanguage.F("{0} m", a) : a, () => Send(a));
                b.CustomMinimumSize = new Vector2(64, 32);
                quick.AddChild(b);
            }
            column.AddChild(quick);
        }

        var row = Ui.HBox(8);
        _input = new LineEdit { Name = "Answer", SizeFlagsHorizontal = SizeFlags.ExpandFill, PlaceholderText = UiLanguage.T(_ask.Number ? "Metres" : "Type here"), CustomMinimumSize = new Vector2(0, 36) };
        _input.TextSubmitted += t => Send(t);
        row.AddChild(_input);
        var ok = Ui.Button("OK", () => Send(_input.Text));
        ok.CustomMinimumSize = new Vector2(76, 36);
        row.AddChild(ok);
        row.AddChild(Ui.Ghost("Never mind", Cancel));
        column.AddChild(row);

        Modulate = Modulate with { A = 0 };
        CreateTween().TweenProperty(this, "modulate:a", 1f, 0.15);
        Callable.From(() => { if (IsInstanceValid(_input)) _input.GrabFocus(); }).CallDeferred();
    }

    public override void _Process(double delta)
    {
        if (_done) return;
        _left -= (float)delta;
        _bar.Value = Math.Clamp(_left / _seconds, 0, 1);
        _time.Text = UiLanguage.F("{0} s", Math.Max(0, (int)MathF.Ceiling(_left)));
        // PRC8 stops listening when its time is up; the card goes with it (the server's done may come a moment later).
        if (_left <= 0) { _done = true; Leave(); }
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is InputEventKey { Keycode: Key.Escape, Pressed: true } && !_done) { Cancel(); GetViewport().SetInputAsHandled(); }
    }

    void Send(string text)
    {
        text = text.Trim();
        if (_done || text.Length == 0) return;
        _done = true;
        _session.Send(new ChatSendMessage { Text = text }.Write());
        Leave();
    }

    void Cancel()
    {
        if (_done) return;
        _done = true;
        _session.Request("chat-prompt-cancel");
        Leave();
    }

    void Leave()
    {
        var tw = CreateTween();
        tw.TweenProperty(this, "modulate:a", 0f, 0.2);
        tw.TweenCallback(Callable.From(QueueFree));
    }
}
