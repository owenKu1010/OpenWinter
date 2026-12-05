using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI.HudParts;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// 快捷施法（仿无冬之夜2 的法术栏）：只列今天能放的法术，按环分页，点一下直接施放。
/// 数据与原生法术书同源（服务器的 "spellbook" 通知），所以不需要任何额外协议。
/// </summary>
public partial class QuickCastPanel : UiTheme.Window
{
    protected override bool CanZoom => false;   // it has its own size slider in the options
    public ClientSession Session = null!;
    public SpellCasting Casting = null!;

    JsonDocument? _doc;
    string _lastJson = "";
    int _classIndex;
    HBoxContainer _classRow = null!;
    ScrollContainer _scroll = null!;
    VBoxContainer _rows = null!;
    Label _hint = null!;
    /// <summary>「快速增益」按钮 + 点开后横向展开的目标行。</summary>
    Button? _buffButton;
    HFlowContainer? _buffTargetsRow;
    bool _buffTargetsOpen;
    /// <summary>队伍成员来源，由 Main 接上 HUD 状态。</summary>
    public Func<IReadOnlyList<Vitals>>? PartySource;
    /// <summary>玩家自己的名字（「自己」那条要显示成 名字（自己）），由 Main 接上。</summary>
    public Func<string?>? SelfNameSource;
    /// <summary>（保留）打开法术书编辑某个目标的方案，由 Main 接上。</summary>
    public Action<string>? EditBuffPlan;
    /// <summary>当前底图透明度，快速增益 按钮跟着它走。</summary>
    float _alpha = 1f;
    /// <summary>设置变更订阅（退出时要摘掉）。</summary>
    Action<GameSettings>? _onSettings;
    /// <summary>法术资料（tooltip 用）。</summary>
    public sealed record SpellMeta(string Name, string Icon, string School, string Range, string Components, int Innate, int Metamagic, int TargetType);

    readonly Dictionary<int, SpellMeta> _info = new();
    /// <summary>payload 里带 feat 的条目 = 九剑招式（悬浮卡不显示成分/超魔）。</summary>
    readonly HashSet<int> _maneuverSpells = new();
    /// <summary>便利性调整：0 环无限次（payload 标记）。</summary>
    bool _cantripsUnlimited;
    readonly Dictionary<int, int> _classCasterLevel = new();   // 职业 → 施法者等级
    readonly Dictionary<int, string> _descriptions = new();
    readonly Dictionary<string, Texture2D?> _icons = new();

    /// <summary>法术图标来自内容资源（ChargenModel.Icon），不是 HUD 的矢量图标集。</summary>
    readonly Dictionary<string, Texture2D?> _fitted = new();

    /// <summary>
    /// 法术图标四周常有透明留白，直接画会显得很小。这里按 alpha 裁出不透明区域再当贴图用，
    /// 图标才能真正填满格子。
    /// </summary>
    Texture2D? FittedIcon(string resref)
    {
        if (_fitted.TryGetValue(resref, out var cached)) return cached;
        var tex = GameIcon(resref);
        if (tex == null) return _fitted[resref] = null;
        Texture2D result = tex;
        try
        {
            var img = tex.GetImage();
            if (img != null && !img.IsEmpty())
            {
                if (img.IsCompressed()) img.Decompress();
                int w = img.GetWidth(), h = img.GetHeight();
                int minX = w, minY = h, maxX = -1, maxY = -1;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if (img.GetPixel(x, y).A > 0.06f)
                        {
                            if (x < minX) minX = x;
                            if (y < minY) minY = y;
                            if (x > maxX) maxX = x;
                            if (y > maxY) maxY = y;
                        }
                if (maxX > minX && maxY > minY)
                    result = new AtlasTexture { Atlas = tex, Region = new Rect2(minX, minY, maxX - minX + 1, maxY - minY + 1) };
            }
        }
        catch { }
        return _fitted[resref] = result;
    }

    Texture2D? GameIcon(string resref)
    {
        if (resref.Length == 0) return null;
        if (_icons.TryGetValue(resref, out var t)) return t;
        return _icons[resref] = UI.CharGen.ChargenModel.Icon(Session.Content, resref);
    }

    /// <summary>窗口的基准尺寸，缩放倍率作用在它上面。</summary>
    static readonly Vector2 BaseSize = new(600, 470);
    public static QuickCastPanel? Instance { get; private set; }

    public static QuickCastPanel Create(ClientSession session, SpellCasting casting)
    {
        var p = Create<QuickCastPanel>(UiLanguage.T("Quick cast"), BaseSize, "spellbook");
        p.Session = session;
        p.Casting = casting;
        p.OffsetLeft = 300; p.OffsetTop = 120;
        p.Resizable = true;
        p.MinSize = new Vector2(360, 240);
        p.MaxSize = new Vector2(1200, 800);
        Instance = p;
        return p;
    }

    public override void _Ready()
    {
        Theme = GameTheme.Theme;
        // 半透明窗口：去掉玻璃模糊材质，换成只描边的浅底
        Material = null;
        MouseFilter = MouseFilterEnum.Ignore;   // 空白处的点击穿透到地面
        // 快捷施法栏是允许穿透的界面之一（和聊天栏）：点它不触发地面走位。
        UiPointer.MarkPassThrough(this);
        // 半透明灰底（不带模糊），方便看清框体边界
        ApplyOpacity(Settings.Current.Interface.QuickCastOpacity);   // 透明度由选项控制
        _classRow = Ui.HBox(6);
        Body.AddChild(_classRow);
        // 快速增益：一个按钮 + 点开后横向展开的目标行（自己 + 每个队友）。
        // 方案在法术书里编；这里只管施放。
        {
            var buffRow = Ui.HBox(6);
            _buffButton = Ui.Button(UiLanguage.T("Quick buff"), () =>
            {
                _buffTargetsOpen = !_buffTargetsOpen;
                UpdateBuffLabel();
            });
            _buffButton.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _buffButton.MouseDefaultCursorShape = CursorShape.PointingHand;
            _buffButton.TooltipText = UiLanguage.T("Cast a plan: open it and pick yourself or a party member. Every spell is cast normally: it takes a real slot, uses that slot's caster level and metamagic, and spends the slot when the cast ends.");
            // 这个按钮和下面的目标行不能被当成"穿透界面"，否则点它会把角色走位
            OpenWinter.Client.UI.UiPointer.MarkBlocks(_buffButton);
            buffRow.AddChild(_buffButton);
            Body.AddChild(buffRow);

            _buffTargetsRow = new HFlowContainer { Visible = false };
            _buffTargetsRow.AddThemeConstantOverride("h_separation", 6);
            _buffTargetsRow.AddThemeConstantOverride("v_separation", 4);
            Body.AddChild(_buffTargetsRow);
            StyleBuffButton();
            UpdateBuffLabel();
        }
        var well = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        well.AddThemeStyleboxOverride("panel", new StyleBoxEmpty
        {
            ContentMarginLeft = 6, ContentMarginRight = 6, ContentMarginTop = 6, ContentMarginBottom = 6,
        });
        Body.AddChild(well);
        // Pass：滚轮照常滚动，但点击不被吞掉（未接受的事件会继续传给 _unhandled_input，也就是地面点击）
        _scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, MouseFilter = MouseFilterEnum.Pass };
        well.AddChild(_scroll);
        _rows = Ui.VBox(3);
        _rows.MouseFilter = MouseFilterEnum.Ignore;
        _rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _scroll.AddChild(_rows);
        _hint = Ui.Text("", Ui.TextStyle.Caption);
        Body.AddChild(_hint);
        // 右下角缩放手柄：做成独立控件挂到窗口所在的层上，
        // 因为窗口是 PanelContainer，直接放子控件会被容器重新布局。
        _handle = new ResizeHandle { Visible = false };
        AddChild(_handle);
        _handle.Target = this;
        _handle.Done = () => UiLayout.Set("window:QuickCastPanel:size", Size);

        Session.NotifyReceived += OnNotify;
        _onSettings = OnSettingsChanged;
        Settings.Changed += _onSettings;
        Refresh();
    }

    public override void _ExitTree()
    {
        Session.NotifyReceived -= OnNotify;
        if (_onSettings != null) Settings.Changed -= _onSettings;
    }

    /// <summary>设置一变就刷按钮：拖放增删清单后计数要立刻反映出来。</summary>
    void OnSettingsChanged(GameSettings s)
    {
        UpdateBuffLabel();
        StyleBuffButton();
    }

    ResizeHandle? _handle;

    bool _handleRaised;

    public override void _Process(double delta)
    {
        if (_handle == null) return;
        if (!Visible)
        {
            if (_handle.Visible) _handle.Visible = false;
            return;
        }
        // 每帧把它按到右下角（容器会重新布局子节点）；层级只在首次显示时提升一次，
        // 每帧 MoveToFront 会让容器不停重排，造成掉帧。
        _handle.Size = new Vector2(22, 22);
        _handle.Position = Size - new Vector2(26, 26);
        if (!_handleRaised) { _handle.MoveToFront(); _handleRaised = true; }
        _handle.Visible = true;
    }

    /// <summary>
    /// 整体缩放（选项里的滑块调用）：不改变布局尺寸，而是把整个窗口连图标一起等比放大，
    /// 这样宽高比例和内部排版都保持原样。
    /// </summary>
    public void ApplyScale(float scale)
    {
        UiScale = scale;
        PivotOffset = Size / 2;                  // 与展开动画一致，缩放中心不动
        Scale = new Vector2(scale, scale);
    }

    /// <summary>底图透明度（选项滑块调用）：0 = 完全透明，1 = 不透明。</summary>
    public void ApplyOpacity(float alpha)
    {
        alpha = Math.Clamp(alpha, 0f, 1f);
        _alpha = alpha;
        AddThemeStyleboxOverride("panel",
            Styles.Box(new Color(0.06f, 0.06f, 0.08f, alpha), 6, Palette.AccentDim with { A = 0.45f * alpha }, 1, 0));
        StyleBuffButton();
    }

    /// <summary>
    /// 快速增益 按钮：平时跟底图一样暗、透明度一起变；只有悬停和按下才高亮。
    /// 不这样处理的话，底图调透明时它会变成一个突兀的亮块。
    /// </summary>
    void StyleBuffButton()
    {
        if (_buffButton != null) StyleOneBuffButton(_buffButton);
        if (_buffTargetsRow != null)
            foreach (var c in _buffTargetsRow.GetChildren())
                if (c is Button b) StyleOneBuffButton(b);
    }

    /// <summary>按钮平时跟底图一样暗、透明度一起变；只有悬停和按下才高亮。</summary>
    void StyleOneBuffButton(Button b)
    {
        float a = Math.Max(_alpha, 0.12f);          // 底图全透明时仍留一点，否则按钮像消失了
        var normal = Styles.Box(new Color(0.06f, 0.06f, 0.08f, a), 6, Palette.AccentDim with { A = 0.45f * a }, 1, 0);
        var hover = Styles.Box(Palette.Accent with { A = Math.Min(1f, 0.30f * a + 0.10f) }, 6, Palette.AccentBright with { A = 0.85f }, 1, 0);
        var pressed = Styles.Box(Palette.Accent with { A = Math.Min(1f, 0.45f * a + 0.20f) }, 6, Palette.AccentBright, 1, 0);
        var disabled = Styles.Box(new Color(0.06f, 0.06f, 0.08f, a * 0.55f), 6, Palette.Line with { A = 0.25f * a }, 1, 0);
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", pressed);
        b.AddThemeStyleboxOverride("disabled", disabled);
        b.AddThemeColorOverride("font_color", Palette.TextSecondary with { A = 0.35f + 0.65f * a });
        b.AddThemeColorOverride("font_hover_color", Palette.AccentBright);
        b.AddThemeColorOverride("font_pressed_color", Palette.AccentBright);
        b.AddThemeColorOverride("font_disabled_color", Palette.TextMuted with { A = 0.30f * a + 0.20f });
    }
    /// <summary>按钮只写「快速增益」，不带数字。</summary>
    void UpdateBuffLabel()
    {
        if (_buffButton != null) _buffButton.Text = UiLanguage.T("Quick buff");
        RefreshBuffTargets();
    }

    /// <summary>
    /// 点开后的目标行：自己 + 每个队友横向排列。
    /// 默认显示全名（自己那条是「名字（自己）」）；放不下时才统一缩成两个字（自己 / 洛米 / 沙尔…）。
    /// </summary>
    void RefreshBuffTargets()
    {
        if (_buffTargetsRow == null) return;
        foreach (var c in _buffTargetsRow.GetChildren()) { _buffTargetsRow.RemoveChild(c); c.QueueFree(); }
        _buffTargetsRow.Visible = _buffTargetsOpen;
        if (!_buffTargetsOpen) return;

        var party = (PartySource?.Invoke() ?? Array.Empty<Vitals>()).Where(p => !p.Dead).ToList();
        string selfName = SelfNameSource?.Invoke() ?? "";
        string selfFull = selfName.Length > 0 ? UiLanguage.F("{0} (self)", selfName) : UiLanguage.T("Myself");

        var items = new List<(string Label, string Tooltip, int Count, Action Act)>
        {
            (selfFull, selfFull, BuffSet.Plan(BuffSet.Self).Count, () => { BuffSet.Cast(Session, BuffSet.Self); CloseAfter(QuickCastAutoClose.Click.Buff); }),
        };
        foreach (var v in party)
        {
            var who = v;
            items.Add((who.Name, who.Name, BuffSet.Plan(who.Name).Count,
                () => { BuffSet.Cast(Session, who.Name, who.Id); CloseAfter(QuickCastAutoClose.Click.Buff); }));
        }

        // 量一下放不放得下：放不下就统一缩写
        if (items.Count > 1 && NeedsShortLabels(items.ConvertAll(i => i.Label)))
        {
            items[0] = (UiLanguage.T("Myself"), selfFull, items[0].Count, items[0].Act);
            for (int i = 1; i < items.Count; i++)
                items[i] = (items[i].Label.Length > 2 ? items[i].Label[..2] : items[i].Label, items[i].Tooltip, items[i].Count, items[i].Act);
        }

        foreach (var it in items)
        {
            var b = Ui.Button(it.Label, it.Act);
            b.Disabled = it.Count == 0;
            b.CustomMinimumSize = new Vector2(64, 0);     // 按钮稍长一点，别挤成一团
            b.MouseDefaultCursorShape = CursorShape.PointingHand;
            b.TooltipText = it.Count > 0 ? UiLanguage.F("{0} ({1} spells)", it.Tooltip, it.Count) : UiLanguage.F("{0}: no plan yet", it.Tooltip);
            OpenWinter.Client.UI.UiPointer.MarkBlocks(b);
            StyleOneBuffButton(b);
            _buffTargetsRow!.AddChild(b);
        }
    }

    /// <summary>这一排按当前宽度放不放得下；放不下才缩写。</summary>
    bool NeedsShortLabels(List<string> labels)
    {
        float avail = _buffTargetsRow!.Size.X;
        if (avail <= 1f) avail = _buffButton?.Size.X ?? 300f;   // 还没排版时用按钮宽度兜底
        var probe = new Button();
        var font = probe.GetThemeFont("font");
        int fs = probe.GetThemeFontSize("font_size");
        probe.QueueFree();
        float total = 0;
        foreach (var s in labels)
            total += font.GetStringSize(s, HorizontalAlignment.Left, -1, fs).X + 32f + 6f;   // 文字 + 内边距 + 间距
        return total > avail;
    }
    /// <summary>Closes the bar after a cast when the option is on (see <see cref="QuickCastAutoClose"/>).</summary>
    void CloseAfter(QuickCastAutoClose.Click click)
    {
        if (QuickCastAutoClose.ShouldClose(Settings.Current.Interface.QuickCastAutoClose, click)) Visible = false;
    }

    public void Toggle()
    {
        if (Visible) { Visible = false; return; }
        // 打开前先按设置定好缩放与透明度：展开动画会围绕 UiScale 做 0.97 → 1 的过渡，
        // 所以不会再出现「先按默认大小显示、再跳成设定比例」。
        ApplyScale(Settings.Current.Interface.QuickCastScale);
        ApplyOpacity(Settings.Current.Interface.QuickCastOpacity);
        Visible = true;
        Session.Request("spellbook");
        Refresh();
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Visible && e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { Visible = false; GetViewport().SetInputAsHandled(); }
    }

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind == "chargen-describe")
        {
            using var dd = JsonDocument.Parse(m.Json);
            var r = dd.RootElement;
            if (r.GetProperty("kind").GetString() == "spell")
                _descriptions[r.GetProperty("id").GetInt32()] = NwnText.Strip(r.GetProperty("text").GetString() ?? "");
            return;
        }
        if (m.Kind != "spellbook" || m.Subject != Session.ControlledId) return;
        if (m.Json == _lastJson) return;
        _lastJson = m.Json;
        _doc?.Dispose();
        _doc = JsonDocument.Parse(m.Json);
        foreach (var i in _doc.RootElement.GetProperty("info").EnumerateArray())
            _info[I(i, "spell")] = new SpellMeta(
                S(i, "name"), S(i, "icon"), S(i, "school"), S(i, "range"), S(i, "components"),
                I(i, "innate"), I(i, "metamagic"), I(i, "targetType"));
        // 哪些 spell 是九剑招式（payload 的条目带 feat）：招式的悬浮卡不显示成分/超魔
        _maneuverSpells.Clear();
        _cantripsUnlimited = false;
        foreach (var cl in _doc.RootElement.GetProperty("classes").EnumerateArray())
        {
            if (!cl.TryGetProperty("levels", out var lv) || lv.ValueKind != JsonValueKind.Array) continue;
            foreach (var l in lv.EnumerateArray())
            {
                // 便利性调整：0 环无限次（payload 的 unlimited 标记）
                if (I(l, "level") == 0 && l.TryGetProperty("unlimited", out var ul) && ul.ValueKind == JsonValueKind.True) _cantripsUnlimited = true;
                if (!l.TryGetProperty("spells", out var sp) || sp.ValueKind != JsonValueKind.Array) continue;
                foreach (var s in sp.EnumerateArray())
                    if (s.TryGetProperty("feat", out var fe) && fe.TryGetInt32(out int fid) && fid > 0) _maneuverSpells.Add(I(s, "spell"));
            }
        }
        BuildTabs();
        Refresh();
    }

    static int I(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.TryGetInt32(out var n) ? n : 0;
    static string S(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";

    void BuildTabs()
    {
        foreach (var c in _classRow.GetChildren()) { _classRow.RemoveChild(c); c.QueueFree(); }
        if (_doc == null) return;
        var classes = _doc.RootElement.GetProperty("classes").EnumerateArray().ToList();
        if (classes.Count > 1)
        {
            var tabs = new PillTabs();
            foreach (var c in classes) tabs.Add(S(c, "name"));
            tabs.Select(Math.Clamp(_classIndex, 0, classes.Count - 1), notify: false);
            tabs.Changed += i => { _classIndex = i; BuildTabs(); Refresh(); };
            _classRow.AddChild(tabs);
        }
    }

    /// <summary>
    /// 诊断：把这次刷新看到的原始数据（每个招式条目的 ready/total/pool/stance）写到
    /// <c>user://quickcast-debug.txt</c>，快捷栏"该显示却空着"时可以直接看现场。
    /// </summary>
    void DumpDiagnostics(int classId, bool martialClass)
    {
        try
        {
            using var f = Godot.FileAccess.Open("user://quickcast-debug.txt", Godot.FileAccess.ModeFlags.Write);
            if (f == null) return;
            f.StoreLine($"{Time.GetDatetimeStringFromSystem()} class={classId} martial={martialClass} classes={_doc!.RootElement.GetProperty("classes").GetArrayLength()}");
            foreach (var l in Levels())
            {
                int level = I(l, "level");
                var sp = l.TryGetProperty("spells", out var s0) && s0.ValueKind == JsonValueKind.Array ? s0.EnumerateArray().ToList() : new();
                f.StoreLine($"  level={level} spells={sp.Count}");
                foreach (var s in sp)
                {
                    string pool = !s.TryGetProperty("pool", out var pv) ? "missing" : pv.ValueKind == JsonValueKind.True ? "true" : "false";
                    f.StoreLine($"    spell={I(s, "spell")} ready={I(s, "ready")} total={I(s, "total")} pool={pool} stance={(s.TryGetProperty("stance", out var st) && st.ValueKind == JsonValueKind.True)} feat={I(s, "feat")}");
                }
            }
        }
        catch { }
    }

    IEnumerable<JsonElement> Levels()
    {
        if (_doc == null) yield break;
        var classes = _doc.RootElement.GetProperty("classes").EnumerateArray().ToList();
        if (classes.Count == 0) yield break;
        var cls = classes[Math.Clamp(_classIndex, 0, classes.Count - 1)];
        foreach (var l in cls.GetProperty("levels").EnumerateArray()) yield return l;
    }

    void Refresh()
    {
        UpdateBuffLabel();
        if (_doc == null) return;
        foreach (var c in _rows.GetChildren()) { _rows.RemoveChild(c); c.QueueFree(); }
        var classes = _doc.RootElement.GetProperty("classes").EnumerateArray().ToList();
        if (classes.Count == 0) { _hint.Text = UiLanguage.T("This character can't cast spells."); return; }
        int classId = I(classes[Math.Clamp(_classIndex, 0, classes.Count - 1)], "class");
        bool martialClass = classes[Math.Clamp(_classIndex, 0, classes.Count - 1)].TryGetProperty("maneuvers", out var manEl)
                            && manEl.ValueKind == JsonValueKind.Object;
        foreach (var c in classes) Casting.ClassCasterLevels[I(c, "class")] = _classCasterLevel[I(c, "class")] = c.TryGetProperty("engineCasterLevel", out _) ? I(c, "engineCasterLevel") : I(c, "casterLevel");
        Casting.SetCasterLevel(_classCasterLevel.GetValueOrDefault(classId));

        var items = new List<(int Level, int Spell, int Meta, int Ready, int Total, int Feat, bool Active)>();
        _powers.Clear();
        foreach (var l in Levels())
        {
            int level = I(l, "level");
            foreach (var s in l.GetProperty("spells").EnumerateArray())
            {
                if (I(s, "psiFeat") > 0) _powers[I(s, "spell")] = (I(s, "psiFeat"), I(s, "psiSub"));
                // 招式里的「架势」不按招式等级摆，而是并到最上面那一行（原「戏法」位，标题改成「架势」）
                bool stance = martialClass && s.TryGetProperty("stance", out var st) && st.ValueKind == JsonValueKind.True;
                // 武术职业：快捷栏只放「准备过的」招式（架势天然算准备好）。
                // 十字军的可用性来自「本回合授予」，但列表按准备池保持稳定，没被授予的显示成暗的。
                if (martialClass && !stance)
                {
                    bool inPool = !s.TryGetProperty("pool", out var pv) || pv.ValueKind == JsonValueKind.True;
                    if (!inPool && I(s, "total") < 1) continue;
                }
                int feat = s.TryGetProperty("feat", out var fe) && fe.TryGetInt32(out int fv) ? fv : 0;
                bool active = s.TryGetProperty("activeStance", out var av) && av.ValueKind == JsonValueKind.True;
                items.Add((stance ? 0 : level, I(s, "spell"), I(s, "meta"), I(s, "ready"), I(s, "total"), feat, active));
            }
        }
        items = items.OrderBy(x => x.Level).ThenBy(x => _info.TryGetValue(x.Spell, out var mm) ? mm.Name : "").ToList();
        // 只在没法术时给一句提示；正常情况下不占这一行
        var conversions = Conversions();
        _hint.Visible = items.Count == 0 && conversions.Count == 0;
        if (_hint.Visible)
            _hint.Text = martialClass
                ? UiLanguage.T("No maneuvers prepared yet: pick some on the Prepare page of the spellbook (B); they appear here once written back.")
                : UiLanguage.T("No spells available to cast today.");
        DumpDiagnostics(classId, martialClass);

        PrefetchDescriptions();   // 一次拉全部说明，悬停时直接命中

        // 每环一段：小标题 + 该环的图标（选了具体环时只有一段）
        foreach (var group in items.GroupBy(x => x.Level))
        {
            // 每环一行：左侧是环位标签，右侧横排该环的法术
            var row = Ui.HBox(8);
            row.MouseFilter = MouseFilterEnum.Ignore;
            row.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            // 环位标识：深色小药丸 + 亮金文字，透明背景下也能看清
            var chip = new PanelContainer { CustomMinimumSize = new Vector2(44, 22), SizeFlagsVertical = SizeFlags.ShrinkCenter };
            chip.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0f, 0f, 0f, 0.65f), 4, Palette.Accent with { A = 0.45f }, 1, 7, 2));
            var label = Ui.Text(group.Key == 0 ? UiLanguage.T(martialClass ? "Stance" : "Cantrip") : UiLanguage.F("Spell level {0}", group.Key), Ui.TextStyle.Caption, Palette.AccentBright, 12);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            chip.AddChild(label);
            row.AddChild(chip);
            var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
            flow.AddThemeConstantOverride("h_separation", 6);
            flow.AddThemeConstantOverride("v_separation", 6);
            row.AddChild(flow);
            foreach (var (level, spell, meta, ready, total, feat, active) in group)
                flow.AddChild(Tile(classId, level, spell, meta, ready, total, feat, active));
            _rows.AddChild(row);
        }

        // Spontaneous conversion, after the levels: the server picks the prepared spell that goes.
        if (conversions.Count > 0)
        {
            var row = Ui.HBox(8);
            row.MouseFilter = MouseFilterEnum.Ignore;
            var chip = new PanelContainer { CustomMinimumSize = new Vector2(44, 22), SizeFlagsVertical = SizeFlags.ShrinkCenter };
            chip.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0f, 0f, 0f, 0.65f), 4, Palette.Plot with { A = 0.55f }, 1, 7, 2));
            chip.AddChild(Ui.Text(UiLanguage.T("Convert"), Ui.TextStyle.Caption, Palette.Plot.Lightened(0.25f), 12));
            row.AddChild(chip);
            var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
            flow.AddThemeConstantOverride("h_separation", 6);
            flow.AddThemeConstantOverride("v_separation", 6);
            row.AddChild(flow);
            foreach (var (spell, uses) in conversions)
                flow.AddChild(Tile(classId, -1, spell, 0, uses, uses, spontaneous: true));   // -1: never an unlimited cantrip
            _rows.AddChild(row);
        }

        // 武术职业：「恢复招式」摆在最后一环下面那一行（那一行只是功能位，不是真的 N+1 环）
        // 贤者之剑（235）：恢复是「点已消耗的招式 → 6 秒冥想恢复那一招」，不需要额外的恢复按钮
        if (martialClass && classId != 235 && manEl.TryGetProperty("recoverFeat", out var rf) && rf.TryGetInt32(out int recoverFeat) && recoverFeat > 0)
        {
            bool recovering = manEl.TryGetProperty("recovering", out var rcv) && rcv.ValueKind == JsonValueKind.True;
            var fnRow = Ui.HBox(8);
            fnRow.MouseFilter = MouseFilterEnum.Ignore;
            fnRow.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var chip = new PanelContainer { CustomMinimumSize = new Vector2(44, 22), SizeFlagsVertical = SizeFlags.ShrinkCenter };
            chip.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0f, 0f, 0f, 0.65f), 4, Palette.LineStrong, 1, 7, 2));
            var chipText = Ui.Text(UiLanguage.T("Feature"), Ui.TextStyle.Caption, Palette.TextMuted, 12);
            chipText.HorizontalAlignment = HorizontalAlignment.Center;
            chip.AddChild(chipText);
            fnRow.AddChild(chip);
            // 走服务端的恢复请求（带脱战倒计时去重），不要直接 use-feat
            var btn = Ui.Button(UiLanguage.T(recovering ? "Recovering…" : "Recover maneuvers"),
                () => Session.Request("recover-maneuver", new { @class = classId, spell = 0 }));
            btn.TooltipText = recovering
                ? UiLanguage.T("Recovering the whole round: no maneuvers can be used for these few seconds; when it ends the expended ones return.")
                : UiLanguage.T("Full-round recovery: costs a round of actions and restores all expended maneuvers (in combat you can click an expended maneuver to recover it alone).");
            btn.Disabled = recovering;
            btn.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            fnRow.AddChild(btn);
            _rows.AddChild(Ui.Pad(fnRow, 0, 6, 0, 0));
        }
    }

    /// <summary>What the chosen class can convert its prepared spells into (spell, how many could go).</summary>
    List<(int Spell, int Uses)> Conversions()
    {
        var classes = _doc!.RootElement.GetProperty("classes").EnumerateArray().ToList();
        if (classes.Count == 0) return [];
        return classes[Math.Clamp(_classIndex, 0, classes.Count - 1)].TryGetProperty("spontaneous", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Select(s => (I(s, "spell"), I(s, "ready"))).ToList() : [];
    }

    /// <summary>说明文本来自服务器的 chargen-describe（游戏内也有效）；打开时预取整本书，悬停即命中。</summary>
    string Describe(int spell)
    {
        if (_descriptions.TryGetValue(spell, out var text)) return text;
        Session.Request("chargen-describe", new { kind = "spell", id = spell });
        return "";
    }

    void PrefetchDescriptions()
    {
        foreach (var spell in _info.Keys)
            if (!_descriptions.ContainsKey(spell))
                Session.Request("chargen-describe", new { kind = "spell", id = spell });
    }

    static readonly (int Bit, string Name)[] MetaBits =
    {
        (1, "Empower"), (2, "Extend"), (4, "Maximize"), (8, "Quicken"), (16, "Silent"), (32, "Still"),
    };

    static string RangeText(string r) => r.ToUpperInvariant() switch
    {
        "P" => UiLanguage.T("Self"),
        "T" => UiLanguage.T("Touch"),
        "S" => UiLanguage.T("Close range (8 m)"),
        "M" => UiLanguage.T("Medium range (20 m)"),
        "L" => UiLanguage.T("Long range (40 m)"),
        "I" => UiLanguage.T("Unlimited"),
        _ => r,
    };

    static string ComponentsText(string c) =>
        c.Length == 0 ? UiLanguage.T("None") : string.Join(UiLanguage.T(", "), c.Select(ch => ch == 'V' ? UiLanguage.T("Verbal") : ch == 'S' ? UiLanguage.T("Somatic") : ch.ToString()));

    static string TargetsText(int t)
    {
        if (t is 0 or 1) return UiLanguage.T("Self");
        var parts = new List<string>();
        if ((t & 1) != 0) parts.Add(UiLanguage.T("Self"));
        if ((t & 2) != 0) parts.Add(UiLanguage.T("Creature"));
        if ((t & 4) != 0) parts.Add(UiLanguage.T("Area"));
        if ((t & 8) != 0) parts.Add(UiLanguage.T("Item"));
        if ((t & 16) != 0) parts.Add(UiLanguage.T("Door"));
        if ((t & 32) != 0) parts.Add(UiLanguage.T("Placeable"));
        if ((t & 64) != 0) parts.Add(UiLanguage.T("Trigger"));
        return parts.Count > 0 ? string.Join("、", parts) : "—";
    }

    /// <summary>简化提示：只显示名字本身，不加外框（用描边保证在亮背景上也看得清）。</summary>
    static Control SimpleTip(string name)
    {
        var label = Ui.Text(name, Ui.TextStyle.Caption, Palette.Text, 12);
        label.MouseFilter = MouseFilterEnum.Ignore;
        label.AddThemeConstantOverride("outline_size", 4);
        label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.9f));
        return label;
    }

    /// <summary>悬停时的详细法术卡：图标、名字、学派/环、射程成分目标超魔、说明。
    /// 九剑招式（feat 驱动）不显示成分/超魔 —— 那些列对招式没意义。</summary>
    Control SpellCard(int spell, int level, int ready, int total)
    {
        var m = _info.GetValueOrDefault(spell);
        if (m == null) return Tip.Card(UiLanguage.F("Spell {0}", spell));

        bool maneuver = _maneuverSpells.Contains(spell);
        // 招式完全不显示射程/成分/目标/超魔：spells.2da 那些列是 PRC 内部法术行的值，
        // 与招式真实数值无关（例：影跃在 spells.2da 写着「远距 40 米」，实际是 50 英尺，写在说明里）。
        var rows = new List<(string Label, string Value, Color? Color)>();
        if (!maneuver)
        {
            rows.Add((UiLanguage.T("Range"), RangeText(m.Range), null));
            rows.Add((UiLanguage.T("Components"), ComponentsText(m.Components), null));
            rows.Add((UiLanguage.T("Target"), TargetsText(m.TargetType), null));
            var metas = MetaBits.Where(x => (m.Metamagic & x.Bit) != 0).Select(x => x.Name).ToList();
            if (metas.Count > 0) rows.Add((UiLanguage.T("Metamagic"), string.Join(UiLanguage.T(", "), metas), null));
        }

        string sub = (m.Innate == 0 ? UiLanguage.T("Cantrip") : UiLanguage.F("Spell level {0}", m.Innate)) + (m.School.Length > 0 ? " · " + m.School : "");
        string body = Describe(spell);
        return Tip.Card(m.Name, sub, body, GameIcon(m.Icon), rows, width: 320);
    }

    /// <summary>The shown class's PRC8 psionic powers: the feat (and radial choice) that manifests each.</summary>
    readonly Dictionary<int, (int Feat, int Sub)> _powers = new();

    Control Tile(int classId, int level, int spell, int meta, int ready, int total, int feat = 0, bool active = false, bool spontaneous = false)
    {
        var meta0 = _info.GetValueOrDefault(spell) ?? new SpellMeta(UiLanguage.F("Spell {0}", spell), "", "", "", "", 0, 0, 0);
        string name = meta0.Name, icon = meta0.Icon;
        bool usable = ready > 0;
        var b = new CastTile
        {
            CustomMinimumSize = new Vector2(40, 40), ClipContents = false,   // 不裁切，超魔标识才能完整显示
            MouseDefaultCursorShape = CursorShape.PointingHand, FocusMode = FocusModeEnum.None,
        };
        // 招式（九剑）走 use-feat：引擎施放 feat.SPELLID；普通法术才是 cast-spell
        bool power = _powers.TryGetValue(spell, out var by);
        b.Drag = usable
            ? power ? new Godot.Collections.Dictionary { ["kind"] = "feat", ["id"] = by.Feat, ["feat"] = by.Feat, ["sub"] = by.Sub }
            : feat > 0
                ? new Godot.Collections.Dictionary { ["kind"] = "feat", ["id"] = feat, ["feat"] = feat }
                : new Godot.Collections.Dictionary { ["kind"] = "spell", ["spell"] = spell, ["class"] = classId, ["meta"] = meta }
            : null;
        b.DragIcon = GameIcon(icon);
        b.Tip = Settings.Current.Interface.QuickCastTip switch
        {
            1 => () => SimpleTip(name.Length > 0 ? name : UiLanguage.F("Spell {0}", spell)),
            2 => null,
            _ => () => SpellCard(spell, level, ready, total),
        };

        var bg = new Panel { AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore };
        // 当前激活的架势：亮金边框 + 淡金底，和普通格子区分开
        var normal = active
            ? Styles.Box(new Color(0.98f, 0.82f, 0.42f, 0.22f), 5, Palette.AccentBright, 2, 0)
            : Styles.Box(new Color(0, 0, 0, 0f), 5, usable ? Palette.LineStrong : Palette.Line, 1, 0);
        var hover = Styles.Box(new Color(0.10f, 0.10f, 0.13f, 0.45f), 5, Palette.Accent, 1, 0);
        bg.AddThemeStyleboxOverride("panel", normal);
        b.MouseEntered += () => bg.AddThemeStyleboxOverride("panel", hover);
        b.MouseExited += () => bg.AddThemeStyleboxOverride("panel", normal);
        b.AddChild(bg);

        if (FittedIcon(icon) is { } tex)
            b.AddChild(new TextureRect
            {
                Texture = tex, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                // 放大到超出格子再裁掉：法术图标四周的透明留白会被切掉，图案才占满格子
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                AnchorRight = 1, AnchorBottom = 1, OffsetLeft = 2, OffsetTop = 2, OffsetRight = -2, OffsetBottom = -2,
                MouseFilter = MouseFilterEnum.Ignore,
                Modulate = usable ? Colors.White : new Color(0.45f, 0.45f, 0.5f, 0.85f),
            });

        var label = Ui.Text(name.Length > 0 ? name : UiLanguage.F("Spell {0}", spell), Ui.TextStyle.Caption,
            usable ? Palette.Text : Palette.TextMuted, 10);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.ClipText = true;
        label.CustomMinimumSize = new Vector2(52, 0);
        label.MaxLinesVisible = 1;
        label.MouseFilter = MouseFilterEnum.Ignore;

        // 超魔标识（左上角），风格同法术书
        if (meta != 0)
        {
            var shortNames = string.Join("", MetaBits.Where(x => (meta & x.Bit) != 0).Select(x => x.Name[..1]));
            var badge = Chip.Create(shortNames, Palette.Magic, solid: true, fontSize: 9);
            badge.MouseFilter = MouseFilterEnum.Ignore;
            badge.OffsetLeft = -4; badge.OffsetTop = -4;
            b.AddChild(badge);
        }

        bool cantripInf = _cantripsUnlimited && level == 0 && meta == 0;
        var count = Ui.Text(cantripInf ? "∞" : total > 1 ? ready.ToString() : "", Ui.TextStyle.Caption, usable ? Palette.AccentBright : Palette.TextMuted, 10);
        count.AnchorLeft = count.AnchorRight = 1;
        count.AnchorTop = count.AnchorBottom = 1;
        count.OffsetLeft = -16; count.OffsetTop = -14; count.OffsetRight = -1; count.OffsetBottom = 0;
        count.MouseFilter = MouseFilterEnum.Ignore;
        b.AddChild(count);

        // 当前激活的架势：最后一个加，保证压在图标上面（否则会被图标盖住看不见）。
        // 放右上角，带深色底，图标上也能看清。
        if (active)
        {
            var tag = Chip.Create(UiLanguage.T("Stance"), Palette.AccentBright, solid: true, fontSize: 9);
            tag.MouseFilter = MouseFilterEnum.Ignore;
            tag.AnchorLeft = tag.AnchorRight = 1; tag.AnchorTop = 0; tag.AnchorBottom = 0;
            tag.GrowHorizontal = GrowDirection.Begin;
            tag.OffsetRight = 1; tag.OffsetTop = 1;
            b.AddChild(tag);
        }

        // 点击：能用就施放；已消耗的招式（贤者之剑/战刃）点一下开始恢复这一招
        b.Clicked = () =>
        {
            if (usable)
            {
                if (power) Casting.CastByFeat(by.Feat, by.Sub, spell);
                else if (feat > 0) Casting.UseFeat(feat); else Casting.Cast(spell, classId, meta, spontaneous);
                CloseAfter(feat > 0 ? QuickCastAutoClose.Click.Feat : QuickCastAutoClose.Click.Spell);
                return;
            }
            if (feat > 0 && total > 0) Session.Request("recover-maneuver", new { @class = classId, spell });
        };

        var cell = Ui.VBox(2);
        cell.MouseFilter = MouseFilterEnum.Ignore;
        cell.AddChild(b);
        if (Settings.Current.Interface.QuickCastNames) cell.AddChild(label);
        return cell;
    }
}

/// <summary>快捷施法的格子：点一下施放，拖出去可以放到动作条上。</summary>
public partial class CastTile : Control
{
    public Func<Control?>? Tip;
    public override GodotObject? _MakeCustomTooltip(string forText) => Tip?.Invoke();
    public Godot.Collections.Dictionary? Drag;
    public Texture2D? DragIcon;
    public Action? Clicked;
    bool _down;

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { ButtonIndex: MouseButton.Left } mb) return;
        if (mb.Pressed) _down = true;
        else if (_down) { _down = false; if (!GetViewport().GuiIsDragging()) Clicked?.Invoke(); }
        AcceptEvent();
    }

    public override Variant _GetDragData(Vector2 atPosition)
    {
        _down = false;
        if (Drag == null) return default;
        var preview = new TextureRect
        {
            Texture = DragIcon, CustomMinimumSize = new Vector2(44, 44), Size = new Vector2(44, 44),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Modulate = new Color(1, 1, 1, 0.85f), Position = new Vector2(-22, -22),
        };
        var holder = new Control();
        holder.AddChild(preview);
        SetDragPreview(holder);
        return Drag;
    }
}

/// <summary>标题栏里的缩放手柄：按住拖动把位移交给窗口。画两条斜线。</summary>
public partial class ResizeHandle : Control
{
    /// <summary>要调整大小的窗口。</summary>
    public Control? Target;
    public Action? Done;
    Vector2 _startSize, _startMouse;
    bool _down;

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } mb)
        {
            if (mb.Pressed)
            {
                _down = true;
                _startMouse = mb.GlobalPosition;
                _startSize = Target?.Size ?? Vector2.Zero;
            }
            else if (_down) { _down = false; Done?.Invoke(); }
            AcceptEvent();
        }
        else if (e is InputEventMouseMotion mm && _down && Target != null)
        {
            // 按「起点 + 总位移」算，不做逐帧累加，鼠标走到哪尺寸就到哪
            var by = mm.GlobalPosition - _startMouse;
            if (Target is UiTheme.Window zoomed) by /= zoomed.UiScale;   // a window drawn larger moves its corner further per pixel of size
            var size = _startSize + by;
            if (Target is UiTheme.Window w)
                size = new Vector2(
                    Math.Clamp(size.X, w.MinSize.X, w.MaxSize.X),
                    Math.Clamp(size.Y, w.MinSize.Y, w.MaxSize.Y));
            Target.Size = size;
            Target.CustomMinimumSize = size;
            AcceptEvent();
        }
    }

    bool _hover;

    public override void _Ready()
    {
        MouseEntered += () => { _hover = true; QueueRedraw(); };
        MouseExited += () => { _hover = false; QueueRedraw(); };
    }

    public override void _Draw()
    {
        // 平时暗淡，鼠标放上去提亮
        float a = _hover ? 0.95f : 0.35f;
        var c = new Color(Palette.AccentBright.R, Palette.AccentBright.G, Palette.AccentBright.B, a);
        var s = Size;
        float w = _hover ? 2f : 1.4f;
        DrawLine(new Vector2(s.X - 16, s.Y - 4), new Vector2(s.X - 4, s.Y - 16), c, w);
        DrawLine(new Vector2(s.X - 10, s.Y - 4), new Vector2(s.X - 4, s.Y - 10), c, w);
    }
}
