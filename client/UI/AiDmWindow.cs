using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// The player's side of the AI Dungeon Master: whether it is there, the request waiting for a yes or no (the one
/// thing drawn as an object: a slip of parchment handed across the table), what it did lately with a way to take
/// each back, what was agreed before play and the last recap, a pause for the host, and a line to speak to it.
/// Asks <c>aidm-panel</c> {action?, id?} and reads the notify of the same name (AiDmSystem.PanelState); what is said
/// in the line goes over the DM chat channel. Opened from the HUD menu.
/// </summary>
public partial class AiDmWindow : UiTheme.Window
{
    public static AiDmWindow? Instance { get; private set; }

    ClientSession _session = null!;
    VBoxContainer _list = null!;
    Label _status = null!, _usage = null!;
    ColorRect _dot = null!;
    Button _pause = null!;
    LineEdit _say = null!;
    Button _send = null!;
    double _since, _age;
    string _shown = "";
    bool _paused;

    /// <summary>What each of the DM's tools is called in the list. Bookkeeping the player has no use for is left out.</summary>
    static readonly Dictionary<string, string> Labels = new()
    {
        ["narrate"] = "Described the scene", ["whisper_player"] = "Told you something in private",
        ["npc_say"] = "Spoke as an NPC", ["npc_emote"] = "Had an NPC gesture", ["npc_move_to"] = "Sent an NPC somewhere",
        ["npc_follow"] = "Had an NPC follow someone", ["npc_attack"] = "Had an NPC attack", ["npc_stop"] = "Stopped an NPC",
        ["ask_check"] = "Called for a check", ["ask_oracle"] = "Let the dice decide", ["quest_update"] = "Wrote in your journal",
        ["spawn_encounter"] = "Set an encounter", ["give_xp"] = "Awarded experience", ["give_gold"] = "Gave gold",
        ["remember"] = "Took a note", ["set_clock"] = "Set something in motion", ["write_summary"] = "Wrote up what happened",
        ["set_agreement"] = "Recorded what you asked for", ["companion_say"] = "Spoke as a companion", ["set_persona"] = "Noted who a companion is",
        ["give_ruling"] = "Ruled on your request",
    };
    static readonly HashSet<string> Hidden = ["open_capability", "list_creatures"];

    public static AiDmWindow Create(ClientSession session)
    {
        var w = Create<AiDmWindow>(UiLanguage.T("AI Dungeon Master"), new Vector2(440, 600), "eye");
        w._session = session;
        w.MinSize = new Vector2(380, 360);
        w.MaxSize = new Vector2(900, 1300);
        w.AddResizeHandle();

        // Fixed top: is it there, and the host's pause.
        var top = Ui.HBox(Palette.Space2);
        w._dot = new ColorRect { CustomMinimumSize = new Vector2(10, 10), SizeFlagsVertical = SizeFlags.ShrinkCenter, Color = Palette.TextMuted, MouseFilter = MouseFilterEnum.Ignore };
        top.AddChild(w._dot);
        w._status = Ui.Text("", Ui.TextStyle.Strong);
        w._status.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        top.AddChild(w._status);
        w._pause = Ui.Ghost(UiLanguage.T("Pause the DM"), () => w.Act(w._paused ? "resume" : "pause"));
        w._pause.Name = "AiDmPause";
        w._pause.Visible = false;
        top.AddChild(w._pause);
        w.Body.AddChild(top);
        w._usage = Ui.Text("", Ui.TextStyle.Caption, Palette.TextMuted);
        w._usage.ClipText = true;
        w.Body.AddChild(w._usage);

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._list = Ui.VBox(Palette.Space2);
        w._list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        // Room on the right for the scroll bar, which otherwise lies over the end of each row.
        var listPad = Ui.Pad(w._list, 0, 0, 12, 0);
        listPad.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(listPad);
        w.Body.AddChild(scroll);

        // Fixed bottom: a word to the DM.
        var bottom = Ui.HBox(Palette.Space2);
        w._say = new LineEdit { Name = "AiDmSay", PlaceholderText = UiLanguage.T("Say something to the DM…"), SizeFlagsHorizontal = SizeFlags.ExpandFill, MaxLength = 400 };
        w._say.TextSubmitted += _ => w.Send();
        bottom.AddChild(w._say);
        w._send = Ui.Primary(UiLanguage.T("Say"), w.Send);
        bottom.AddChild(w._send);
        w.Body.AddChild(bottom);

        w.Visible = false;
        session.NotifyReceived += w.OnNotify;
        w.TreeExiting += () => { session.NotifyReceived -= w.OnNotify; if (Instance == w) Instance = null; };
        Instance = w;
        return w;
    }

    public static void Toggle(Node host, ClientSession session)
    {
        if (Instance == null || !IsInstanceValid(Instance)) host.AddChild(Create(session));
        if (Instance!.Visible) { Instance.Close(); return; }
        Instance.Open();
    }

    public void Open()
    {
        if (Position == Vector2.Zero) Position = ((GetViewportRect().Size - Size) / 2).Floor();
        Visible = true;
        MoveToFront();
        Ask();
    }

    void Ask() { _since = 0; _session.Request("aidm-panel", new { }); }
    void Act(string action, int id = 0) { _since = 0; _session.Request("aidm-panel", new { action, id }); }

    void Send()
    {
        string text = _say.Text.Trim();
        if (text.Length == 0) return;
        _session.Send(new ChatSendMessage { Channel = ChatChannel.Dm, Text = text }.Write());
        _say.Text = "";
        Ask();
    }

    public override void _Process(double delta)
    {
        // The DM acts on its own time: look again every two seconds while the panel is open.
        _age += delta;
        if (Visible && (_since += delta) >= 2) Ask();
    }

    void OnNotify(NotifyMessage m)
    {
        // Nothing new: the list stays as it is (a rebuild would take a button from under the pointer), but "how long ago" is brought up to date now and then.
        if (m.Kind != "aidm-panel" || m.Json == _shown && _list.GetChildCount() > 0 && _age < 30) return;
        _age = 0;
        using var doc = JsonDocument.Parse(m.Json);
        Show(doc.RootElement);
        _shown = m.Json;
    }

    static string S(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static bool B(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    static long N(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : 0;

    void Show(JsonElement d)
    {
        bool on = B(d, "on"), busy = B(d, "busy");
        _paused = B(d, "paused");
        string problem = S(d, "problem");
        (_status.Text, _dot.Color) = !on ? (UiLanguage.T("The DM is not at the table"), Palette.TextMuted)
            : _paused ? (UiLanguage.T("The DM is paused"), Palette.Warning)
            : busy ? (UiLanguage.T("The DM is thinking…"), Palette.AccentBright)
            : (UiLanguage.T("The DM is at the table"), Palette.ChatDm);
        _pause.Visible = on && B(d, "canPause");
        _pause.Text = UiLanguage.T(_paused ? "Resume the DM" : "Pause the DM");
        _say.Editable = on && !_paused;
        _send.Disabled = !on || _paused;
        long tokens = N(d, "tokens"), budget = N(d, "budget");
        _usage.Text = !on ? "" : problem switch
        {
            "budget" => UiLanguage.T("Today's allowance is used up. The DM is back tomorrow."),
            "rate" => UiLanguage.T("Too many calls this minute. Give it a moment."),
            "error" => UiLanguage.T("The last call did not get through. Check the model settings under Options."),
            _ => budget > 0 ? UiLanguage.F("{0} · used today {1} of {2}", S(d, "model"), tokens.ToString("N0"), budget.ToString("N0")) : UiLanguage.F("{0} · used today {1}", S(d, "model"), tokens.ToString("N0")),
        };
        _usage.Modulate = problem.Length > 0 ? Palette.Warning : Colors.White;

        foreach (var c in _list.GetChildren()) { _list.RemoveChild(c); c.QueueFree(); }
        if (!on)
        {
            string why = S(d, "startProblem");
            if (why.Length > 0)
            {
                // Switched on, but it could not start: say what the machine said, and where to put it right.
                _list.AddChild(Wrapped(UiLanguage.F("The AI Dungeon Master could not start: {0}", why), Ui.TextStyle.Body, Palette.Warning));
                _list.AddChild(Wrapped(UiLanguage.T("Check the provider, the model name and the key under Options, Gameplay, AI Dungeon Master."), Ui.TextStyle.Small, Palette.TextSecondary));
            }
            else if (!B(d, "canPause"))
                _list.AddChild(Wrapped(UiLanguage.T("You are not hosting this game, so the AI Dungeon Master is the host's to switch on."), Ui.TextStyle.Body, Palette.TextSecondary));
            else
                _list.AddChild(Wrapped(UiLanguage.T("The AI Dungeon Master is switched off. The host turns it on under Options, Gameplay, AI Dungeon Master, and chooses the model there."), Ui.TextStyle.Body, Palette.TextSecondary));
            return;
        }

        if (d.TryGetProperty("consent", out var consent) && consent.ValueKind == JsonValueKind.Object) _list.AddChild(Slip(consent));

        _list.AddChild(Ui.Section(UiLanguage.T("What the DM did")));
        int shown = 0;
        if (d.TryGetProperty("history", out var history) && history.ValueKind == JsonValueKind.Array)
            foreach (var h in history.EnumerateArray())
            {
                string tool = S(h, "tool");
                if (Hidden.Contains(tool)) continue;
                shown++;
                var row = Ui.HBox(Palette.Space2);
                bool undone = B(h, "undone");
                var name = Ui.Text(Labels.TryGetValue(tool, out var label) ? UiLanguage.T(label) : tool, Ui.TextStyle.Body, undone ? Palette.TextMuted : null);
                name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                name.ClipText = true;
                row.AddChild(name);
                row.AddChild(Ui.Text(undone ? UiLanguage.T("taken back") : Ago(Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeSeconds() - N(h, "at"))), Ui.TextStyle.Caption, Palette.TextMuted));
                if (B(h, "canUndo") && !undone)
                {
                    int id = (int)N(h, "id");
                    var undo = Ui.Ghost(UiLanguage.T("Take back"), () => Act("undo", id));
                    undo.Name = $"AiDmUndo{id}";
                    row.AddChild(undo);
                }
                _list.AddChild(row);
            }
        if (shown == 0) _list.AddChild(Wrapped(UiLanguage.T("Nothing yet. Say something to the DM below, or just play: it speaks up when there is something to say."), Ui.TextStyle.Small, Palette.TextMuted));

        _list.AddChild(Ui.Section(UiLanguage.T("What you asked for")));
        bool any = false;
        if (d.TryGetProperty("pact", out var pact) && pact.ValueKind == JsonValueKind.Object)
        {
            any |= Fact("Kind of game", S(pact, "style"));
            any |= Fact("Tone", S(pact, "tone"));
            string difficulty = S(pact, "difficulty");
            if (any || difficulty != "normal") any |= Fact("Difficulty", UiLanguage.T(difficulty switch { "easy" => "Easy", "hard" => "Hard", _ => "Normal" }));
            any |= Fact("Your character", S(pact, "background"));
            if (pact.TryGetProperty("avoid", out var avoid) && avoid.ValueKind == JsonValueKind.Array && avoid.GetArrayLength() > 0)
                any |= Fact("Kept out", string.Join("、", avoid.EnumerateArray().Select(a => a.GetString() ?? "")), Palette.Danger);
        }
        if (!any) _list.AddChild(Wrapped(UiLanguage.T("Nothing recorded. Tell the DM what kind of adventure you want and what you would rather not meet; you can change it at any time."), Ui.TextStyle.Small, Palette.TextMuted));

        string recap = S(d, "recap");
        if (recap.Length > 0)
        {
            _list.AddChild(Ui.Section(UiLanguage.T("The story so far")));
            _list.AddChild(Wrapped(recap, Ui.TextStyle.Reading, null));
        }
    }

    static string Ago(long seconds) => seconds < 60 ? UiLanguage.T("just now")
        : seconds < 3600 ? UiLanguage.F("{0} min ago", seconds / 60) : UiLanguage.F("{0} h ago", seconds / 3600);

    static Label Wrapped(string text, Ui.TextStyle style, Color? color)
    {
        var l = Ui.Text(text, style, color);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return l;
    }

    bool Fact(string label, string text, Color? color = null)
    {
        if (text.Length == 0) return false;
        var row = Ui.HBox(Palette.Space2);
        var l = Ui.Text(UiLanguage.T(label), Ui.TextStyle.Caption, color ?? Palette.TextMuted);
        l.CustomMinimumSize = new Vector2(84, 0);
        l.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        row.AddChild(l);
        row.AddChild(Wrapped(text, Ui.TextStyle.Body, null));
        _list.AddChild(row);
        return true;
    }

    /// <summary>The request that waits for the player: the DM's own words on a slip, and the two answers.</summary>
    Control Slip(JsonElement consent)
    {
        var slip = new ParchmentSlip { Name = "AiDmConsent", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        string text = S(consent, "text");
        slip.Ready += () =>
        {
            // No seal on this slip: the room the kit leaves for one under the words is not needed.
            slip.AddThemeStyleboxOverride("panel", new StyleBoxEmpty { ContentMarginLeft = 20, ContentMarginRight = 20, ContentMarginTop = 24, ContentMarginBottom = 18 });
            slip.Body.AddChild(CraftArt.InkText(UiLanguage.T("The DM asks before going on"), CraftArt.InkMuted, 13, style: Ui.TextStyle.Heading));
            slip.Body.AddChild(CraftArt.InkText(text, CraftArt.Ink, 16));
            var answers = Ui.HBox(Palette.Space2);
            var yes = Ui.Primary(UiLanguage.T("Agree"), () => Act("yes"));
            yes.Name = "AiDmYes";
            answers.AddChild(yes);
            var no = Ui.Button(UiLanguage.T("Refuse"), () => Act("no"));
            no.Name = "AiDmNo";
            answers.AddChild(no);
            answers.AddChild(Ui.Spacer());
            slip.Body.AddChild(answers);
            slip.Body.AddChild(CraftArt.InkText(UiLanguage.T("Unanswered, it lapses in a few minutes and is not done."), CraftArt.InkMuted, 12));
        };
        return slip;
    }
}
