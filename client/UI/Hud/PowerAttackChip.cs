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
    bool _down, _has, _pnp;

    public PowerAttackChip()
    {
        CustomMinimumSize = new Vector2(150, 22);
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        Visible = false;
        TooltipText = UiLanguage.T("Click to set Power Attack; right-click to turn it off");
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
        _has = t.TryGetProperty(Kind == "ea" ? "hasExpertise" : "hasPowerAttack", out var h) && h.ValueKind == JsonValueKind.True;
        _pnp = I(t, Kind == "ea" ? "expertiseMax" : "powerAttackMax") > 0;
        if (!_pnp && Kind == "pa") _step = _damage = PowerAttackWindow.PrcStep(Session);   // PRC8's own Power Attack: the step last set through its window
        // Expertise outside the PnP rule is the game's own mode button, with no window to open.
        Visible = _step > 0 || _has && (Kind == "pa" || _pnp);   // a character with the feat always has the chip to open the window (no /pa to type)
        QueueRedraw();
    }

    static int I(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.TryGetInt32(out int n) ? n : 0;

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right } mb) return;
        if (mb.Pressed) { _down = true; return; }
        if (!_down) return;
        _down = false;
        if (mb.ButtonIndex == MouseButton.Right)
        {
            // Right click: off (step back to zero).
            if (_pnp || Kind == "ea") Session.Request(Kind == "ea" ? "expertise" : "power-attack", new { step = 0 });
            else
            {
                Session.Send(new ChatSendMessage { Text = "/pa 0" }.Write());
                PowerAttackWindow.SetPrcStep(Session, 0);   // the server doesn't report PRC8's step: the chip keeps it
                _step = _damage = 0;
                QueueRedraw();
            }
            return;
        }
        // Left click: the step window — ours under the PnP rule, else the one that sets PRC8's Power Attack (its /pa).
        if (Kind == "ea") PowerAttackWindow.Open(Session, UiLanguage.T("Expertise"), UiLanguage.T("0 = off; each -1 to hit buys +1 AC, up to 5."), _step, 5, "expertise");
        else if (_pnp) PowerAttackWindow.Intercept(Session, 28);
        else PowerAttackWindow.OpenPrc(Session);
    }

    public override void _Draw()
    {
        var font = GetThemeDefaultFont();
        bool off = _step <= 0;
        string text = off ? (Kind == "ea" ? UiLanguage.T("Expertise: off") : UiLanguage.T("Power Attack: off"))
            : Kind == "ea" ? UiLanguage.F("Expertise -{0} / +{1} AC", _step, _damage)
            : UiLanguage.F("Power Attack -{0} / +{1}", _step, _damage) + (_twoHanded ? UiLanguage.T(" (two-handed)") : "");
        var size = font.GetStringSize(text, HorizontalAlignment.Left, -1, 13);
        float w = size.X + 18, h = 20;
        var box = new Rect2(new Vector2((Size.X - w) / 2, (Size.Y - h) / 2), new Vector2(w, h));
        DrawRect(box, new Color(0f, 0f, 0f, off ? 0.45f : 0.62f));
        DrawRect(box, new Color(0.83f, 0.65f, 0.34f, off ? 0.35f : 0.85f), filled: false, width: 1f);
        DrawString(font, new Vector2(box.Position.X + 9, box.Position.Y + h - 5), text,
            HorizontalAlignment.Left, -1, 13, off ? new Color(0.95f, 0.88f, 0.72f, 0.6f) : new Color(0.95f, 0.88f, 0.72f));
    }
}
