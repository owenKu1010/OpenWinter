using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// Request 780: the character's auras that may be held back (notify <c>aura-state</c> {auras:[{label, name, off}]}), a button
/// each above the quickbar; pressing one sends <c>aura-suppress</c> {label, off}.
/// </summary>
public partial class AuraBar : HBoxContainer
{
    public required ClientSession Session;

    public override void _Ready()
    {
        Visible = false;
        AddThemeConstantOverride("separation", Palette.Space2);
        Session.NotifyReceived += OnNotify;
        TreeExiting += () => Session.NotifyReceived -= OnNotify;
    }

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind != "aura-state" || m.Subject != Session.ControlledId) return;
        using var doc = JsonDocument.Parse(m.Json);
        foreach (var child in GetChildren()) { RemoveChild(child); child.QueueFree(); }
        if (doc.RootElement.TryGetProperty("auras", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var a in list.EnumerateArray())
            {
                string label = a.GetProperty("label").GetString() ?? "";
                string name = a.GetProperty("name").GetString() ?? label;
                bool off = a.GetProperty("off").ValueKind == JsonValueKind.True;
                AddChild(Ui.Button(UiLanguage.F(off ? "Release {0}" : "Suppress {0}", name), () => Session.Request("aura-suppress", new { label, off = !off })));
            }
        Visible = GetChildCount() > 0;
    }
}
