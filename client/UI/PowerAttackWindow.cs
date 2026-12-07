using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// 猛力攻击挡位输入窗：点猛力攻击专长时弹出，填数字（0 = 关闭），确定后发给服务端。
/// 只在「DND3R 规则集 → 猛力攻击（可选挡位）」打开时出现；NWN 经典模式仍然是原来的开关行为。
/// </summary>
public partial class PowerAttackWindow : Control
{
    /// <summary>最近一次 payload 里的挡位与上限（由 <see cref="PowerAttackChip"/> 更新）。</summary>
    public static int CurrentStep, MaxStep;
    /// <summary>寓守于攻的挡位与上限。</summary>
    public static int ExpertiseStep, ExpertiseMax = 5;

    public required ClientSession Session;

    public static PowerAttackWindow? Instance { get; private set; }

    PanelContainer _panel = null!;
    SpinBox _spin = null!;
    Label _titleLabel = null!, _hintLabel = null!;

    /// <summary>挂载层（Main 里设成 HUD），窗口加到它上面。</summary>
    public static Node? Layer;

    /// <summary>点专长时的拦截：PnP 猛力攻击开启、且点的是猛力攻击/精通猛力攻击 → 弹挡位窗。</summary>
    public static bool Intercept(ClientSession session, int feat)
    {
        var g = Settings.Current.Gameplay;
        if ((feat == FeatPowerAttack || feat == FeatImprovedPowerAttack) && g.PnpPowerAttack)
        {
            Open(session, UiLanguage.T("Power Attack"), UiLanguage.T("0 = off; each -1 to hit buys +1 damage, +2 with two hands or a two-handed grip, no damage bonus for light weapons."),
                CurrentStep, MaxStep > 0 ? MaxStep : 20, "power-attack");
            return true;
        }
        if ((feat == FeatExpertise || feat == FeatImprovedExpertise) && g.PnpExpertise)
        {
            Open(session, UiLanguage.T("Expertise"), UiLanguage.T("0 = off; each -1 to hit buys +1 AC, up to 5."),
                ExpertiseStep, 5, "expertise");
            return true;
        }
        return false;
    }

    /// <summary>The step last set through PRC8's Power Attack (its window shows here instead), kept for each character of a session.</summary>
    public static int PrcStep(ClientSession session) => PrcSteps.GetOrCreateValue(session).GetValueOrDefault(session.ControlledId);

    public static void SetPrcStep(ClientSession session, int step) => PrcSteps.GetOrCreateValue(session)[session.ControlledId] = step;

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ClientSession, Dictionary<uint, int>> PrcSteps = new();

    /// <summary>
    /// PRC8's Power Attack window (its /pa with no number, when our own step is off): set the step here and send it back as
    /// PRC8's "/pa N", which its chat script applies with its own radial (0-20 by fives plus 0-4, at most the base attack bonus).
    /// </summary>
    public static void OpenPrc(ClientSession session) =>
        Open(session, UiLanguage.T("Power Attack"), UiLanguage.T("PRC8 Power Attack: 0 = off; up to your base attack bonus, at most 24."),
            PrcStep(session), PrcMax, PrcRequest);

    const string PrcRequest = "/pa";
    const int PrcMax = 24;

    const int FeatPowerAttack = 28, FeatImprovedPowerAttack = 19, FeatExpertise = 389, FeatImprovedExpertise = 390;

    /// <summary>打开挡位窗（已经有就换标题/提示/数值并前置）。</summary>
    public static void Open(ClientSession session, string title, string hint, int step, int max, string request)
    {
        if (Instance != null && GodotObject.IsInstanceValid(Instance))
        {
            Instance.Setup(title, hint, request, step, max);
            return;
        }
        var w = new PowerAttackWindow
        {
            Session = session, _pendingStep = step, _pendingMax = max,
            _pendingTitle = title, _pendingHint = hint, _pendingRequest = request,
        };
        Instance = w;
        (Layer ?? session.Space)?.AddChild(w);
    }

    string _title = UiLanguage.T("Power Attack");
    string _hint = "";
    string _request = "power-attack";
    string _pendingTitle = UiLanguage.T("Power Attack");
    string _pendingHint = "";
    string _pendingRequest = "power-attack";

    int _pendingStep, _pendingMax = 1;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Theme = GameTheme.Theme;

        AddChild(new ColorRect { Color = new Color(0, 0, 0, 0.5f), AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });

        _panel = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -180, OffsetRight = 180, OffsetTop = -90, OffsetBottom = 90,
        };
        _panel.AddThemeStyleboxOverride("panel", Styles.Window(20));
        AddChild(_panel);

        var col = Ui.VBox(Palette.Space3);
        _panel.AddChild(col);
        _titleLabel = Ui.Text(_title, Ui.TextStyle.Title, Palette.AccentBright, 22);
        col.AddChild(_titleLabel);

        _spin = new SpinBox { MinValue = 0, MaxValue = 40, Step = 1, Value = _pendingStep, CustomMinimumSize = new Vector2(0, 32) };
        _spin.GetLineEdit().Alignment = HorizontalAlignment.Center;
        col.AddChild(_spin);
        _hintLabel = Ui.Text(_hint, Ui.TextStyle.Caption, Palette.TextMuted);
        col.AddChild(_hintLabel);

        var buttons = Ui.HBox(8);
        var ok = Ui.Primary(UiLanguage.T("OK"), () =>
        {
            int step = (int)_spin.Value;
            if (_request == PrcRequest)
            {
                SetPrcStep(Session, step);
                Session.Send(new OpenWinter.Net.ChatSendMessage { Text = PrcRequest + " " + step }.Write());
            }
            else Session.Request(_request, new { step });
            Close();
        });
        ok.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        buttons.AddChild(ok);
        buttons.AddChild(Ui.Button(UiLanguage.T("Cancel"), Close));
        col.AddChild(buttons);

        if (_titleLabel != null) _titleLabel.Text = _pendingTitle;
        if (_hintLabel != null) _hintLabel.Text = _pendingHint;
        _request = _pendingRequest;
        _title = _pendingTitle;
        ShowFor(_pendingStep, _pendingMax);
    }

    /// <summary>复用同一个窗口时换标题、提示、请求名。</summary>
    public void Setup(string title, string hint, string request, int step, int max)
    {
        _title = title; _hint = hint; _request = request;
        if (_titleLabel != null) _titleLabel.Text = title;
        if (_hintLabel != null) _hintLabel.Text = hint;
        ShowFor(step, max);
    }

    void ShowFor(int step, int max)
    {
        _spin.MaxValue = Mathf.Max(1, max);
        _spin.Value = Mathf.Clamp(step, 0, max);
        Visible = true;
        MoveToFront();
    }

    void Close() => Visible = false;

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Visible && e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { Close(); GetViewport().SetInputAsHandled(); }
    }
}
