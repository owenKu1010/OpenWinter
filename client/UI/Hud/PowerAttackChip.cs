using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// 猛力攻击挡位指示：显示「猛力攻击 -N/+M」，点一下关闭（挡位归零）。
/// 只在挡位 &gt; 0 时出现，位置在动作条 / 回合条上方。
/// </summary>
public partial class PowerAttackChip : Control
{
    public required ClientSession Session;

    /// <summary>"pa" = 猛力攻击，"ea" = 寓守于攻。</summary>
    public string Kind = "pa";

    int _step, _damage;
    bool _twoHanded;
    bool _down;

    public PowerAttackChip()
    {
        CustomMinimumSize = new Vector2(150, 22);
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        Visible = false;
        TooltipText = UiLanguage.T("Click to switch power attack off (the setting goes back to 0); /pa in the chat box adjusts it too");
    }

    public override void _Ready() => Session.NotifyReceived += OnNotify;

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind != "abilities" || m.Subject != Session.ControlledId) return;
        using var doc = JsonDocument.Parse(m.Json);
        if (!doc.RootElement.TryGetProperty("turn", out var t) || t.ValueKind != JsonValueKind.Object) return;
        if (Kind == "ea")
        {
            _step = I(t, "expertiseStep");
            _damage = _step;                                        // 寓守：+N AC
            _twoHanded = false;
            PowerAttackWindow.ExpertiseStep = _step;
            int eaMax = I(t, "expertiseMax");
            PowerAttackWindow.ExpertiseMax = eaMax > 0 ? eaMax : 5;
        }
        else
        {
            _step = I(t, "powerAttackStep");
            _damage = I(t, "powerAttackDamage");
            _twoHanded = t.TryGetProperty("powerAttackTwoHanded", out var th) && th.ValueKind == JsonValueKind.True;
            PowerAttackWindow.CurrentStep = _step;
            PowerAttackWindow.MaxStep = I(t, "powerAttackMax");
        }
        Visible = _step > 0;
        QueueRedraw();
    }

    static int I(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.TryGetInt32(out int n) ? n : 0;

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { ButtonIndex: MouseButton.Left } mb) return;
        if (mb.Pressed) { _down = true; return; }
        if (!_down) return;
        _down = false;
        // 左键：关闭（挡位归零）
        Session.Request(Kind == "ea" ? "expertise" : "power-attack", new { step = 0 });
    }

    public override void _Draw()
    {
        if (_step <= 0) return;
        var font = GetThemeDefaultFont();
        string text = Kind == "ea" ? UiLanguage.F("Combat expertise -{0} / +{1} AC", _step, _damage)
            : UiLanguage.F("Power attack -{0} / +{1}", _step, _damage) + (_twoHanded ? UiLanguage.T(" (two-handed)") : "");
        var size = font.GetStringSize(text, HorizontalAlignment.Left, -1, 13);
        float w = size.X + 18, h = 20;
        var box = new Rect2(new Vector2((Size.X - w) / 2, (Size.Y - h) / 2), new Vector2(w, h));
        DrawRect(box, new Color(0f, 0f, 0f, 0.62f));
        DrawRect(box, new Color(0.83f, 0.65f, 0.34f, 0.85f), filled: false, width: 1f);
        DrawString(font, new Vector2(box.Position.X + 9, box.Position.Y + h - 5), text,
            HorizontalAlignment.Left, -1, 13, new Color(0.95f, 0.88f, 0.72f));
    }
}
