using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// 回合进度条：一条 6 秒（= 一轮）的时间条，上面标出这一轮已经用掉的动作。
/// D&amp;D 3.5 / 九剑的动作类型：标准、移动、整轮、迅捷（每轮 1 次）、立即（每轮 1 次，可在别人回合用）、
/// 自由（不限）；另外「借机攻击」和「五尺快步」不算动作但每轮各 1 次。
/// 这里显示四格：标准 / 迅捷 / 反应 / 借机，用掉就变暗。非战斗时整条变暗。
/// </summary>
public partial class TurnBar : Control
{
    public required ClientSession Session;

    static readonly (string Key, string Label)[] Pips =
    {
        ("standard", UiLanguage.T("Standard")), ("swift", UiLanguage.T("Swift")), ("immediate", UiLanguage.T("Reaction")), ("aoo", UiLanguage.T("Opportunity")),
    };

    // In a turn-based encounter the move action has a pip of its own, after the standard action (the one under the feet's
    // ring is the same budget); and the six-second bar is left out, since the turn does not run on a clock.
    static readonly (string Key, string Label) MovePip = ("move", UiLanguage.T("Move action"));

    bool _haveData;
    bool _inCombat;
    bool _roundRunning;
    bool _standard, _swift, _immediate;
    int _aooUsed, _aooMax = 1;
    double _lastRoundStart = -1;
    double _elapsed, _length = 6;

    public TurnBar()
    {
        CustomMinimumSize = new Vector2(220, 28);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    bool _sentRules;
    bool _sentPnp;

    public override void _Ready()
    {
        Session.NotifyReceived += OnNotify;
        TurnFeed.Changed += QueueRedraw;
        SyncRules();
        // 一开始就显示（非战斗是暗淡状态）
        Visible = true;
    }

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind != "abilities" || m.Subject != Session.ControlledId) return;
        using var doc = JsonDocument.Parse(m.Json);
        if (!doc.RootElement.TryGetProperty("turn", out var t) || t.ValueKind != JsonValueKind.Object) return;
        _haveData = true;
        _inCombat = t.TryGetProperty("inCombat", out var ic) && ic.ValueKind == JsonValueKind.True;
        double roundStart = t.TryGetProperty("roundStart", out var rs) && rs.TryGetDouble(out double v) ? v : -1;
        _length = t.TryGetProperty("roundLength", out var rl) && rl.TryGetDouble(out double len) && len > 0 ? len : 6;
        double now = t.TryGetProperty("now", out var nw) && nw.TryGetDouble(out double nowV) ? nowV : 0;
        // roundStart < 0 = 这一轮还没开始（没在攻击），这时不该让条自己往前走
        bool wasRunning = _roundRunning;
        _roundRunning = roundStart >= 0;
        double serverElapsed = _roundRunning ? Math.Clamp(now - roundStart, 0, _length) : 0;
        // 平滑：只有「新一轮开始」或者和服务器差得比较多（>0.35 秒）才对齐，
        // 否则沿用本地累加，避免每次推送（1 秒一次）都把条子拽一下。
        bool newRound = !wasRunning ? _roundRunning : roundStart > _lastRoundStart + 1e-3;
        if (newRound || Math.Abs(_elapsed - serverElapsed) > 0.35) _elapsed = serverElapsed;
        _lastRoundStart = roundStart;
        _standard = Flag(t, "standard");
        _swift = Flag(t, "swift");
        _immediate = Flag(t, "immediate");
        _aooUsed = I(t, "aooUsed");
        _aooMax = Math.Max(1, I(t, "aooMax"));
        // 常显：非战斗时整条压暗（进战斗才亮起来）
        // 诊断：把最近一次 turn 数据写到 user://turn-debug.txt（进度条不显示时直接看这个文件）
        try
        {
            using var dbg = Godot.FileAccess.Open("user://turn-debug.txt", Godot.FileAccess.ModeFlags.Write);
            dbg?.StoreLine($"{Time.GetDatetimeStringFromSystem()} inCombat={_inCombat} roundStart={roundStart} len={_length} now={now} elapsed={_elapsed:0.00} std={_standard} swift={_swift} imm={_immediate}");
            dbg?.StoreLine(t.GetRawText());
        }
        catch { }
        QueueRedraw();
    }

    static int I(JsonElement t, string name) => t.TryGetProperty(name, out var v) && v.TryGetInt32(out int n) ? n : 0;

    static bool Flag(JsonElement t, string name) =>
        t.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>把「回合动作规则」同步给服务端（服务端按 PnP 模式决定轮边界重置借机攻击）。</summary>
    bool _sentArmor, _sentPa, _sentEa, _sentCrit, _sentFamiliar, _sentItemNoStack;

    void SyncRules()
    {
        if (Session.ControlledId == 0) return;
        var iface = Settings.Current.Interface;
        var game = Settings.Current.Gameplay;
        bool pnp = iface.TurnRules == 1;
        bool armor = game.PnpArmorBonus;
        bool itemNoStack = game.PnpItemNoStack;
        bool pa = game.PnpPowerAttack;
        bool ea = game.PnpExpertise;
        bool crit = game.PnpCritNoStack;
        bool familiar = game.PnpFamiliars;
        if (_sentRules && pnp == _sentPnp && armor == _sentArmor && pa == _sentPa && ea == _sentEa && crit == _sentCrit && familiar == _sentFamiliar && itemNoStack == _sentItemNoStack) return;
        _sentRules = true;
        _sentPnp = pnp;
        _sentArmor = armor;
        _sentPa = pa;
        _sentEa = ea;
        _sentCrit = crit;
        _sentFamiliar = familiar;
        _sentItemNoStack = itemNoStack;
        Session.Request("turn-rules", new { pnp, armor, itemNoStack, powerAttack = pa, expertise = ea, critNoStack = crit, pnpFamiliars = familiar, looseManeuverRecovery = iface.LooseManeuverRecovery, archvFeatCleanup = iface.ArchvFeatCleanup });
    }

    public override void _Process(double delta)
    {
        SyncRules();
        // The NWN classic turn rules have no actions to count: the bar is for the PnP ones.
        Visible = Settings.Current.Interface.TurnRules == 1;
        if (!Visible) return;
        // 暂停（ESC 菜单/切后台/服务器暂停）时世界不走，轮次条也必须停住；
        // 另外只有「这一轮真的在跑」（roundStart >= 0）时才推进，否则一直停在 0
        bool paused = Session.GamePaused || Session.LocalPause || Session.PresentationLoading;
        if (!paused && _inCombat && _roundRunning && _elapsed < _length)
            _elapsed = Math.Min(_length, _elapsed + delta);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var font = GetThemeDefaultFont();
        const int pipW = 40, gap = 4, pipH = 16;
        float size2 = Size.X;
        bool dim = !_inCombat || !_haveData;

        // 动作标记：用掉 = 亮金底深字，没用 = 暗底浅字，非战斗整条再压暗
        float x = 0;
        bool turns = TurnFeed.Active;
        var move = TurnFeed.Move;
        var pips = turns ? new[] { Pips[0], MovePip, Pips[1], Pips[2], Pips[3] } : Pips;
        foreach (var (key, label) in pips)
        {
            bool used = _inCombat && key switch
            {
                "standard" => _standard,
                "swift" => _swift,
                "immediate" => _immediate,
                "aoo" => _aooUsed >= _aooMax,   // 和其它三格同一语义：亮 = 本轮已经用掉
                "move" => move != null && (move.Arg & TurnFeed.MoveUsed) != 0,
                _ => false,
            };
            var bg = used
                ? new Color(0.83f, 0.65f, 0.34f, dim ? 0.4f : 0.9f)
                : new Color(0, 0, 0, dim ? 0.3f : 0.45f);
            var fg = used
                ? new Color(0.12f, 0.10f, 0.06f, dim ? 0.5f : 1f)
                : new Color(0.62f, 0.58f, 0.50f, dim ? 0.45f : 0.95f);
            DrawRect(new Rect2(x, 0, pipW, pipH), bg);
            string shown = label;
            var ts = font.GetStringSize(shown, HorizontalAlignment.Left, -1, 12);
            DrawString(font, new Vector2(x + (pipW - ts.X) / 2, pipH - 3), shown, HorizontalAlignment.Left, -1, 12, fg);
            x += pipW + gap;
        }

        if (turns) return;
        // 一轮的时间条
        float barY = pipH + 3;
        float barH = 6;
        var track = new Rect2(0, barY, Math.Max(size2, x - gap), barH);
        DrawRect(track, new Color(0, 0, 0, dim ? 0.35f : 0.55f));
        float filled = (float)(_elapsed / _length) * track.Size.X;
        if (filled > 0)
            DrawRect(new Rect2(track.Position, new Vector2(filled, barH)),
                new Color(0.85f, 0.70f, 0.38f, dim ? 0.45f : 0.95f));
    }

    static string ActionName(string key) => key switch
    {
        "standard" => UiLanguage.T("Std"),
        "move" => UiLanguage.T("Mov"),
        "swift" => UiLanguage.T("Swf"),
        "immediate" => UiLanguage.T("Imm"),
        _ => UiLanguage.T("Free"),
    };
}
