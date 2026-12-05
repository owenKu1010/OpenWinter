using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI.DM;

/// <summary>
/// The chat entry line under the chat log: Enter to type, Enter to send, Escape to leave.
/// A channel picker, or a prefix: /s shout, /w whisper, /p party, /dm DM channel, /t talk.
/// Players use the DM channel to reach Dungeon Masters; DMs see it from everyone.
/// Other /commands go to the server as typed.
/// Under the language rules (request 135) a language picker and a "lie" toggle sit beside the channel: the server's
/// <c>speech</c> notify (request 405: on, usual, languages [{row, name}], lie) says what this character can speak; until it
/// comes (or with the rules off) neither shows and lines go in the usual language.
/// </summary>
public partial class ChatInput : HBoxContainer
{
    public ClientSession Session = null!;
    LineEdit _line = null!;
    OptionButton _channel = null!;
    OptionButton _language = null!;
    Button _lie = null!;
    /// <summary>The picker's rows: a fork_language row each, -1 for "my usual".</summary>
    readonly List<int> _rows = new();

    /// <summary>True while the player is typing (movement and camera keys pause).</summary>
    public static bool Typing { get; set; }

    /// <summary>The chat line (this one or the classic talk line) took or lost focus, with the selected channel.</summary>
    public static event Action<bool, ChatChannel>? FocusChanged;
    public static void ReportFocus(bool focused, ChatChannel channel) => FocusChanged?.Invoke(focused, channel);

    static readonly (string Name, ChatChannel Channel)[] Channels =
    {
        ("Talk", ChatChannel.Talk), ("Shout", ChatChannel.Shout), ("Whisper", ChatChannel.Whisper), ("Party", ChatChannel.Party), ("DM", ChatChannel.Dm),
    };

    public override void _Ready()
    {
        AnchorTop = 1; AnchorBottom = 1;
        OffsetLeft = 16; OffsetRight = 424; OffsetTop = -50; OffsetBottom = -16;
        // 聊天输入行跟聊天栏一样是穿透界面。
        UiPointer.MarkPassThrough(this);
        AddThemeConstantOverride("separation", 4);
        _channel = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(92, 0) };
        foreach (var (name, _) in Channels) _channel.AddItem(name);
        AddChild(_channel);
        _language = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(84, 0), Visible = false, TooltipText = "The language you speak in" };
        AddChild(_language);
        _lie = new Button { Text = "Lie", ToggleMode = true, FocusMode = FocusModeEnum.None, Visible = false, TooltipText = "Say the next line as a lie: a Bluff check against those who hear it" };
        AddChild(_lie);
        Session.NotifyReceived += OnNotify;
        _line = new LineEdit { PlaceholderText = "Press Enter to chat", TooltipText = "Channels: /s shout · /w whisper · /p party · /dm Dungeon Master", SizeFlagsHorizontal = SizeFlags.ExpandFill, MaxLength = 1000 };
        _line.TextSubmitted += Submit;
        _line.FocusEntered += () => { Typing = true; ReportFocus(true, Channels[Math.Max(0, _channel.Selected)].Channel); };
        _line.FocusExited += () => { Typing = false; ReportFocus(false, Channels[Math.Max(0, _channel.Selected)].Channel); };
        AddChild(_line);
    }

    public override void _ExitTree() => Session.NotifyReceived -= OnNotify;

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind != "speech" || m.Subject != Session.ControlledId) return;
        using var doc = JsonDocument.Parse(m.Json);
        var d = doc.RootElement;
        bool on = d.TryGetProperty("on", out var o) && o.ValueKind == JsonValueKind.True;
        int usual = d.TryGetProperty("usual", out var u) && u.TryGetInt32(out int row) ? row : -1;
        int was = _language.Selected >= 0 && _language.Selected < _rows.Count ? _rows[_language.Selected] : -1;
        _rows.Clear();
        _language.Clear();
        if (on && d.TryGetProperty("languages", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var l in list.EnumerateArray())
            {
                if (!l.TryGetProperty("row", out var r) || !r.TryGetInt32(out int n)) continue;
                string name = l.TryGetProperty("name", out var nm) && nm.ValueKind == JsonValueKind.String ? nm.GetString() ?? "" : "";
                _rows.Add(n);
                _language.AddItem(name.Length > 0 ? name : n.ToString());
            }
        // One language only is no choice at all.
        _language.Visible = _rows.Count > 1;
        int keep = _rows.IndexOf(was >= 0 ? was : usual);
        if (keep < 0) keep = _rows.IndexOf(usual);
        if (_rows.Count > 0) _language.Select(Math.Max(0, keep));
        _lie.Visible = on && d.TryGetProperty("lie", out var lie) && lie.ValueKind == JsonValueKind.True;
        if (!_lie.Visible) _lie.ButtonPressed = false;
    }

    /// <summary>The chosen language as the chat message carries it: a row plus one, 0 for the usual.</summary>
    byte LanguageByte => _language.Visible && _language.Selected >= 0 && _language.Selected < _rows.Count ? (byte)Math.Clamp(_rows[_language.Selected] + 1, 0, 255) : (byte)0;

    /// <summary>Selects a channel (the DM toolbar defaults DMs to the DM channel).</summary>
    public void SetChannel(ChatChannel channel)
    {
        int i = Array.FindIndex(Channels, c => c.Channel == channel);
        if (i >= 0) _channel.Select(i);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!_line.HasFocus() && Preferences.InputBindings.Pressed(e, Preferences.ActionCatalog.Chat))
        {
            _line.GrabFocus();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Input(InputEvent e)
    {
        if (_line.HasFocus() && e is InputEventKey { Pressed: true, PhysicalKeycode: Key.Escape })
        {
            _line.Text = "";
            _line.ReleaseFocus();
            GetViewport().SetInputAsHandled();
        }
    }

    void Submit(string text)
    {
        _line.Text = "";
        _line.ReleaseFocus();
        Send(text);
    }

    /// <summary>Sends a line on the selected channel, honouring a channel prefix.</summary>
    public void Send(string text)
    {
        var (channel, line) = Parse(text, Channels[Math.Max(0, _channel.Selected)].Channel);
        if (line.Length == 0) return;
        // Commands go as they are; a lie is said once, then the toggle goes off.
        bool command = line.StartsWith('/');
        bool lie = !command && _lie.Visible && _lie.ButtonPressed;
        Session.Send(new ChatSendMessage { Channel = channel, Text = line, Language = command ? (byte)0 : LanguageByte, Lie = lie }.Write());
        if (lie) _lie.ButtonPressed = false;
    }

    /// <summary>A typed line's channel (a prefix, else <paramref name="channel"/>) and the text that goes out.</summary>
    public static (ChatChannel Channel, string Text) Parse(string text, ChatChannel channel)
    {
        text = text.Trim();
        foreach (var (prefix, ch) in new[] { ("/dm ", ChatChannel.Dm), ("/s ", ChatChannel.Shout), ("/w ", ChatChannel.Whisper), ("/p ", ChatChannel.Party), ("/tk ", ChatChannel.Talk), ("/t ", ChatChannel.Talk) })
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return (ch, text[prefix.Length..].Trim());
        return (channel, text);
    }
}
