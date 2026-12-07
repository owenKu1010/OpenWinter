using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// Request 771: while a gaze attack is on the character (notify <c>gaze-state</c> {gazers, mode}), three buttons above the
/// quickbar say how the eyes are held (look, avert, shut); pressing one sends <c>gaze-guard</c> {mode}.
/// </summary>
public partial class GazeBar : HBoxContainer
{
    public required ClientSession Session;

    static readonly string[] Modes = ["Look", "Avert eyes", "Shut eyes"];
    readonly Button[] _buttons = new Button[3];

    public override void _Ready()
    {
        Visible = false;
        AddThemeConstantOverride("separation", Palette.Space2);
        AddChild(Ui.Text(UiLanguage.T("Gaze"), Ui.TextStyle.Body, Palette.Danger));
        for (int i = 0; i < Modes.Length; i++)
        {
            int mode = i;
            _buttons[i] = Ui.Button(Modes[i], () => Session.Request("gaze-guard", new { mode }));
            AddChild(_buttons[i]);
        }
        Session.NotifyReceived += OnNotify;
        TreeExiting += () => Session.NotifyReceived -= OnNotify;
    }

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind != "gaze-state" || m.Subject != Session.ControlledId) return;
        using var doc = JsonDocument.Parse(m.Json);
        var d = doc.RootElement;
        int gazers = d.TryGetProperty("gazers", out var g) && g.TryGetInt32(out int n) ? n : 0;
        int mode = d.TryGetProperty("mode", out var v) && v.TryGetInt32(out int held) ? held : 0;
        // eyes held shut or averted stay on show, so they can always be opened again
        Visible = gazers > 0 || mode > 0;
        for (int i = 0; i < _buttons.Length; i++) _buttons[i].Disabled = i == mode;
    }
}
