using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.CharGen;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// The spellbook (B). Class tabs; spells as icon tiles grouped by level with uses left and metamagic
/// marks; a detail pane (school, range, components, description). Click a spell to cast it, drag it
/// to the action bar (drag data {"kind":"spell","spell":id,"class":cls}) or right-click to add it to
/// the quickbar. Classes that prepare spells have a Prepare view: their slots per level and the
/// spells they can put in them ("spell-memorize"); prepared spells are ready after resting.
/// </summary>
public partial class SpellbookPanel : UiTheme.Window
{
    public ClientSession Session = null!;
    public SpellCasting Casting = null!;
    public Action<int, int>? AddToQuickbar;

    sealed record SpellMeta(int Spell, string Name, string Icon, string Range, string School, string Components, int Innate, int Metamagic, int TargetType, bool Hostile);

    readonly Dictionary<int, SpellMeta> _info = new();
    readonly Dictionary<int, string> _descriptions = new();
    // 招式：spell（真实效果）↔ feat 的互相映射，取说明/施放时要用
    readonly Dictionary<int, int> _maneuverFeat = new();
    readonly Dictionary<int, int> _maneuverSpellByFeat = new();
    readonly Dictionary<string, Texture2D?> _icons = new();
    JsonDocument? _doc;
    string _lastJson = "";
    int _classIndex, _levelFilter = -1, _meta, _metaFlags;
    /// <summary>The metamagic ticked for preparing (several can go on one spell; the choices that exclude each other share a group).</summary>
    readonly List<(int Meta, string Group, int Flags, int Levels)> _picks = new();
    /// <summary>What the server called each metamagic value it sent (a value can be several metamagic together).</summary>
    readonly Dictionary<int, string> _metaNames = new();
    bool _prepare;
    List<int> _levelIds = new();
    bool _modeChosen;
    (int Spell, int Class, int Meta) _selected = (-1, -1, 0);

    PillTabs _classTabs = null!, _levelTabs = null!, _modeTabs = null!;
    HBoxContainer _classInfo = null!;
    HFlowContainer _metaRow = null!;   // wraps: Heighten +1…+9 and the rest are many buttons
    VBoxContainer _list = null!, _detail = null!;
    ScrollContainer _scroll = null!;
    Label _hint = null!;

    static readonly (int Bit, string Name, string Short)[] MetaNames =
    {
        (1, "Empower", "E"), (2, "Extend", "X"), (4, "Maximize", "M"), (8, "Quickened", "Q"), (16, "Silent", "Si"), (32, "Stilled", "St"),
    };

    public static SpellbookPanel Create(ClientSession session, SpellCasting casting)
    {
        var p = Create<SpellbookPanel>("Spellbook", new Vector2(960, 650));
        p.Session = session;
        p.Casting = casting;
        p.OffsetLeft = 40; p.OffsetTop = 70;
        return p;
    }

    public override void _Ready()
    {
        // The HUD is a CanvasLayer, which stops the root window's theme reaching its windows.
        Theme = GameTheme.Theme;
        // Class tabs (several casting classes only).
        _classTabs = new PillTabs { Visible = false };
        _classTabs.Changed += i => { _classIndex = i; _levelFilter = -1; Render(); };
        Body.AddChild(_classTabs);

        var main = Ui.HBox(16);
        main.SizeFlagsVertical = SizeFlags.ExpandFill;
        Body.AddChild(main);

        var left = Ui.VBox(10);
        left.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        main.AddChild(left);
        // Class line, with the cast / prepare switch at its right.
        var classRow = Ui.HBox(10);
        left.AddChild(classRow);
        _classInfo = Ui.HBox(10);
        _classInfo.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        classRow.AddChild(_classInfo);
        _modeTabs = new PillTabs();
        _modeTabs.Add("Cast", "Your spells for today: click to cast, drag to the action bar");
        _modeTabs.Add("Prepare", "Choose the spells to prepare; they are ready after you rest");
        _modeTabs.Changed += i => { _prepare = i == 1; _modeChosen = true; Render(); };
        classRow.AddChild(_modeTabs);
        _levelTabs = new PillTabs();
        _levelTabs.Changed += i => { _levelFilter = i <= 0 || i > _levelIds.Count ? -1 : _levelIds[i - 1]; Render(); };
        left.AddChild(_levelTabs);
        _metaRow = new HFlowContainer();
        _metaRow.AddThemeConstantOverride("h_separation", 6);
        _metaRow.AddThemeConstantOverride("v_separation", 4);
        left.AddChild(_metaRow);
        var well = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        well.AddThemeStyleboxOverride("panel", Styles.Inset(12));
        left.AddChild(well);
        _scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        well.AddChild(_scroll);
        _list = Ui.VBox(14);
        _list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _scroll.AddChild(_list);
        _hint = Ui.Text("", Ui.TextStyle.Caption);
        _hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hint.CustomMinimumSize = new Vector2(400, 0);
        left.AddChild(_hint);

        var pane = new PanelContainer { CustomMinimumSize = new Vector2(300, 0) };
        pane.AddThemeStyleboxOverride("panel", Styles.Card(16));
        main.AddChild(pane);
        _detail = Ui.VBox(10);
        pane.AddChild(_detail);

        Session.NotifyReceived += OnNotify;
        RenderDetail();
    }

    public void Toggle()
    {
        if (Visible) { Close(); return; }
        Visible = true;
        Session.Request("spellbook");
    }

    /// <summary>Capture runs: switches to the Prepare view.</summary>
    public void CaptureOpenPicker()
    {
        _modeTabs.Select(1);
    }

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind == "chargen-describe")
        {
            using var dd = JsonDocument.Parse(m.Json);
            var r = dd.RootElement;
            string kind = r.GetProperty("kind").GetString() ?? "";
            int id = r.GetProperty("id").GetInt32();
            string text = NwnText.Strip(r.GetProperty("text").GetString() ?? "");
            // 招式的说明在 feat 的 DESCRIPTION 上（PRC 把 spells.2da 的说明列挪作它用），
            // 所以按 feat 取回来时要记到对应招式的 spell 键下
            int key = kind == "feat" && _maneuverSpellByFeat.TryGetValue(id, out int sp) ? sp : -1;
            if (key >= 0) _descriptions[key] = text;
            else if (kind == "spell") _descriptions[id] = text;
            else return;
            if (_selected.Spell == (key >= 0 ? key : id)) RenderDetail();
            return;
        }
        if (m.Kind == "spellbook-error" && m.Subject == Session.ControlledId)
        {
            using var e = JsonDocument.Parse(m.Json);
            _hint.Text = e.RootElement.GetProperty("message").GetString();
            _hint.AddThemeColorOverride("font_color", Palette.Danger);
            return;
        }
        if (m.Kind != "spellbook" || m.Subject != Session.ControlledId) return;
        if (m.Json == _lastJson) return;
        _lastJson = m.Json;
        _doc?.Dispose();
        _doc = JsonDocument.Parse(m.Json);
        var d = _doc.RootElement;
        // 招式 spell ↔ feat 映射（取说明、快捷键路由都要用）
        _maneuverFeat.Clear();
        _maneuverSpellByFeat.Clear();
        foreach (var cl in d.GetProperty("classes").EnumerateArray())
        {
            if (!cl.TryGetProperty("levels", out var lv) || lv.ValueKind != JsonValueKind.Array) continue;
            foreach (var l in lv.EnumerateArray())
            {
                if (!l.TryGetProperty("spells", out var sp) || sp.ValueKind != JsonValueKind.Array) continue;
                foreach (var s in sp.EnumerateArray())
                {
                    if (!s.TryGetProperty("feat", out var fe) || !fe.TryGetInt32(out int fid) || fid <= 0) continue;
                    int sid = I(s, "spell");
                    _maneuverFeat[sid] = fid;
                    _maneuverSpellByFeat[fid] = sid;
                }
            }
        }
        try
        {
            using var dbg = Godot.FileAccess.Open("user://spellbook-debug.json", Godot.FileAccess.ModeFlags.Write);
            dbg?.StoreString(m.Json);
            // 每次打开追加一行现场快照，便于对比“准备前后”变了什么
            using var log = Godot.FileAccess.Open("user://sb-dumps.txt", Godot.FileAccess.ModeFlags.ReadWrite);
            if (log != null)
            {
                log.SeekEnd();
                var clsDump = "";
                if (_doc != null)
                    foreach (var cl in _doc.RootElement.GetProperty("classes").EnumerateArray())
                        clsDump += $"[{S(cl, "name")}] " + (cl.TryGetProperty("prcSample", out var ps) ? ps.GetString() : "") + "\n";
                log.StoreString($"===== {Time.GetDatetimeStringFromSystem()} =====\n{clsDump}");
            }
        }
        catch { }
        foreach (var i in d.GetProperty("info").EnumerateArray())
        {
            int id = i.GetProperty("spell").GetInt32();
            var meta = new SpellMeta(id, NwnText.Strip(S(i, "name")), S(i, "icon"), S(i, "range"), S(i, "school"), S(i, "components"),
                I(i, "innate", -1), I(i, "metamagic"), I(i, "targetType"), i.TryGetProperty("hostile", out var h) && h.ValueKind == JsonValueKind.True);
            _info[id] = meta;
            Casting.Info[id] = new SpellInfo(id, meta.Name, meta.Icon, meta.TargetType, meta.Hostile);
        }
        // Class tabs (kept when the same classes come back).
        var classes = d.GetProperty("classes").EnumerateArray().ToList();
        if (_classTabs.Count != classes.Count)
        {
            _classTabs.Clear();
            foreach (var c in classes) _classTabs.Add(NwnText.Strip(S(c, "name")));
            _classIndex = Math.Clamp(_classIndex, 0, Math.Max(0, classes.Count - 1));
            if (classes.Count > 0) _classTabs.Select(_classIndex, notify: false);
        }
        _classTabs.Visible = classes.Count > 1;
        Render();
        // Keep the window its designed size (content scrolls inside it).
        Size = CustomMinimumSize;
    }

    static string S(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static int I(JsonElement e, string name, int fallback = 0) => e.TryGetProperty(name, out var v) && v.TryGetInt32(out int i) ? i : fallback;

    Texture2D? GameIcon(string resref)
    {
        if (resref.Length == 0) return null;
        if (_icons.TryGetValue(resref, out var t)) return t;
        return _icons[resref] = ChargenModel.Icon(Session.Content, resref);
    }

    string MetaList(int bits) => _metaNames.TryGetValue(bits, out var named) && named.Length > 0
        ? string.Join(", ", named.Split('、').Select(UiLanguage.T))
        : string.Join(", ", MetaNames.Where(x => (bits & x.Bit) != 0).Select(x => UiLanguage.T(x.Name)));

    static string LevelName(int level) => level == 0 ? UiLanguage.T("Cantrips") : UiLanguage.F("Level {0}", level);

    // ------------------------------------------------------------------ rendering

    void Render()
    {
        if (!IsInsideTree()) return;
        foreach (var c in _list.GetChildren()) { _list.RemoveChild(c); c.QueueFree(); }
        foreach (var c in _classInfo.GetChildren()) { _classInfo.RemoveChild(c); c.QueueFree(); }
        foreach (var c in _metaRow.GetChildren()) { _metaRow.RemoveChild(c); c.QueueFree(); }
        _hint.RemoveThemeColorOverride("font_color");
        var classes = _doc?.RootElement.GetProperty("classes").EnumerateArray().ToList() ?? new();
        if (classes.Count == 0)
        {
            _levelTabs.Visible = _modeTabs.Visible = false;
            var empty = Ui.VBox(10);
            empty.AddChild(Icons.Rect("spellbook", 56, Palette.TextMuted with { A = 0.5f }));
            var t = Ui.Text(_doc == null ? "Opening your spellbook…" : "This character casts no spells.", Ui.TextStyle.Secondary);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            empty.AddChild(t);
            _list.AddChild(Ui.Pad(empty, 0, 60, 0, 0));
            _hint.Text = "";
            return;
        }
        var cls = classes[Math.Clamp(_classIndex, 0, classes.Count - 1)];
        int classId = I(cls, "class");
        bool memorizes = cls.TryGetProperty("memorizes", out var mz) && mz.ValueKind == JsonValueKind.True;
        bool hasManeuvers = cls.TryGetProperty("maneuvers", out var man) && man.ValueKind == JsonValueKind.Object;
        if (!memorizes && !hasManeuvers && _prepare) _prepare = false;
        // A prepared caster with nothing prepared starts in the Prepare view.
        if (memorizes && !_modeChosen && cls.GetProperty("levels").EnumerateArray().All(l => l.GetProperty("spells").GetArrayLength() == 0)) _prepare = true;
        _modeTabs.Visible = memorizes || hasManeuvers;
        _modeTabs.Select(_prepare ? 1 : 0, notify: false);

        // Class line: icon, name and level, caster level, casting ability.
        if (GameIcon(S(cls, "icon")) is { } ci)
            _classInfo.AddChild(new TextureRect { Texture = ci, CustomMinimumSize = new Vector2(30, 30), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered });
        _classInfo.AddChild(Ui.Text($"{NwnText.Strip(S(cls, "name"))} {I(cls, "level")}", Ui.TextStyle.Title));
        if (hasManeuvers)
        {
            int km = I(man, "knownCount"), kmax = I(man, "knownMax"), sm = I(man, "stanceCount"), smax = I(man, "stanceMax");
            int rm = I(man, "readiedCount"), rmax = I(man, "readiedMax");
            bool crus = man.TryGetProperty("crusader", out var crv) && crv.ValueKind == JsonValueKind.True;
            int gm = crus && man.TryGetProperty("granted", out var gv) && gv.ValueKind == JsonValueKind.Array ? gv.GetArrayLength() : 0;
            int gmax = I(man, "grantedMax");
            _classInfo.AddChild(Chip.Create(UiLanguage.F("Initiator level {0}", I(man, "initiatorLevel")), Palette.Magic, tooltip: UiLanguage.T("Initiator level: class levels + sword prestige levels + half the other levels")));
            _classInfo.AddChild(Chip.Create(UiLanguage.F("Maneuvers known {0}/{1}", km, kmax), km < kmax ? Palette.Magic : Palette.TextSecondary, tooltip: UiLanguage.T("Maneuvers learned / most this class level allows (maneuvers are learned on PRC's level-up screen)")));
            if (crus)
            {
                _classInfo.AddChild(Chip.Create(UiLanguage.F("Granted this turn {0}/{1}", gm, gmax), gm > 0 ? Palette.Magic : Palette.TextSecondary, tooltip: UiLanguage.T("A crusader is granted maneuvers from the readied list at random every turn; only the granted ones can be used")));
                _classInfo.AddChild(Chip.Create(UiLanguage.F("Readied pool {0}/{1}", rm, rmax), Palette.TextSecondary, tooltip: UiLanguage.T("Granted maneuvers are drawn from this list; change it on the Prepare page")));
            }
            else
            {
                _classInfo.AddChild(Chip.Create(UiLanguage.F("Readied {0}/{1}", rm, rmax), rm > 0 ? Palette.Magic : Palette.TextSecondary, tooltip: UiLanguage.T("Only readied maneuvers can be used; a used one becomes expended")));
            }
            _classInfo.AddChild(Chip.Create(UiLanguage.F("Stances {0}/{1}", sm, smax), Palette.TextSecondary, tooltip: UiLanguage.T("A stance is ready as soon as it is learned; it needs no preparation")));
        }
        else
        {
            _classInfo.AddChild(Chip.Create(UiLanguage.F("Caster level {0}", I(cls, "casterLevel")), Palette.Magic));
            if (S(cls, "ability") is { Length: > 0 } ab) _classInfo.AddChild(Chip.Create(ab, Palette.TextSecondary, tooltip: UiLanguage.F("This class's spells depend on {0}", ab)));
            _classInfo.AddChild(Chip.Create(memorizes ? UiLanguage.T("Prepared casting") : UiLanguage.T("Spontaneous casting"), Palette.TextSecondary,
                tooltip: memorizes ? UiLanguage.T("Prepare spells in advance; each spell slot casts once after rest.") : UiLanguage.T("Spend a slot of the same level to cast any known spell.")));
        }

        var levels = cls.GetProperty("levels").EnumerateArray().ToList();
        _levelTabs.Clear();
        if (hasManeuvers)
        {
            // 招式的「环」= 招式等级 1–9；level 0 那一组是准备槽位，不做页签
            var ringLevels = levels.Where(l => I(l, "level") > 0).ToList();
            _levelTabs.Add(UiLanguage.T("All"));
            foreach (var l in ringLevels) _levelTabs.Add(UiLanguage.F("Level {0}", I(l, "level")));
            _levelTabs.Visible = ringLevels.Count > 1;
            int ti = _levelFilter < 0 ? 0 : ringLevels.FindIndex(l => I(l, "level") == _levelFilter) + 1;
            if (ti <= 0) { _levelFilter = -1; ti = 0; }
            _levelTabs.Select(ti, notify: false);
            _levelIds = ringLevels.Select(l => I(l, "level")).ToList();
        }
        else
        {
            _levelTabs.Add("All");
            foreach (var l in levels) _levelTabs.Add(I(l, "level") == 0 ? UiLanguage.T("Cantrips") : Ordinal(I(l, "level")));
            _levelTabs.Visible = levels.Count > 1;
            int tabIndex = _levelFilter < 0 ? 0 : levels.FindIndex(l => I(l, "level") == _levelFilter) + 1;
            if (tabIndex <= 0) { _levelFilter = -1; tabIndex = 0; }
            _levelTabs.Select(tabIndex, notify: false);
            // Level tab indexes map to the levels list order.
            _levelIds = levels.Select(l => I(l, "level")).ToList();
        }

        if (hasManeuvers)
        {
            // 切职业/切页签时，如果当前选中的东西不属于这一页，清掉右侧详情卡，避免残留别的法术
            var pageSpells = new HashSet<int>();
            foreach (var l in levels)
            {
                if (l.TryGetProperty("spells", out var sp) && sp.ValueKind == JsonValueKind.Array)
                    foreach (var e in sp.EnumerateArray()) pageSpells.Add(I(e, "spell"));
                if (l.TryGetProperty("available", out var av) && av.ValueKind == JsonValueKind.Array)
                    foreach (var e in av.EnumerateArray()) if (e.TryGetInt32(out int id)) pageSpells.Add(id);
            }
            if (_selected.Spell >= 0 && !pageSpells.Contains(_selected.Spell))
            {
                _selected = (-1, -1, 0);
                RenderDetail();
            }
            if (_prepare) RenderManeuverPrepare(man, classId, levels);
            else RenderManeuverCast(man, classId, levels);
        }
        else if (_prepare) RenderPrepare(cls, classId, levels);
        else RenderCast(classId, memorizes, levels);
    }

    static readonly string[] DisciplineNames =
        ["", UiLanguage.T("Desert Wind"), UiLanguage.T("Devoted Spirit"), UiLanguage.T("Diamond Mind"), UiLanguage.T("Iron Heart"), UiLanguage.T("Setting Sun"), UiLanguage.T("Shadow Hand"), UiLanguage.T("Stone Dragon"), UiLanguage.T("Tiger Claw"), UiLanguage.T("White Raven")];

    static string DisciplineName(int mask)
    {
        for (int i = 1; i <= 9; i++)
            if ((mask & (1 << (i - 1))) != 0) return DisciplineNames[i];
        return "";
    }

    static string ManeuverTypeName(int type) => type switch
    {
        1 => UiLanguage.T("Stance"), 2 => UiLanguage.T("Strike"), 3 => UiLanguage.T("Counter"), 4 => UiLanguage.T("Boost"), _ => UiLanguage.T("Other"),
    };

    /// <summary>招式射程：spells.2da 的 Range 字母（PRC 的 <c>_ManeuverRangeCheck</c> 用它）。</summary>
    static string ManeuverRangeText(string r) => r.ToUpperInvariant() switch
    {
        "P" => "Yourself", "T" => UiLanguage.T("Touch"), "S" => UiLanguage.T("Close"), "M" => UiLanguage.T("Medium"), "L" => UiLanguage.T("Long"), "I" => UiLanguage.T("Unlimited"), _ => r,
    };

    // 准备草稿：按准备顺序排的真实效果 spell id。服务端 payload 变化（含自己提交后）时同步回来。
    readonly List<int> _maneuverPlan = new();
    string _maneuverPlanKey = "";

    void SyncManeuverPlan(JsonElement man, int classId)
    {
        string key = $"{classId}|{_lastJson.Length}|{_lastJson.GetHashCode()}";
        if (key == _maneuverPlanKey) return;
        _maneuverPlanKey = key;
        _maneuverPlan.Clear();
        if (man.TryGetProperty("readied", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var e in arr.EnumerateArray()) if (e.TryGetInt32(out int v)) _maneuverPlan.Add(v);
    }

    Control ManeuverSectionHeader(string title, string caption)
    {
        var head = Ui.HBox(10);
        var t = Ui.Text(title, Ui.TextStyle.Caption, Palette.AccentDim.Lightened(0.3f));
        t.AddThemeFontOverride("font", Fonts.UiBold);
        head.AddChild(t);
        head.AddChild(new Divider { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, Fade = Divider.FadeMode.End, Color = Palette.LineStrong });
        if (caption.Length > 0) head.AddChild(Ui.Text(caption, Ui.TextStyle.Caption, Palette.TextMuted));
        return head;
    }

    /// <summary>一个招式图标：等级角标 + 名字；<paramref name="state"/> 决定边框和暗色。</summary>
    Control ManeuverTile(JsonElement row, string state, string badge, Action onClick, string footer, int classId = 0)
    {
        int level = I(row, "level");
        int rowSpell = I(row, "spell");
        string name = NwnText.Strip(S(row, "name")), icon = S(row, "icon");
        bool bright = state != "off";
        var tile = new SpellTileControl { Name = "SpellTile", CustomMinimumSize = new Vector2(58, 72), MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand };
        var normal = Styles.Box(state == "on" ? new Color(0.2f, 0.17f, 0.11f) : Colors.Transparent, Palette.RadiusSmall,
            state == "on" ? Palette.AccentDim : null, 1, 3, 3);
        var hover = Styles.Box(Palette.Bg3, Palette.RadiusSmall, Palette.AccentDim, 1, 3, 3);
        tile.AddThemeStyleboxOverride("panel", normal);
        // 悬停时同时切换右侧详情卡（否则会残留上一条法术/别的职业的卡）
        tile.MouseEntered += () => { tile.AddThemeStyleboxOverride("panel", hover); Select(rowSpell, classId, 0); };
        tile.MouseExited += () => tile.AddThemeStyleboxOverride("panel", normal);
        var v = Ui.VBox(4);
        v.MouseFilter = MouseFilterEnum.Ignore;
        tile.AddChild(v);
        var iconBox = new Control { CustomMinimumSize = new Vector2(40, 40), SizeFlagsHorizontal = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        var frame = new Panel { AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore };
        frame.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.5f), 6, bright ? Palette.LineStrong : Palette.Line, 1, 0));
        iconBox.AddChild(frame);
        iconBox.AddChild(new TextureRect
        {
            Texture = GameIcon(icon), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            AnchorRight = 1, AnchorBottom = 1, OffsetLeft = 3, OffsetTop = 3, OffsetRight = -3, OffsetBottom = -3, MouseFilter = MouseFilterEnum.Ignore,
            Modulate = bright ? Colors.White : new Color(0.45f, 0.45f, 0.5f, 0.8f),
        });
        var lv = Chip.Create($"{level}", Palette.Magic, solid: true, fontSize: 9);
        lv.OffsetLeft = -4; lv.OffsetTop = -4;
        iconBox.AddChild(lv);
        if (badge.Length > 0)
        {
            var b = Chip.Create(badge, state == "on" ? Palette.Magic : Palette.TextMuted, solid: state == "on", fontSize: 9);
            b.AnchorLeft = b.AnchorRight = 1; b.AnchorTop = b.AnchorBottom = 1;
            b.GrowHorizontal = GrowDirection.Begin; b.GrowVertical = GrowDirection.Begin;
            b.OffsetRight = 4; b.OffsetBottom = 4;
            iconBox.AddChild(b);
        }
        v.AddChild(iconBox);
        var label = Ui.Text(name, Ui.TextStyle.Small, bright ? Palette.Text : Palette.TextMuted, 10);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.AutowrapMode = TextServer.AutowrapMode.Off;
        label.ClipText = true;
        label.CustomMinimumSize = new Vector2(54, 0);
        label.MaxLinesVisible = 1;
        v.AddChild(label);
        string sub = UiLanguage.F("{0} · {1} · level {2}", DisciplineName(I(row, "discipline")), ManeuverTypeName(I(row, "type")), level)
            + (_info.GetValueOrDefault(rowSpell) is { Range.Length: > 0 } mi ? " · " + ManeuverRangeText(mi.Range) : "");
        tile.Tooltip = () => Tip.Card(name, sub, footer: footer, icon: GameIcon(icon), width: 280);
        tile.Clicked = onClick;
        // 拖到动作条：招式是 feat 槽
        int rowFeat = I(row, "feat");
        if (rowFeat > 0)
        {
            tile.Drag = new Godot.Collections.Dictionary { ["kind"] = "feat", ["feat"] = rowFeat, ["id"] = rowFeat };
            tile.DragIcon = GameIcon(icon);
        }
        return tile;
    }

    /// <summary>
    /// 「施放」页：按环分组列出已学招式。
    /// 可用性：架势 → 一直可用；Crusader → 看「本回合授予」；其它 → 看「已准备且未消耗」。
    /// </summary>
    void RenderManeuverCast(JsonElement man, int classId, List<JsonElement> levels)
    {
        bool crusader = man.TryGetProperty("crusader", out var cr) && cr.ValueKind == JsonValueKind.True;
        _hint.Text = crusader
            ? UiLanguage.T("Click a maneuver to use it  ·  a crusader's maneuvers are granted by the class every turn; only the granted ones can be used")
            : UiLanguage.T("Click a maneuver to use it  ·  only readied maneuvers that are not expended can be used");
        bool any = false;
        foreach (var l in levels.Where(x => I(x, "level") > 0 && LevelShown(x)))
        {
            var rows = l.GetProperty("spells").EnumerateArray().ToList();
            if (rows.Count == 0) continue;
            any = true;
            int ready = rows.Count(r => I(r, "ready") == 1);
            _list.AddChild(ManeuverSectionHeader(UiLanguage.F("Level {0}", I(l, "level")),
                (crusader ? UiLanguage.T("Granted") : UiLanguage.T("Readied")) + $"{ready}/{rows.Count}"));
            var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            flow.AddThemeConstantOverride("h_separation", 6);
            flow.AddThemeConstantOverride("v_separation", 6);
            _list.AddChild(flow);
            foreach (var row in rows)
            {
                bool stance = row.TryGetProperty("stance", out var st) && st.ValueKind == JsonValueKind.True;
                bool active = row.TryGetProperty("activeStance", out var asv) && asv.ValueKind == JsonValueKind.True;
                bool isGranted = row.TryGetProperty("granted", out var gv) && gv.ValueKind == JsonValueKind.True;
                bool isReadied = I(row, "total") == 1;
                bool canUse = stance || I(row, "ready") == 1;
                int feat = I(row, "feat");
                int rowSpell = I(row, "spell");
                bool canRecover = !stance && !crusader && isReadied && !canUse && I(man, "recoverFeat") > 0;
                string state = canUse ? "on" : "off";
                string badge = stance ? (active ? UiLanguage.T("Active") : UiLanguage.T("Stance"))
                    : crusader ? (isGranted ? UiLanguage.T("Granted") : UiLanguage.T("Not granted"))
                    : isReadied ? (canUse ? UiLanguage.T("Ready") : UiLanguage.T("Expended")) : UiLanguage.T("Not readied");
                string footer = stance
                        ? (active ? UiLanguage.T("This stance is in use (click again to switch or keep it)") : UiLanguage.T("Stance: usable as soon as it is learned, never used up"))
                    : canUse ? UiLanguage.T("Click to use")
                    : crusader ? UiLanguage.T("Not granted this turn: a crusader is granted some of the readied maneuvers at random each turn")
                    : canRecover ? UiLanguage.T("Expended: click to meditate for 6 seconds and recover it (a full-round action; you can do nothing else)")
                    : isReadied ? UiLanguage.T("Expended: use Recover maneuvers first") : UiLanguage.T("Not readied: add it to the prepared list on the Prepare page first");
                flow.AddChild(ManeuverTile(row, state, badge,
                    canUse ? () => Casting.UseFeat(feat)
                    : canRecover ? () => Session.Request("recover-maneuver", new { @class = classId, spell = rowSpell })
                    : () => { },
                    footer, classId));
            }
        }
        if (!any)
        {
            var t = Ui.Text(UiLanguage.T("No maneuvers learned yet. Maneuvers are learned on PRC's level-up screen."), Ui.TextStyle.Secondary);
            t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            t.CustomMinimumSize = new Vector2(360, 0);
            _list.AddChild(t);
        }
        int recoverFeat = I(man, "recoverFeat");
        // 贤者之剑（235）的恢复是「点已消耗的招式 → 6 秒冥想恢复那一招」，没有整体恢复按钮：
        // PRC 的「选择恢复哪一招」走的是动态对话（tob_swd_rcrcnv），OpenWinter 不支持，所以那个按钮本来就没用。
        if (recoverFeat > 0 && classId != 235)
        {
            bool recovering = man.TryGetProperty("recovering", out var rcv) && rcv.ValueKind == JsonValueKind.True;
            var row = Ui.HBox(8);
            // 走服务端的恢复请求（带脱战倒计时去重），不要直接 use-feat
            var btn = Ui.Button(recovering ? UiLanguage.T("Recovering…") : UiLanguage.T("Recover maneuvers"),
                () => Session.Request("recover-maneuver", new { @class = classId, spell = 0 }));
            btn.Disabled = recovering;
            row.AddChild(btn);
            _list.AddChild(Ui.Pad(row, 0, 6, 0, 0));
        }
    }

    /// <summary>
    /// 「准备」页：上面是准备槽位（点已准备的格子取消），下面按环列出已学招式，点一下加入/移出。
    /// 点「确定准备」才写回（等价 PRC 的 Clear+Ready+Recover），战斗中服务端会拒绝。
    /// </summary>
    void RenderManeuverPrepare(JsonElement man, int classId, List<JsonElement> levels)
    {
        SyncManeuverPlan(man, classId);
        int max = Math.Max(1, I(man, "readiedMax"));
        _hint.Text = UiLanguage.T("Click a maneuver to add or remove it  ·  click a readied cell to clear it  ·  write the list back with Confirm at the bottom");

        // 已准备（全局池）：max 个槽位，按草稿顺序填
        var slotHead = Ui.HBox(10);
        var st = Ui.Text(UiLanguage.T("Readied maneuvers"), Ui.TextStyle.Caption, Palette.AccentDim.Lightened(0.3f));
        st.AddThemeFontOverride("font", Fonts.UiBold);
        slotHead.AddChild(st);
        slotHead.AddChild(new Divider { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, Fade = Divider.FadeMode.End, Color = Palette.LineStrong });
        var pips = Ui.HBox(3);
        pips.MouseFilter = MouseFilterEnum.Stop;
        for (int i = 0; i < Math.Min(max, 16); i++)
        {
            var pip = new Panel { CustomMinimumSize = new Vector2(8, 8), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
            bool filled = i < _maneuverPlan.Count;
            pip.AddThemeStyleboxOverride("panel", Styles.Box(filled ? Palette.Magic : new Color(1, 1, 1, 0.08f), 4, filled ? null : Palette.LineStrong, 1, 0));
            pips.AddChild(pip);
        }
        slotHead.AddChild(pips);
        slotHead.AddChild(Ui.Text($"{_maneuverPlan.Count}/{I(man, "readiedMax")}", Ui.TextStyle.Caption,
            _maneuverPlan.Count > 0 ? Palette.Magic : Palette.TextMuted));
        _list.AddChild(slotHead);

        var slotFlow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        slotFlow.AddThemeConstantOverride("h_separation", 6);
        slotFlow.AddThemeConstantOverride("v_separation", 6);
        _list.AddChild(slotFlow);
        var byId = new Dictionary<int, JsonElement>();
        foreach (var l in levels.Where(x => I(x, "level") > 0))
            foreach (var row in l.GetProperty("spells").EnumerateArray()) byId[I(row, "spell")] = row;
        string byIdTryName(int id) => byId.TryGetValue(id, out var r) ? NwnText.Strip(S(r, "name")) : UiLanguage.F("Spell {0}", id);
        for (int i = 0; i < Math.Max(max, _maneuverPlan.Count); i++)
        {
            if (i < _maneuverPlan.Count && byId.TryGetValue(_maneuverPlan[i], out var row))
            {
                int spell = _maneuverPlan[i];
                slotFlow.AddChild(ManeuverTile(row, "on", "", () => { _maneuverPlan.Remove(spell); Render(); }, UiLanguage.T("Click to unready"), classId));
            }
            else
            {
                var plus = new Panel { CustomMinimumSize = new Vector2(58, 72), MouseFilter = MouseFilterEnum.Ignore };
                plus.AddThemeStyleboxOverride("panel", Styles.Box(new Color(1, 1, 1, 0.03f), Palette.RadiusSmall, Palette.Line, 1, 3, 3));
                var mark = Ui.Text("+", Ui.TextStyle.Title, Palette.TextMuted with { A = 0.5f });
                mark.HorizontalAlignment = HorizontalAlignment.Center;
                mark.VerticalAlignment = VerticalAlignment.Center;
                mark.SetAnchorsPreset(LayoutPreset.FullRect);
                mark.MouseFilter = MouseFilterEnum.Ignore;
                plus.AddChild(mark);
                slotFlow.AddChild(plus);
            }
        }

        // 按环列出已学招式（架子/架势天然一直"准备着"，不在准备页出现）
        foreach (var l in levels.Where(x => I(x, "level") > 0 && LevelShown(x)))        {
            var rows = l.GetProperty("spells").EnumerateArray()
                .Where(r => !(r.TryGetProperty("stance", out var sv) && sv.ValueKind == JsonValueKind.True)).ToList();
            if (rows.Count == 0) continue;
            _list.AddChild(ManeuverSectionHeader(UiLanguage.F("Level {0}", I(l, "level")),
                UiLanguage.F("{0} learned · {1} readied", rows.Count, rows.Count(r => _maneuverPlan.Contains(I(r, "spell"))))));
            var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            flow.AddThemeConstantOverride("h_separation", 6);
            flow.AddThemeConstantOverride("v_separation", 6);
            _list.AddChild(flow);
            foreach (var row in rows)
            {
                int spell = I(row, "spell");
                bool inPlan = _maneuverPlan.Contains(spell);
                flow.AddChild(ManeuverTile(row, inPlan ? "on" : "off", inPlan ? UiLanguage.T("Chosen") : "",
                    () =>
                    {
                        if (_maneuverPlan.Remove(spell)) { Render(); return; }
                        if (_maneuverPlan.Count >= I(man, "readiedMax")) return;
                        _maneuverPlan.Add(spell);
                        Render();
                    },
                    inPlan ? UiLanguage.T("Click to remove from the prepared list") : UiLanguage.T("Click to add to the prepared list"), classId));
            }
        }

        if (_prepare)
        {
            // 十字军的准备名单是「授予池」：每回合从里面随机抽几招授予
            if (man.TryGetProperty("crusader", out var cr) && cr.ValueKind == JsonValueKind.True)
                _list.AddChild(Ui.Text(UiLanguage.T("A crusader's prepared list is the \"grant pool\": some of its maneuvers are granted at random every turn,")
                    + UiLanguage.T("and only the granted ones can be used on the Cast page; granting is automatic, there is nothing to click."), Ui.TextStyle.Secondary));
            else
                _list.AddChild(Ui.Text(UiLanguage.T("Only maneuvers written to the prepared list can be used; writing it back starts a 5 minute cooldown, and it can only be changed out of combat."), Ui.TextStyle.Secondary));
        }
        // 底部：清空 / 确定。草稿和服务器上「已准备」一致时按钮灰掉 —— 没改动就没什么可确认的
        var current = new List<int>();
        if (man.TryGetProperty("readied", out var readiedNow) && readiedNow.ValueKind == JsonValueKind.Array)
            foreach (var e in readiedNow.EnumerateArray()) if (e.TryGetInt32(out int rv)) current.Add(rv);
        bool dirty = !current.SequenceEqual(_maneuverPlan);
        int cooldown = I(man, "readyCooldown");          // 剩余准备冷却（秒），PRC 是 300 秒
        var buttons = Ui.HBox(8);
        buttons.AddChild(Ui.Button(UiLanguage.T("Clear"), () => { _maneuverPlan.Clear(); Render(); }));
        var confirm = Ui.Primary(UiLanguage.T("Confirm preparation"), () =>
        {
            Session.Request("ready-maneuvers", new { @class = classId, spells = _maneuverPlan.ToArray() });
            _hint.Text = UiLanguage.T("Prepared list submitted, waiting for the server");
        });
        confirm.Disabled = !dirty || cooldown > 0;
        buttons.AddChild(confirm);
        _list.AddChild(Ui.Pad(buttons, 0, 6, 0, 0));
        if (cooldown > 0)
            _list.AddChild(Ui.Text(UiLanguage.F("Preparation cooldown: {0} min {1} s left", cooldown / 60, cooldown % 60), Ui.TextStyle.Caption, Palette.Danger));
        else if (dirty)
            _list.AddChild(Ui.Text(UiLanguage.F("Readied in the game now: {0}", current.Count == 0 ? UiLanguage.T("None") : string.Join(UiLanguage.T(", "), current.Select(id => byIdTryName(id)))), Ui.TextStyle.Caption, Palette.TextMuted));
    }

    static string Ordinal(int n) => UiLanguage.F("{0} (spell level tab)", n) is var s && !s.EndsWith("(spell level tab)") ? s : n switch { 1 => "1st", 2 => "2nd", 3 => "3rd", _ => $"{n}th" };

    bool LevelShown(JsonElement l) => _levelFilter < 0 || I(l, "level") == _levelFilter;

    void RenderCast(int classId, bool memorizes, List<JsonElement> levels)
    {
        _hint.Text = "Click a spell to cast it  ·  drag it to the action bar  ·  right-click to add it to the quickbar";
        bool any = false;
        foreach (var l in levels.Where(LevelShown))
        {
            int level = I(l, "level"), max = I(l, "max"), left = I(l, "left");
            // 便利性调整：0 环无限次（payload 的 unlimited 标记）
            bool unlimited = level == 0 && l.TryGetProperty("unlimited", out var ul) && ul.ValueKind == JsonValueKind.True;
            bool fiveE = l.TryGetProperty("fiveE", out var fv) && fv.ValueKind == JsonValueKind.True;
            var spells = l.GetProperty("spells").EnumerateArray().ToList();
            if (spells.Count == 0) continue;
            any = true;
            _list.AddChild(LevelHeader(level, left, max, fiveE ? UiLanguage.T("Slots left") : memorizes ? UiLanguage.T("Prepared and ready") : UiLanguage.T("Slots left"), unlimited));
            var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            flow.AddThemeConstantOverride("h_separation", 6);
            flow.AddThemeConstantOverride("v_separation", 6);
            _list.AddChild(flow);
            foreach (var s in spells.OrderBy(s => _info.GetValueOrDefault(I(s, "spell"))?.Name))
            {
                int spell = I(s, "spell"), ready = I(s, "ready"), total = I(s, "total"), meta = I(s, "meta");
                if (meta != 0 && s.TryGetProperty("metaName", out var entryName) && entryName.GetString() is { Length: > 0 } en) _metaNames[meta] = en;
                bool freeCantrip = unlimited && meta == 0;
                string badge = freeCantrip ? "∞" : memorizes ? (total > 1 || ready != total ? $"{ready}/{total}" : "") : "";
                var tile = SpellTile(spell, classId, meta, freeCantrip || ready > 0, badge, castable: true);
                flow.AddChild(tile);
            }
        }
        if (!any)
        {
            var t = Ui.Text(memorizes ? "No spells prepared. Open Prepare to choose spells, then rest." : "No spells known at this level.", Ui.TextStyle.Secondary);
            t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            t.CustomMinimumSize = new Vector2(360, 0);
            _list.AddChild(t);
        }
    }

    Control LevelHeader(int level, int left, int max, string what, bool unlimited = false)
    {
        var row = Ui.HBox(10);
        var title = Ui.Text(LevelName(level).ToUpperInvariant(), Ui.TextStyle.Caption, Palette.AccentDim.Lightened(0.3f));
        title.AddThemeFontOverride("font", Fonts.UiBold);
        row.AddChild(title);
        row.AddChild(new Divider { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, Fade = Divider.FadeMode.End, Color = Palette.LineStrong });
        if (unlimited)
        {
            // 戏法无限：不画法术位，直接写 ∞
            var inf = Ui.Text("∞", Ui.TextStyle.Caption, Palette.Magic, 14);
            inf.TooltipText = UiLanguage.T("Cantrips (level 0) are unlimited: slots only decide how many kinds can be prepared or learned");
            inf.MouseFilter = MouseFilterEnum.Stop;
            row.AddChild(inf);
        }
        else if (max > 0)
        {
            // Pips: one per slot, lit while unused.
            var pips = Ui.HBox(3);
            pips.TooltipText = $"{left} of {max} {what}";
            pips.MouseFilter = MouseFilterEnum.Stop;
            for (int i = 0; i < Math.Min(max, 12); i++)
            {
                var pip = new Panel { CustomMinimumSize = new Vector2(8, 8), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
                pip.AddThemeStyleboxOverride("panel", Styles.Box(i < left ? Palette.Magic : new Color(1, 1, 1, 0.08f), 4, i < left ? null : Palette.LineStrong, 1, 0));
                pips.AddChild(pip);
            }
            row.AddChild(pips);
            row.AddChild(Ui.Text($"{left}/{max}", Ui.TextStyle.Caption, left > 0 ? Palette.Magic : Palette.TextMuted));
        }
        return row;
    }

    /// <summary>A spell as an icon tile with its name; badges for uses and metamagic. Hover shows it in the detail pane.</summary>
    Control SpellTile(int spell, int classId, int meta, bool ready, string badge, bool castable, Action? onClick = null, string? tooltip = null)
    {
        var info = _info.GetValueOrDefault(spell);
        var tile = new SpellTileControl { Name = "SpellTile", CustomMinimumSize = new Vector2(58, 72), MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand };
        tile.Drag = castable ? new Godot.Collections.Dictionary { ["kind"] = "spell", ["spell"] = spell, ["class"] = classId, ["meta"] = meta } : null;
        tile.DragIcon = GameIcon(info?.Icon ?? "");
        bool selected = _selected.Spell == spell && _selected.Meta == meta;
        var normal = Styles.Box(selected ? new Color(0.2f, 0.17f, 0.11f) : Colors.Transparent, Palette.RadiusSmall, selected ? Palette.AccentDim : null, 1, 3, 3);
        var hover = Styles.Box(Palette.Bg3, Palette.RadiusSmall, Palette.AccentDim, 1, 3, 3);
        tile.AddThemeStyleboxOverride("panel", normal);
        tile.MouseEntered += () => { tile.AddThemeStyleboxOverride("panel", hover); Select(spell, classId, meta); };
        tile.MouseExited += () => tile.AddThemeStyleboxOverride("panel", normal);
        var v = Ui.VBox(4);
        v.MouseFilter = MouseFilterEnum.Ignore;
        tile.AddChild(v);
        var iconBox = new Control { CustomMinimumSize = new Vector2(40, 40), SizeFlagsHorizontal = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        var frame = new Panel { AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore };
        frame.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.5f), 6, meta != 0 ? Palette.Magic : ready ? Palette.LineStrong : Palette.Line, meta != 0 ? 2 : 1, 0));
        iconBox.AddChild(frame);
        var icon = new TextureRect
        {
            Texture = GameIcon(info?.Icon ?? ""), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            AnchorRight = 1, AnchorBottom = 1, OffsetLeft = 3, OffsetTop = 3, OffsetRight = -3, OffsetBottom = -3, MouseFilter = MouseFilterEnum.Ignore,
            Modulate = ready ? Colors.White : new Color(0.45f, 0.45f, 0.5f, 0.8f),
        };
        iconBox.AddChild(icon);
        if (badge.Length > 0)
        {
            var b = Chip.Create(badge, ready ? Palette.Magic : Palette.TextMuted, solid: ready, fontSize: 10);
            b.AnchorLeft = b.AnchorRight = 1; b.AnchorTop = b.AnchorBottom = 1;
            b.GrowHorizontal = GrowDirection.Begin; b.GrowVertical = GrowDirection.Begin;
            b.OffsetRight = 4; b.OffsetBottom = 4;
            iconBox.AddChild(b);
        }
        if (meta != 0)
        {
            var m = Chip.Create(string.Join("", MetaNames.Where(x => (meta & x.Bit) != 0).Select(x => x.Short)), Palette.Magic, solid: true, fontSize: 9);
            m.OffsetLeft = -4; m.OffsetTop = -4;
            iconBox.AddChild(m);
        }
        v.AddChild(iconBox);
        var name = Ui.Text(info?.Name ?? $"Spell {spell}", Ui.TextStyle.Small, ready ? Palette.Text : Palette.TextMuted, 10);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.AutowrapMode = TextServer.AutowrapMode.Off;
        name.ClipText = true;
        name.CustomMinimumSize = new Vector2(54, 0);
        name.MaxLinesVisible = 1;
        v.AddChild(name);
        var metaText = meta != 0 ? $" ({string.Join(", ", MetaNames.Where(x => (meta & x.Bit) != 0).Select(x => x.Name))})" : "";
        string footer = tooltip ?? (castable ? (ready ? "Click to cast  ·  drag to the action bar  ·  right-click: quickbar" : "No uses left until you rest.") : "");
        string sub = info == null ? "" : (info.Innate == 0 ? UiLanguage.T("Cantrips") : info.Innate > 0 ? UiLanguage.F("Level {0}", info.Innate) : "") + (info.School.Length > 0 ? $" {info.School.ToLowerInvariant()}" : "") + metaText;
        tile.Tooltip = () => Tip.Card(info?.Name ?? $"Spell {spell}", sub, footer: footer, icon: GameIcon(info?.Icon ?? ""), width: 280);
        tile.Clicked = onClick ?? (() => { if (castable && ready) Cast(spell, classId, meta); });
        if (castable) tile.RightClicked = () => AddToQuickbar?.Invoke(spell, classId);
        return tile;
    }

    void Cast(int spell, int classId, int meta)
    {
        Casting.Cast(spell, classId, meta);
        // Uses left change once the spell goes off.
        // 不再定时轮询：服务端在法术书内容变化时会主动推送 "spellbook"（AbilityRequests 比对 JSON），
        // 定时请求只会让服务端反复重建几百个法术的数据并让客户端重画整本书。
    }

    void Select(int spell, int classId, int meta)
    {
        if (_selected == (spell, classId, meta)) return;
        _selected = (spell, classId, meta);
        if (!_descriptions.ContainsKey(spell))
        {
            // 招式按 feat 取说明（PRC 把招式描述放在 feat.2da 的 DESCRIPTION），普通法术按 spell
            if (_maneuverFeat.TryGetValue(spell, out int feat))
                Session.Request("chargen-describe", new { kind = "feat", id = feat });
            else
                Session.Request("chargen-describe", new { kind = "spell", id = spell });
        }
        RenderDetail();
    }

    // ------------------------------------------------------------------ prepare view

    void RenderPrepare(JsonElement cls, int classId, List<JsonElement> levels)
    {
        var known = _doc!.RootElement.TryGetProperty("metamagic", out var mm) ? mm.EnumerateArray().ToList() : new();
        if (known.Count > 0)
        {
            _metaRow.AddChild(Ui.Text("Metamagic", Ui.TextStyle.Caption));
            var none = MetaToggle("None", 0, "", "Prepare spells normally");
            _metaRow.AddChild(none);
            foreach (var m in known)
                {
                // The button says "Still" for the metamagic, which elsewhere is another word: ask for it as "Stilled".
                string metaName = S(m, "name") == "Still" ? "Stilled" : S(m, "name");
                _metaRow.AddChild(MetaToggle(metaName, I(m, "meta"), S(m, "group"), UiLanguage.F("Prepare with {0}: uses a slot {1} level(s) higher", UiLanguage.T(metaName), I(m, "levels")), GameIcon(S(m, "icon")), I(m, "flags", I(m, "meta")), I(m, "levels")));
            }
        }
        // Several can be ticked together: their levels add up and the slot is that much higher.
        int cost = _picks.Sum(p => p.Levels);
        _hint.Text = "Click a spell to prepare it in the first free slot of its level  ·  click a prepared slot to empty it  ·  prepared spells are ready after resting";
        bool spellbook = cls.TryGetProperty("spellbook", out var sb) && sb.ValueKind == JsonValueKind.True;
        foreach (var l in levels.Where(LevelShown))
        {
            int level = I(l, "level");
            var slots = l.GetProperty("slots").EnumerateArray().ToList();
            if (slots.Count == 0) continue;
            int filled = slots.Count(s => I(s, "spell") >= 0);
            bool fiveE = l.TryGetProperty("fiveE", out var fv) && fv.ValueKind == JsonValueKind.True;
            _list.AddChild(LevelHeader(level, filled, slots.Count, fiveE ? UiLanguage.T("Kinds prepared") : UiLanguage.T("Slots filled")));
            var slotRow = new HFlowContainer();
            slotRow.AddThemeConstantOverride("h_separation", 6);
            slotRow.AddThemeConstantOverride("v_separation", 6);
            _list.AddChild(slotRow);
            foreach (var s in slots)
            {
                int index = I(s, "index"), spell = I(s, "spell"), meta = I(s, "meta");
                if (meta != 0 && s.TryGetProperty("metaName", out var slotName) && slotName.GetString() is { Length: > 0 } sn) _metaNames[meta] = sn;
                bool ready = s.TryGetProperty("ready", out var r) && r.ValueKind == JsonValueKind.True;
                bool domain = s.TryGetProperty("domain", out var dm) && dm.ValueKind == JsonValueKind.True;
                slotRow.AddChild(SlotTile(classId, level, index, spell, meta, ready, domain));
            }
            // What can go in this level's slots (with the chosen metamagic, spells from lower levels).
            int baseLevel = level - cost;
            var source = levels.FirstOrDefault(x => I(x, "level") == baseLevel);
            var available = source.ValueKind == JsonValueKind.Object ? source.GetProperty("available").EnumerateArray().Select(x => x.GetInt32()).ToList() : new List<int>();
            if (_meta != 0) available = available.Where(sp => ((_info.GetValueOrDefault(sp)?.Metamagic ?? 0) & _metaFlags) == _metaFlags).ToList();
            var cap = Ui.Text(available.Count == 0 ? (baseLevel < 0 ? "Too low a level for this metamagic." : spellbook ? "No spells of this level in your spellbook." : "Nothing to prepare at this level.")
                : $"{(spellbook ? "From your spellbook" : "Available")}{(_meta != 0 ? $" · level {baseLevel} spells, {MetaNames.First(x => x.Bit == _meta).Name.ToLowerInvariant()}" : "")}", Ui.TextStyle.Caption);
            _list.AddChild(cap);
            var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            flow.AddThemeConstantOverride("h_separation", 8);
            flow.AddThemeConstantOverride("v_separation", 8);
            _list.AddChild(flow);
            int free = slots.Where(s => I(s, "spell") < 0 && !(s.TryGetProperty("domain", out var dd) && dd.ValueKind == JsonValueKind.True)).Select(s => I(s, "index")).DefaultIfEmpty(-1).First();
            foreach (var sp in available.OrderBy(sp => _info.GetValueOrDefault(sp)?.Name))
            {
                int spell = sp, lvl = level, slot = free;
                flow.AddChild(SpellTile(sp, classId, _meta, ready: free >= 0, badge: "", castable: false,
                    onClick: () => { if (slot >= 0) Memorize(classId, lvl, slot, spell, _meta); },
                    tooltip: free >= 0 ? "Click to prepare it in the next free slot." : "Every slot of this level is full: click a prepared slot to empty it."));
            }
        }
    }

    Control MetaToggle(string name, int meta, string group, string tooltip, Texture2D? icon = null, int flags = 0, int levels = 0)
    {
        var b = new Button { Text = name, ToggleMode = true, ButtonPressed = meta == 0 ? _picks.Count == 0 : _picks.Any(p => p.Meta == meta), FocusMode = FocusModeEnum.None, TooltipText = tooltip, Icon = icon, ExpandIcon = true };
        b.AddThemeConstantOverride("icon_max_width", 18);
        b.AddThemeFontSizeOverride("font_size", Palette.FontSmall);
        var on = Styles.Box(Palette.Magic with { A = 0.18f }, 12, Palette.Magic, 1, 10, 4);
        b.AddThemeStyleboxOverride("normal", Styles.Box(new Color(0, 0, 0, 0.25f), 12, Palette.LineStrong, 1, 10, 4));
        b.AddThemeStyleboxOverride("hover", Styles.Box(Palette.Bg3, 12, Palette.AccentDim, 1, 10, 4));
        b.AddThemeStyleboxOverride("pressed", on);
        b.AddThemeStyleboxOverride("hover_pressed", on);
        b.Pressed += () =>
        {
            if (meta == 0) _picks.Clear();
            else if (_picks.Any(p => p.Meta == meta)) _picks.RemoveAll(p => p.Meta == meta);
            else { _picks.RemoveAll(p => p.Group == group); _picks.Add((meta, group, flags, levels)); }
            _meta = _picks.Aggregate(0, (all, p) => all | p.Meta);
            _metaFlags = _picks.Aggregate(0, (all, p) => all | p.Flags);
            Render();
        };
        return b;
    }

    Control SlotTile(int classId, int level, int index, int spell, int meta, bool ready, bool domain)
    {
        var info = spell >= 0 ? _info.GetValueOrDefault(spell) : null;
        var b = new TipButton { CustomMinimumSize = new Vector2(52, 52), FocusMode = FocusModeEnum.None, MouseDefaultCursorShape = CursorShape.PointingHand };
        var border = domain ? Palette.Plot : meta != 0 ? Palette.Magic : spell >= 0 ? Palette.LineStrong : Palette.Line;
        var normal = Styles.Box(spell >= 0 ? new Color(0, 0, 0, 0.5f) : new Color(1, 1, 1, 0.03f), 6, border, 1, 3);
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", Styles.Box(Palette.Bg3, 6, Palette.Accent, 1, 3));
        b.AddThemeStyleboxOverride("pressed", Styles.Box(Palette.Bg3, 6, Palette.Accent, 1, 3));
        if (info != null)
        {
            b.AddChild(new TextureRect
            {
                Texture = GameIcon(info.Icon), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                AnchorRight = 1, AnchorBottom = 1, OffsetLeft = 4, OffsetTop = 4, OffsetRight = -4, OffsetBottom = -4, MouseFilter = MouseFilterEnum.Ignore,
                Modulate = ready ? Colors.White : new Color(0.6f, 0.6f, 0.65f, 0.75f),
            });
            if (!ready)
            {
                var wait = Icons.Rect("hourglass", 14, Palette.AccentBright);
                wait.AnchorLeft = wait.AnchorRight = 1; wait.AnchorTop = wait.AnchorBottom = 1;
                wait.OffsetLeft = -17; wait.OffsetTop = -17; wait.OffsetRight = -2; wait.OffsetBottom = -2;
                b.AddChild(wait);
            }
            b.Pressed += () => Memorize(classId, level, index, -1, 0);
            b.MouseEntered += () => Select(spell, classId, meta);
            var metaText = meta != 0 ? " · " + string.Join(", ", MetaNames.Where(x => (meta & x.Bit) != 0).Select(x => x.Name)) : "";
            b.Tooltip = () => Tip.Card(info.Name, (domain ? "Domain slot" : $"{0} slot") + metaText,
                footer: (ready ? UiLanguage.T("Can be cast.") : UiLanguage.T("Prepared: usable after rest.")) + UiLanguage.T("  Click to clear this slot."), icon: GameIcon(info.Icon), width: 260);
        }
        else
        {
            var plus = Ui.Text("+", Ui.TextStyle.Title, Palette.TextMuted, 22);
            plus.HorizontalAlignment = HorizontalAlignment.Center;
            plus.VerticalAlignment = VerticalAlignment.Center;
            plus.AnchorRight = plus.AnchorBottom = 1;
            b.AddChild(plus);
            b.TooltipText = domain ? "Empty domain slot: prepare one of your domains' spells" : $"Empty {0} slot: click a spell below to prepare it";
        }
        return b;
    }

    void Memorize(int classId, int level, int slot, int spell, int meta)
    {
        Session.Request("spell-memorize", new { @class = classId, level, slot, spell, meta });
    }

    // ------------------------------------------------------------------ detail pane

    void RenderDetail()
    {
        if (_detail == null) return;
        foreach (var c in _detail.GetChildren()) { _detail.RemoveChild(c); c.QueueFree(); }
        var info = _selected.Spell >= 0 ? _info.GetValueOrDefault(_selected.Spell) : null;
        if (info == null)
        {
            _detail.AddChild(Ui.Spacer());
            var icon = Icons.Rect("spellbook", 64, Palette.AccentDim with { A = 0.6f });
            icon.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            _detail.AddChild(icon);
            var t = Ui.Text("Point at a spell to read about it.", Ui.TextStyle.ReadingItalic);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            t.CustomMinimumSize = new Vector2(260, 0);
            _detail.AddChild(t);
            return;
        }
        var head = Ui.HBox(12);
        _detail.AddChild(head);
        var frame = new PanelContainer();
        frame.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.5f), 8, Palette.AccentDim, 1, 3));
        frame.AddChild(new TextureRect { Texture = GameIcon(info.Icon), CustomMinimumSize = new Vector2(56, 56), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered });
        head.AddChild(frame);
        var names = Ui.VBox(4);
        names.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        names.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var title = Ui.Text(info.Name, Ui.TextStyle.Title);
        title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        title.CustomMinimumSize = new Vector2(190, 0);
        names.AddChild(title);
        var chips = Ui.HBox(6);
        if (info.School.Length > 0) chips.AddChild(Chip.Create(info.School, Palette.Magic));
        if (info.Innate >= 0) chips.AddChild(Chip.Create(info.Innate == 0 ? UiLanguage.T("Cantrips") : UiLanguage.F("Level {0}", info.Innate), Palette.TextSecondary));
        if (info.Hostile) chips.AddChild(Chip.Create("Hostile", Palette.Hostile));
        names.AddChild(chips);
        head.AddChild(names);
        _detail.AddChild(new Divider { Color = Palette.AccentDim, CustomMinimumSize = new Vector2(0, 1) });

        // 招式（九剑）：只留「射程 / 目标」。成分、超魔、豁免、DC、持续时间都不显示 ——
        // PRC 的真实效果写在脚本里，这些列对招式没意义，说明文字里本来也有。
        bool maneuver = _maneuverFeat.ContainsKey(info.Spell);
        var facts = Ui.VBox(3);
        _detail.AddChild(facts);
        // 招式不显示射程：spells.2da 里那一列是 PRC 内部法术行的值（比如影跃会写成「远距 40 米」），
        // 跟招式真正的射程无关（影跃是 50 英尺，写在招式说明里）。
        if (!maneuver)
            facts.AddChild(Ui.Stat(UiLanguage.T("Range"), info.Range.ToUpperInvariant() switch
            {
                "P" => "Yourself",
                "T" => UiLanguage.T("Touch"),
                "S" => UiLanguage.T("Close (8 m)"),
                "M" => UiLanguage.T("Medium (20 m)"),
                "L" => UiLanguage.T("Long (40 m)"),
                "I" => UiLanguage.T("Unlimited"),
                _ => info.Range,
            }));
        if (!maneuver)
        {
            facts.AddChild(Ui.Stat(UiLanguage.T("Components"), info.Components.Length == 0 ? UiLanguage.T("None") : string.Join("、", info.Components.Select(ch => ch == 'V' ? UiLanguage.T("Verbal") : ch == 'S' ? UiLanguage.T("Somatic") : ch.ToString()))));
            facts.AddChild(Ui.Stat(UiLanguage.T("Target"), Targets(info.TargetType)));
            var metas = MetaNames.Where(x => (info.Metamagic & x.Bit) != 0).Select(x => x.Name).ToList();
            if (metas.Count > 0) facts.AddChild(Ui.Stat(UiLanguage.T("Metamagic"), string.Join(", ", metas)));
        }
        if (_selected.Meta != 0) facts.AddChild(Ui.Stat(UiLanguage.T("Prepared as"), string.Join(", ", MetaNames.Where(x => (_selected.Meta & x.Bit) != 0).Select(x => x.Name)), Palette.Magic));

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _detail.AddChild(scroll);
        var text = _descriptions.TryGetValue(info.Spell, out var desc) ? desc : "…";
        var body = Ui.Text(text, Ui.TextStyle.Reading, null, 17);
        body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        body.CustomMinimumSize = new Vector2(250, 0);
        scroll.AddChild(body);

        if (!_prepare)
        {
            var actions = Ui.HBox(8);
            _detail.AddChild(actions);
            var sel = _selected;
            var cast = Ui.Button("Cast", () => Cast(sel.Spell, sel.Class, sel.Meta), "PrimaryButton", "magic");
            cast.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            cast.TooltipText = "Cast this spell (pick a target if it needs one)";
            actions.AddChild(cast);
            var quick = IconButton.Create("menu", "Add to the quickbar", 36, 18, () => AddToQuickbar?.Invoke(sel.Spell, sel.Class));
            actions.AddChild(quick);
        }
    }

    static string Targets(int t)
    {
        if (t is 0 or 1) return "Yourself";
        var parts = new List<string>();
        if ((t & 1) != 0) parts.Add("Yourself");
        if ((t & 2) != 0) parts.Add("creature");
        if ((t & 4) != 0) parts.Add("area");
        if ((t & 8) != 0) parts.Add("item");
        if ((t & 16) != 0) parts.Add("door");
        if ((t & 32) != 0) parts.Add("placeable");
        if ((t & 64) != 0) parts.Add("trigger");
        var s = string.Join(", ", parts);
        return s.Length > 0 ? char.ToUpperInvariant(s[0]) + s[1..] : "—";
    }

    /// <summary>A spell tile: click (on release, when not dragged), right-click, and drag with a spell payload.</summary>
    partial class SpellTileControl : TipPanel
    {
        public Godot.Collections.Dictionary? Drag;
        public Texture2D? DragIcon;
        public Action? Clicked, RightClicked;
        bool _down;

        public override void _GuiInput(InputEvent e)
        {
            if (e is not InputEventMouseButton mb) return;
            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (mb.Pressed) _down = true;
                else if (_down) { _down = false; if (!GetViewport().GuiIsDragging()) Clicked?.Invoke(); }
                AcceptEvent();
            }
            else if (mb.ButtonIndex == MouseButton.Right && mb.Pressed) { RightClicked?.Invoke(); AcceptEvent(); }
        }

        public override Variant _GetDragData(Vector2 atPosition)
        {
            _down = false;
            if (Drag == null) return default;
            var preview = new TextureRect { Texture = DragIcon, CustomMinimumSize = new Vector2(44, 44), Size = new Vector2(44, 44), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, Modulate = new Color(1, 1, 1, 0.85f), Position = new Vector2(-22, -22) };
            var holder = new Control();
            holder.AddChild(preview);
            SetDragPreview(holder);
            return Drag;
        }
    }
}
