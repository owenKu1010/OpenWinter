using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI.HudParts;

/// <summary>
/// 小地图下面的任务追踪。
///
/// <list type="bullet">
/// <item>同时追踪多个任务，**最多 10 个**；任务更新时自动加入（除非玩家手动取消过、或者已经满了）；</item>
/// <item>每条右边有「×」取消追踪；点标题旁的「管理」列出全部进行中的任务，「＋」加回来；</item>
/// <item>标题行可**折叠**，折叠时只留标题（和「已追踪 n/10」）；</item>
/// <item>折叠状态、追踪列表都存在 user://interface.cfg，重开游戏还在；</item>
/// <item>点任务行打开日志（J）。</item>
/// </list>
/// </summary>
public partial class QuestTracker : PanelContainer
{
    public ClientSession Session = null!;
    public Action? OpenJournal;

    /// <summary>最多同时追踪几个任务。</summary>
    public const int MaxTracked = 10;

    sealed class Quest
    {
        public string Tag = "";
        public string Name = "";
        public string Text = "";
        public int Priority;
        public int Xp;
        public int Day;
        public int Time;
        public bool End;
        public long Order;
    }

    readonly Dictionary<string, Quest> _quests = new();
    readonly List<string> _tracked = new();
    VBoxContainer _body = null!, _manageList = null!;
    Button _chevron = null!, _manage = null!;
    Label _count = null!;
    bool _manageMode;
    ulong _bulkUntil;
    long _order;

    public override void _Ready()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        Ui.Glass(this, Styles.Hud(10, Palette.Radius), 0.75f);
        MouseFilter = MouseFilterEnum.Stop;
        TooltipText = UiLanguage.T("Quest tracker (click a quest to open the journal, J)");
        _tracked.AddRange(TrackerSettings.Tracked);

        var col = Ui.VBox(4);
        col.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(col);

        var head = Ui.HBox(6);
        head.MouseFilter = MouseFilterEnum.Ignore;
        col.AddChild(head);

        _chevron = Small("▾", UiLanguage.T("Collapse / expand"), ToggleCollapsed);
        head.AddChild(_chevron);
        head.AddChild(Icons.Rect("journal", 14, Palette.Accent));
        var caption = Ui.Text("CURRENT QUEST", Ui.TextStyle.Caption, Palette.AccentDim.Lightened(0.25f), 10);
        caption.AddThemeFontOverride("font", Fonts.UiBold);
        caption.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        caption.MouseFilter = MouseFilterEnum.Ignore;
        head.AddChild(caption);
        _count = Ui.Text("", Ui.TextStyle.Caption, Palette.TextMuted, 10);
        _count.MouseFilter = MouseFilterEnum.Ignore;
        head.AddChild(_count);
        _manage = Small(UiLanguage.T("Manage"), UiLanguage.T("Choose the quests to track (up to 10)"), ToggleManage);
        head.AddChild(_manage);

        _body = Ui.VBox(3);
        _body.MouseFilter = MouseFilterEnum.Ignore;
        col.AddChild(_body);

        _manageList = Ui.VBox(2);
        _manageList.MouseFilter = MouseFilterEnum.Ignore;
        _manageList.Visible = false;
        col.AddChild(_manageList);

        Session.NotifyReceived += OnNotify;
        TrackerSettings.Changed += Refresh;
        Refresh();
    }

    public override void _ExitTree()
    {
        Session.NotifyReceived -= OnNotify;
        TrackerSettings.Changed -= Refresh;
    }

    static Button Small(string text, string tip, Action pressed)
    {
        using var hudSurface = Palette.On(Surface.Hud);
        var b = new Button
        {
            Text = text, Flat = true, TooltipText = tip, FocusMode = FocusModeEnum.None,
            MouseFilter = MouseFilterEnum.Stop,
        };
        b.AddThemeFontSizeOverride("font_size", Palette.FontSmall);
        b.AddThemeColorOverride("font_color", Palette.TextSecondary);
        b.AddThemeColorOverride("font_hover_color", Palette.AccentBright);
        b.Pressed += pressed;
        return b;
    }

    void ToggleCollapsed()
    {
        TrackerSettings.Collapsed = !TrackerSettings.Collapsed;
        Refresh();
    }

    void ToggleManage()
    {
        _manageMode = !_manageMode;
        if (_manageMode) Session.Request("journal");   // 拉一遍全部进行中的任务
        Refresh();
    }

    void OnNotify(NotifyMessage m)
    {
        // 打开日志会把所有任务重发一遍：那是「同步」，不是「更新」，这段时间不自动加追踪。
        // 重发之前先清掉手上的任务：读档换了世界后，上一个存档里有、这一个没有的任务不能留着。
        if (m.Kind == "journal-reset")
        {
            _bulkUntil = Time.GetTicksMsec() + 500;
            _quests.Clear();
            Callable.From(Refresh).CallDeferred();
            return;
        }
        if (m.Kind != "journal") return;
        using var doc = JsonDocument.Parse(m.Json);
        var d = doc.RootElement;
        string tag = d.TryGetProperty("tag", out var t) ? t.GetString() ?? "" : "";
        if (tag.Length == 0) return;
        bool removed = d.TryGetProperty("removed", out var r) && r.ValueKind == JsonValueKind.True;
        if (removed)
        {
            _quests.Remove(tag);
            Drop(tag);
            Refresh();
            return;
        }
        var q = _quests.TryGetValue(tag, out var old) ? old : new Quest { Tag = tag };
        q.Name = NwnText.Strip(d.TryGetProperty("name", out var n) ? n.GetString() ?? tag : tag);
        q.Text = NwnText.Strip(d.TryGetProperty("text", out var x) ? x.GetString() ?? "" : "");
        if (d.TryGetProperty("priority", out var p) && p.TryGetInt32(out int priority)) q.Priority = priority;
        if (d.TryGetProperty("xp", out var xpEl) && xpEl.TryGetInt32(out int xp)) q.Xp = xp;
        if (d.TryGetProperty("day", out var dayEl) && dayEl.TryGetInt32(out int day)) q.Day = day;
        if (d.TryGetProperty("time", out var timeEl) && timeEl.TryGetInt32(out int time)) q.Time = time;
        q.End = d.TryGetProperty("end", out var e) && (e.ValueKind == JsonValueKind.True || e.ValueKind == JsonValueKind.Number && e.GetInt32() != 0);
        q.Order = ++_order;
        _quests[tag] = q;

        if (q.End)
        {
            Drop(tag);
            Refresh();
            return;
        }

        bool bulk = Time.GetTicksMsec() < _bulkUntil;
        if (!bulk && !_tracked.Contains(tag) && !TrackerSettings.Hidden.Contains(tag) && Shown < MaxTracked)
        {
            _tracked.Add(tag);
            PushTracked();
        }
        if (_tracked.Contains(tag) || _manageMode) Refresh();
    }

    /// <summary>取消追踪（记住这个选择，任务更新时不会又加回来）。返回是否真的移除了。</summary>
    bool Untrack(string tag)
    {
        if (!_tracked.Remove(tag)) return false;
        PushTracked();
        var hidden = TrackerSettings.Hidden.ToList();
        if (!hidden.Contains(tag)) { hidden.Add(tag); TrackerSettings.Hidden = hidden; }
        return true;
    }

    /// <summary>任务做完或被收回：不再追踪，但不算玩家手动取消（追踪设置是所有存档共用的）。</summary>
    void Drop(string tag)
    {
        if (_tracked.Remove(tag)) PushTracked();
    }

    /// <summary>这个存档里实际有的追踪任务数；别的存档追踪过的任务不占名额。</summary>
    int Shown => _tracked.Count(t => _quests.ContainsKey(t));

    void Track(string tag)
    {
        if (_tracked.Contains(tag) || Shown >= MaxTracked) return;
        _tracked.Add(tag);
        PushTracked();
        var hidden = TrackerSettings.Hidden.ToList();
        if (hidden.Remove(tag)) TrackerSettings.Hidden = hidden;
        Refresh();
    }

    void PushTracked() => TrackerSettings.Tracked = _tracked.ToArray();

    void Refresh()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        if (!IsInsideTree()) return;
        bool collapsed = TrackerSettings.Collapsed;
        _chevron.Text = collapsed ? "▸" : "▾";
        _count.Text = $"{Shown}/{MaxTracked}";
        _manage.Text = _manageMode ? UiLanguage.T("Done") : UiLanguage.T("Manage");
        _manage.Disabled = !_manageMode && _quests.Values.All(q => q.End);

        foreach (var c in _body.GetChildren()) { _body.RemoveChild(c); c.QueueFree(); }
        foreach (var c in _manageList.GetChildren()) { _manageList.RemoveChild(c); c.QueueFree(); }

        _body.Visible = !collapsed && !_manageMode;
        _manageList.Visible = _manageMode && !collapsed;

        if (!collapsed && !_manageMode)
            foreach (var tag in _tracked)
                if (_quests.TryGetValue(tag, out var q) && !q.End) _body.AddChild(QuestRow(q, tracked: true, showToggle: false));

        if (_manageMode && !collapsed)
        {
            var active = _quests.Values.Where(q => !q.End)
                .OrderByDescending(q => q.Priority).ThenByDescending(q => q.Order).ToList();
            if (active.Count == 0)
                _manageList.AddChild(Ui.Text(UiLanguage.T("No quests in progress."), Ui.TextStyle.Caption, Palette.TextMuted));
            foreach (var q in active)
                _manageList.AddChild(QuestRow(q, _tracked.Contains(q.Tag), showToggle: true));
        }

        // 没有进行中的任务时整个面板收起（但玩家打开「管理」时仍显示，方便操作）。
        Visible = _manageMode || _quests.Values.Any(q => !q.End);
    }

    /// <summary>
    /// 一条任务：名字 + 最新进展；悬停弹出完整描述。
    /// 只有「管理」模式才在右边放「×」（取消追踪）或「＋」（加回追踪），平时的追踪列表保持干净。
    /// </summary>
    Control QuestRow(Quest q, bool tracked, bool showToggle)
    {
        using var hudSurface = Palette.On(Surface.Hud);
        var card = new TipPanel { MouseFilter = MouseFilterEnum.Stop };
        var normal = Styles.Box(new Color(1, 1, 1, 0.04f), Palette.RadiusSmall, Palette.Line with { A = 0.5f }, 1, 6, 4);
        card.AddThemeStyleboxOverride("panel", normal);
        card.MouseEntered += () => card.AddThemeStyleboxOverride("panel",
            Styles.Box(new Color(1, 1, 1, 0.09f), Palette.RadiusSmall, Palette.AccentDim, 1, 6, 4));
        card.MouseExited += () => card.AddThemeStyleboxOverride("panel", normal);

        // 悬停卡片：完整的任务描述（正文由 Tip.Card 自动换行，最多 900 字）。
        card.Tooltip = () => Tip.Card(
            q.Name.Length > 0 ? q.Name : q.Tag,
            JournalPanel.Stamp(q.Day, q.Time),
            q.Text,
            Icons.Get("journal", 40),
            rows: new (string, string, Color?)[]
            {
                (UiLanguage.T("Priority"), q.Priority.ToString(), null),
                (UiLanguage.T("Experience"), q.Xp > 0 ? q.Xp.ToString() : "—", null),
            },
            footer: UiLanguage.T("Click to open the journal (J)"),
            width: 420);

        var h = Ui.HBox(6);
        h.MouseFilter = MouseFilterEnum.Ignore;
        card.AddChild(h);

        var v = Ui.VBox(1);
        v.MouseFilter = MouseFilterEnum.Ignore;
        v.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        h.AddChild(v);

        var name = Ui.Text(q.Name.Length > 0 ? q.Name : q.Tag, Ui.TextStyle.Strong, Palette.Text, 13);
        name.MouseFilter = MouseFilterEnum.Ignore;
        name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        v.AddChild(name);

        var text = q.Text.Trim();
        if (text.Length > 120) text = text[..Math.Max(30, text.LastIndexOf(' ', 117))] + "…";
        if (text.Length > 0)
        {
            var body = Ui.Text(text, Ui.TextStyle.Caption, Palette.TextSecondary, 11);
            body.MouseFilter = MouseFilterEnum.Ignore;
            body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            v.AddChild(body);
        }

        if (showToggle)
        {
            var toggle = Small(tracked ? "×" : "＋",
                tracked ? UiLanguage.T("Stop tracking this quest") : (Shown >= MaxTracked ? UiLanguage.F("Track at most {0}", MaxTracked) : UiLanguage.T("Track this quest")),
                () => { if (tracked) { Untrack(q.Tag); Refresh(); } else Track(q.Tag); });
            toggle.Disabled = !tracked && Shown >= MaxTracked;
            h.AddChild(toggle);
        }

        // 点行本身（不是按钮）打开日志。
        card.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) OpenJournal?.Invoke();
        };
        return card;
    }
}
