using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.CharGen;
using OpenWinter.Client.UI.HudParts;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// The spellbook (B). Class tabs; spells as icon tiles grouped by level with uses left and metamagic
/// marks; a detail pane (school, range, components, description). Click a spell to cast it, drag it
/// to the action bar (drag data {"kind":"spell","spell":id,"class":cls}); right-click shows its description and the
/// details pane has an add-to-quickbar button. Classes that prepare spells have a Prepare view: their slots per level and the
/// spells they can put in them ("spell-memorize"); prepared spells are ready after resting.
/// </summary>
public partial class SpellbookPanel : UiTheme.Window
{
    public ClientSession Session = null!;
    public SpellCasting Casting = null!;
    public Action<int, int>? AddToQuickbar;
    /// <summary>Puts any slot on the action bar (a stolen spell goes as the cast-stolen-spell feat with its sub).</summary>
    public Action<BarSlot>? AddSlotToQuickbar;
    /// <summary>队伍成员来源（「对队友施放」挑人用），由 Main 接上 HUD 状态。</summary>
    public Func<IReadOnlyList<Vitals>>? PartySource;

    sealed record SpellMeta(int Spell, string Name, string Icon, string Range, string School, string Components, int Innate, int Metamagic, int TargetType, bool Hostile);

    readonly Dictionary<int, SpellMeta> _info = new();
    readonly Dictionary<int, string> _descriptions = new();
    // 招式：spell（真实效果）↔ feat 的互相映射，取说明/施放时要用
    readonly Dictionary<int, int> _maneuverFeat = new();
    readonly Dictionary<int, int> _maneuverSpellByFeat = new();
    readonly Dictionary<string, Texture2D?> _icons = new();
    JsonDocument? _doc;
    string _lastJson = "";
    /// <summary>The class id the stolen-spells page's tiles carry (no class has it).</summary>
    const int StolenClass = -100;
    /// <summary>The spellthief's stolen spells (the book's "stolen"), shown as a page after the classes; empty when none are held.</summary>
    List<JsonElement> _stolen = new();
    int _stolenFeat = -1;
    bool _stolenCastable;
    int _classIndex, _levelFilter = -1, _meta, _metaFlags;
    /// <summary>The metamagic ticked for preparing (several can go on one spell; the choices that exclude each other share a group).</summary>
    readonly List<(int Meta, string Group, int Flags, int Levels)> _picks = new();
    /// <summary>What the server called each metamagic value it sent (a value can be several metamagic together).</summary>
    readonly Dictionary<int, string> _metaNames = new();
    /// <summary>What each metamagic button is called, by its value, for the line above the spell list.</summary>
    readonly Dictionary<int, string> _pickNames = new();
    bool _prepare;
    /// <summary>「一键 buff」页：右栏列清单、可拖入、可逐条移除。</summary>
    bool _buffPage;
    /// <summary>右侧详情栏的内容宽度。和「施放 / 准备」页对齐，切页签时窗口不会忽宽忽窄。</summary>
    const int BuffPaneWidth = 360;

    /// <summary>正在编辑谁的方案："" 是自己，否则是队友名字。由快捷施法栏的「编辑」按钮切换。</summary>
    public string BuffEditTarget = BuffSet.Self;
    List<int> _levelIds = new();
    bool _modeChosen;
    (int Spell, int Class, int Meta) _selected = (-1, -1, 0);
    /// <summary>悬停换详情前的停顿（秒）。横穿法术格时不该把详情换掉。</summary>
    const double HoverDelay = 0.25;
    (int Spell, int Class, int Meta)? _pending;
    double _hoverLeft;
    /// <summary>指针在详情栏里：这时横穿法术格不换详情，好点按钮、滚描述。</summary>
    bool _detailHovered;
    /// <summary>上一帧的指针位置，用来判断「还在移动」。</summary>
    Vector2 _lastMouse;

    PillTabs _classTabs = null!, _levelTabs = null!, _modeTabs = null!;
    HBoxContainer _classInfo = null!;
    List<ArmSudden> _armSudden = new();
    List<ArmInstant> _armInstant = new();
    int _instantSub;
    string _instantName = "";
    HFlowContainer _metaRow = null!;   // wraps: Heighten +1…+9 and the rest are many buttons
    HBoxContainer _stowRow = null!;    // the button of the spells put away, at the right end whatever the metamagic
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
        // PRC8's character resources (power points, spontaneous slots, epic spells) open from here, no /res to type.
        p.HeaderExtras.AddChild(UI.PrcNativeWindows.ClassWindowButtons(session));
        p.HeaderExtras.AddChild(UI.PrcNativeWindows.ResourcesButton(session));
        return p;
    }

    /// <summary>The class shown manifests powers for power points (the fork's psionics).</summary>
    bool _psionic;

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
        _modeTabs.Add("Buffs", "Edit the quick-buff plans: drag spells in from the left; cast them from the Self / party buttons on the quick-cast bar");
        _modeTabs.Changed += i => { _prepare = i == 1; _buffPage = i == 2; _modeChosen = true; Render(); };
        classRow.AddChild(_modeTabs);
        _levelTabs = new PillTabs();
        _levelTabs.Changed += i => { _levelFilter = i <= 0 || i > _levelIds.Count ? -1 : _levelIds[i - 1]; Render(); };
        left.AddChild(_levelTabs);
        _metaRow = new HFlowContainer();
        _metaRow.AddThemeConstantOverride("h_separation", 6);
        _metaRow.AddThemeConstantOverride("v_separation", 4);
        _metaRow.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _stowRow = Ui.HBox(6);
        _stowRow.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        _stowRow.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var metaLine = Ui.HBox(10);
        metaLine.AddChild(_metaRow);
        metaLine.AddChild(_stowRow);
        left.AddChild(metaLine);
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

        var pane = new PanelContainer { CustomMinimumSize = new Vector2(360, 0) };   // 固定栏宽：三个页签共用，切页不跳
        pane.AddThemeStyleboxOverride("panel", Styles.Card(16));
        main.AddChild(pane);
        _detail = Ui.VBox(10);
        pane.AddChild(_detail);
        // 指针一进详情栏就锁住：否则从法术格横向移到 ☆ 或滚动条时，中途掠过的格子
        // 会把详情换掉，按钮就点到了别的法术上。
        pane.MouseEntered += () => { _detailHovered = true; _pending = null; };
        pane.MouseExited += () => _detailHovered = false;

        Session.NotifyReceived += OnNotify;
        RenderDetail();
    }

    /// <summary>打开法术书并切到某个目标的「快速增益」方案（快捷施法栏的「编辑」按钮调用）。</summary>
    public void ShowBuffPlan(string target)
    {
        BuffEditTarget = target;
        _buffPage = true;
        _prepare = false;
        _modeChosen = true;
        if (!Visible) Toggle();
        Render();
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
            // 说明卡开着的话，取回文字后立刻刷新
            if (_descPopup is { Visible: true } && _descSpell == (key >= 0 ? key : id)) FillDescription();
            return;
        }
        if (OnResetNotify(m)) return;
        // J4 e8cb8c65: the Augmentation feat under the tabletop rules opens the book's augmentation (in place of PRC8's psi_augment_conv).
        if (m.Kind == "psi-augment-open") { ShowPsionics(); return; }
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
        ProbeReset();
        var d = _doc.RootElement;
        // 招式 spell ↔ feat 映射（取说明、快捷键路由都要用）
        ReadPowers(d);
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
            Casting.Info[id] = new SpellInfo(id, meta.Name, meta.Icon, meta.TargetType, meta.Hostile,
                i.TryGetProperty("subs", out var sb) && sb.ValueKind == JsonValueKind.Array ? sb.EnumerateArray().Select(x => x.GetInt32()).ToArray() : null,
                I(i, "master", -1));
        }
        _stolen = d.TryGetProperty("stolen", out var st) && st.ValueKind == JsonValueKind.Object && st.TryGetProperty("spells", out var ss) && ss.ValueKind == JsonValueKind.Array
            ? ss.EnumerateArray().ToList() : new();
        _stolenFeat = _stolen.Count > 0 ? I(st, "feat", -1) : -1;
        (_armSudden, _armInstant, _instantSub, _instantName) = ArmSlots.Read(d);
        _stolenCastable = _stolen.Count > 0 && st.TryGetProperty("canCast", out var cc) && cc.ValueKind == JsonValueKind.True;
        // Class tabs (kept when the same classes come back), then the stolen spells' page while any are held.
        var classes = d.GetProperty("classes").EnumerateArray().ToList();
        int tabs = classes.Count + (_stolen.Count > 0 ? 1 : 0);
        if (_classTabs.Count != tabs)
        {
            _classTabs.Clear();
            foreach (var c in classes) _classTabs.Add(NwnText.Strip(S(c, "name")));
            if (_stolen.Count > 0) _classTabs.Add("Stolen spells", "Spells your sneak attacks stole: click to cast, drag to the action bar");
            _classIndex = Math.Clamp(_classIndex, 0, Math.Max(0, tabs - 1));
            if (tabs > 0) _classTabs.Select(_classIndex, notify: false);
        }
        _classTabs.Visible = tabs > 1;
        SelectWanted();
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

    /// <summary>
    /// 等级标签的悬浮提示：第一行是总数，然后逐行「来源 +N」。
    /// 数据来自 payload 的 <c>casterLevelSources</c>（服务端拆的，口径与 ClassCasterLevel / ManifesterLevel /
    /// InitiatorLevel 一致）；kind 决定这行怎么念（职业名直接用，规则调整由这里翻译）。
    /// </summary>
    static string LevelBreakdown(JsonElement cls, string header)
    {
        var lines = new List<string> { header };
        if (cls.TryGetProperty("casterLevelSources", out var src) && src.ValueKind == JsonValueKind.Array)
            foreach (var s in src.EnumerateArray())
            {
                int amount = I(s, "amount");
                string name = S(s, "name");
                lines.Add(S(s, "kind") switch
                {
                    "class" => $"{name} {Signed(amount)}",
                    "mod" => UiLanguage.F("Script adjustment {0}", Signed(amount)),
                    "override" => UiLanguage.T("Overridden by a script"),
                    "psionic" => UiLanguage.F("Advanced by prestige classes {0}", Signed(amount)),
                    "initiator" => UiLanguage.F("Other classes {0}", Signed(amount)),
                    "initiatorHalf" => UiLanguage.F("Half of the other {0} levels {1}", name, Signed(amount)),
                    "practiced" => UiLanguage.F("Practiced Spellcaster {0}", Signed(amount)),
                    "spellpower" => UiLanguage.F("Archmage Spell Power {0}", Signed(amount)),
                    "draconic" => UiLanguage.F("Draconic Power {0}", Signed(amount)),
                    "mysticphoenix" => UiLanguage.F("Mystic Phoenix stance {0}", Signed(amount)),
                    "nentyar" => UiLanguage.F("Druid, cleric and half ranger levels {0}", Signed(amount)),
                    "blighter" => UiLanguage.F("Druid levels {0}", Signed(amount)),
                    _ => $"{name} {Signed(amount)}".Trim(),
                });
            }
        return string.Join("\n", lines);
    }

    /// <summary>
    /// 施法属性标签：显示属性名（智力/感知…），悬浮提示列出**法术豁免 DC 的公式**——
    /// 10 + 法术环数 + 施法属性调整值 + 学派专攻 + 其它修正。各构成项来自 payload 的 <c>spellDc</c>。
    /// </summary>
    Control AbilityChip(JsonElement cls, bool psionic)
    {
        string key = S(cls, "ability");
        string name = AbilityName(key);
        string tip = DcFormula(cls, name, psionic);
        return Chip.Create(name, Palette.TextSecondary, tooltip: tip);
    }

    /// <summary>
    /// 「准备施法 / 自发施法」标签：悬浮提示除了原本那两句说明，还列出**高施法属性多给的额外法术位**——
    /// 例如「智力 18（+4）带来的额外法术位：1 环 +1、2 环 +1、3 环 +2」，以及专精/物品/脚本那部分的总数。
    /// </summary>
    Control CastingChip(JsonElement cls, bool memorizes)
    {
        var lines = new List<string>
        {
            memorizes ? UiLanguage.T("Prepare spells in advance; each spell slot casts once after rest.")
                : UiLanguage.T("Spend a slot of the same level to cast any known spell."),
        };
        if (cls.TryGetProperty("slotBonus", out var sb) && sb.ValueKind == JsonValueKind.Object
            && sb.TryGetProperty("levels", out var levels) && levels.ValueKind == JsonValueKind.Array)
        {
            var extra = new List<string>();
            int other = 0;
            foreach (var l in levels.EnumerateArray())
            {
                int ability = I(l, "ability");
                if (ability > 0) extra.Add(UiLanguage.F("spell level {0}: +{1}", I(l, "level"), ability));
                other += I(l, "specialist") + I(l, "items") + I(l, "script") + I(l, "feats");
            }
            if (extra.Count > 0)
            {
                string abil = AbilityName(S(sb, "ability"));
                lines.Add(UiLanguage.F("{0} {1} ({2}) gives extra slots: {3}", abil, I(sb, "score"), Signed(I(sb, "mod")), string.Join(", ", extra)));
            }
            if (other > 0) lines.Add(UiLanguage.F("Another {0} slots from a specialised school, feats, items or scripts.", other));
        }
        return Chip.Create(memorizes ? UiLanguage.T("Prepared casting") : UiLanguage.T("Spontaneous casting"),
            Palette.TextSecondary, tooltip: string.Join("\n", lines));
    }

    static string AbilityName(string key) => key switch
    {
        "STR" => UiLanguage.T("Strength"),
        "DEX" => UiLanguage.T("Dexterity"),
        "CON" => UiLanguage.T("Constitution"),
        "INT" => UiLanguage.T("Intelligence"),
        "WIS" => UiLanguage.T("Wisdom"),
        "CHA" => UiLanguage.T("Charisma"),
        _ => key,
    };

    /// <summary>DC 公式的悬浮提示：标题一行，下面逐项列出（数值都来自服务端 payload）。</summary>
    static string DcFormula(JsonElement cls, string abilityName, bool psionic)
    {
        var lines = new List<string> { UiLanguage.T(psionic ? "Power save DC = 10 + power level + ability modifier + other bonuses" : "Spell save DC = 10 + spell level + casting ability modifier + school focus + other bonuses") };
        if (!cls.TryGetProperty("spellDc", out var dc) || dc.ValueKind != JsonValueKind.Object) return string.Join("\n", lines);
        lines.Add(UiLanguage.F("{0} base", I(dc, "baseDc")));
        lines.Add(UiLanguage.T(psionic ? "+ power level (by the power)" : "+ spell level (by the spell)"));
        int mod = I(dc, "abilityMod");
        lines.Add(UiLanguage.F("+ {0} modifier {1}", abilityName, Signed(mod)));
        if (!psionic && dc.TryGetProperty("focus", out var focus) && focus.ValueKind == JsonValueKind.Array)
            foreach (var f in focus.EnumerateArray())
                lines.Add(UiLanguage.F("+ Spell Focus ({0}) {1}", S(f, "school"), Signed(I(f, "amount"))));
        int other = I(dc, "other");
        if (other != 0) lines.Add(UiLanguage.F("+ other bonuses {0}", Signed(other)));
        return string.Join("\n", lines);
    }

    static string Signed(int v) => v >= 0 ? $"+{v}" : v.ToString();

    static string LevelName(int level) => level == 0 ? UiLanguage.T("Cantrips") : UiLanguage.F("Level {0}", level);

    // ------------------------------------------------------------------ rendering

    void Render()
    {
        if (!IsInsideTree()) return;
        foreach (var c in _list.GetChildren()) { _list.RemoveChild(c); c.QueueFree(); }
        foreach (var c in _classInfo.GetChildren()) { _classInfo.RemoveChild(c); c.QueueFree(); }
        foreach (var c in _metaRow.GetChildren()) { _metaRow.RemoveChild(c); c.QueueFree(); }
        foreach (var c in _stowRow.GetChildren()) { _stowRow.RemoveChild(c); c.QueueFree(); }
        _hint.RemoveThemeColorOverride("font_color");
        TitleLabel.Text = UiLanguage.T("Spellbook");
        var classes = _doc?.RootElement.GetProperty("classes").EnumerateArray().ToList() ?? new();
        if (_stolen.Count > 0 && _classIndex >= classes.Count) { RenderStolen(); return; }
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
        _knownKind = S(cls, "knownKind");
        if (Psionic(cls)) TitleLabel.Text = UiLanguage.T("Psionics");
        // 邪术师、真名师、影法师这类：书名就是它们自己的东西
        else if (_knownKind.Length > 0) TitleLabel.Text = UiLanguage.T(_knownKind switch { "invocation" => "Invocations", "utterance" => "Utterances", _ => "Mysteries" });
        bool memorizes = cls.TryGetProperty("memorizes", out var mz) && mz.ValueKind == JsonValueKind.True;
        bool hasManeuvers = cls.TryGetProperty("maneuvers", out var man) && man.ValueKind == JsonValueKind.Object;
        if (!_buffPage)
        {
            if (hasManeuvers) _stowRow.AddChild(HiddenSpells.ToggleChip(HiddenSpells.Maneuver, Render));
            else _stowRow.AddChild(HiddenSpells.ToggleChip(HiddenSpells.Spell, Render));
        }
        if (!memorizes && !hasManeuvers && _prepare) _prepare = false;
        // A prepared caster with nothing prepared starts in the Prepare view.
        if (memorizes && !_modeChosen && cls.GetProperty("levels").EnumerateArray().All(l => l.GetProperty("spells").GetArrayLength() == 0)) _prepare = true;
        _modeTabs.Visible = true;   // 快速增益是自带功能，任何角色都能编辑方案
        _modeTabs.Select(_buffPage ? 2 : _prepare ? 1 : 0, notify: false);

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
            _classInfo.AddChild(Chip.Create(UiLanguage.F("Initiator level {0}", I(man, "initiatorLevel")), Palette.Magic, tooltip: LevelBreakdown(cls, UiLanguage.F("Initiator level {0}", I(man, "initiatorLevel")))));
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
        else if (Prc(cls, out var prc)) PrcHeader(cls, prc);
        else if (_knownKind.Length > 0) KnownHeader(cls);
        else if (cls.TryGetProperty("psionic", out var psi) && psi.ValueKind == JsonValueKind.Object)
        {
            int augment = I(psi, "augment");
            _classInfo.AddChild(Chip.Create(UiLanguage.F("Manifester level {0}", I(cls, "casterLevel")), Palette.Magic, tooltip: LevelBreakdown(cls, UiLanguage.F("Manifester level {0}", I(cls, "casterLevel")))));
            if (S(cls, "ability") is { Length: > 0 }) _classInfo.AddChild(AbilityChip(cls, psionic: true));
            _classInfo.AddChild(Chip.Create(UiLanguage.F("Power points {0}/{1}", I(psi, "points"), I(psi, "maxPoints")), Palette.Magic));
            AugmentButton("−", augment - 1, augment > 0);
            _classInfo.AddChild(Chip.Create(UiLanguage.F("Augment +{0}", augment), Palette.TextSecondary,
                tooltip: UiLanguage.T("Extra power points put into each power: only whole steps the power allows, and never more than your manifester level.")));
            AugmentButton("+", augment + 1, true);
            // request 781 item 1: some powers have a second augmentation of their own (fork_powers Augment2).
            if (HasSecondAugment(cls))
            {
                int second = I(psi, "augment2");
                AugmentButton("−", second - 1, second > 0, "second");
                _classInfo.AddChild(Chip.Create(UiLanguage.F("Second augment +{0}", second), Palette.TextSecondary,
                    tooltip: UiLanguage.T("Extra power points for the second augmentation a few powers have, counted in that power's own steps.")));
                AugmentButton("+", second + 1, true, "second");
            }
        }
        else
        {
            _classInfo.AddChild(Chip.Create(UiLanguage.F("Caster level {0}", I(cls, "casterLevel")), Palette.Magic, tooltip: LevelBreakdown(cls, UiLanguage.F("Caster level {0}", I(cls, "casterLevel")))));
            if (S(cls, "ability") is { Length: > 0 }) _classInfo.AddChild(AbilityChip(cls, psionic: false));
            _classInfo.AddChild(CastingChip(cls, memorizes));
        }

        if (!hasManeuvers && _knownKind.Length == 0 && !Psionic(cls)) ResetButton(cls, classId, memorizes);
        _psionic = Psionic(cls);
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
            foreach (var l in levels) _levelTabs.Add(_knownKind.Length > 0 ? ShownLevelName(I(l, "level")) : I(l, "level") == 0 ? UiLanguage.T("Cantrips") : Ordinal(I(l, "level")));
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
        else RenderCast(cls, classId, memorizes, levels);
        // 切页签时右栏必须跟着换：否则从「快速增益」切回 Cast/Prepare 会留着清单不切回来
        RenderDetail();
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
        tile.MouseEntered += () => { tile.AddThemeStyleboxOverride("panel", hover); Hover(rowSpell, classId, 0); };
        tile.MouseExited += () => { tile.AddThemeStyleboxOverride("panel", normal); CancelHover(rowSpell, classId, 0); };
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
        label.CustomMinimumSize = new Vector2(54 * Math.Max(1f, Palette.FontScale), 0); // room for the same letters at a larger font size
        label.MaxLinesVisible = 1;
        v.AddChild(label);
        string sub = UiLanguage.F("{0} · {1} · level {2}", DisciplineName(I(row, "discipline")), ManeuverTypeName(I(row, "type")), level)
            + (_info.GetValueOrDefault(rowSpell) is { Range.Length: > 0 } mi ? " · " + ManeuverRangeText(mi.Range) : "");
        tile.Tooltip = () => Tip.Card(name, sub, footer: footer, icon: GameIcon(icon), width: 280);
        tile.Clicked = () =>
        {
            if (Input.IsKeyPressed(Key.Ctrl))
            {
                HiddenSpells.Toggle(HiddenSpells.Maneuver, rowSpell);
                Render();
                return;
            }
            onClick();
        };
        if (HiddenSpells.IsHidden(HiddenSpells.Maneuver, rowSpell))
            tile.Modulate = new Color(1f, 1f, 1f, 0.35f);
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
            var rows = l.GetProperty("spells").EnumerateArray()
                .Where(r => !HiddenSpells.LeftOut(HiddenSpells.Maneuver, I(r, "spell"))).ToList();
            if (rows.Count == 0) continue;
            any = true;
            int ready = rows.Count(r => I(r, "ready") == 1);
            _list.AddChild(ManeuverSectionHeader(UiLanguage.F("Level {0}", I(l, "level")),
                (crusader ? UiLanguage.F("Granted {0}/{1}", ready, rows.Count) : UiLanguage.F("Readied {0}/{1}", ready, rows.Count))));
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
                .Where(r => !(r.TryGetProperty("stance", out var sv) && sv.ValueKind == JsonValueKind.True))
                .Where(r => !HiddenSpells.LeftOut(HiddenSpells.Maneuver, I(r, "spell"))).ToList();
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
        // 适应风格（ToB p28）：随时可以花一个全回合动作换招，冷却和战斗都不挡
        bool adaptive = man.TryGetProperty("adaptiveStyle", out var ad) && ad.ValueKind == JsonValueKind.True;
        confirm.Disabled = !dirty || (cooldown > 0 && !adaptive);
        buttons.AddChild(confirm);
        _list.AddChild(Ui.Pad(buttons, 0, 6, 0, 0));
        if (adaptive)
            _list.AddChild(Ui.Text(UiLanguage.T("Adaptive Style: you can change your readied maneuvers at any time, even in combat, as a full-round action."), Ui.TextStyle.Caption, Palette.TextMuted));
        if (cooldown > 0)
            _list.AddChild(Ui.Text(UiLanguage.F("Preparation cooldown: {0} min {1} s left", cooldown / 60, cooldown % 60), Ui.TextStyle.Caption, Palette.Danger));
        else if (dirty)
            _list.AddChild(Ui.Text(UiLanguage.F("Readied in the game now: {0}", current.Count == 0 ? UiLanguage.T("None") : string.Join(UiLanguage.T(", "), current.Select(id => byIdTryName(id)))), Ui.TextStyle.Caption, Palette.TextMuted));
    }

    static string Ordinal(int n) => UiLanguage.F("{0} (spell level tab)", n) is var s && !s.EndsWith("(spell level tab)") ? s : n switch { 1 => "1st", 2 => "2nd", 3 => "3rd", _ => $"{n}th" };

    bool LevelShown(JsonElement l) => _levelFilter < 0 || I(l, "level") == _levelFilter;

    void AugmentButton(string text, int value, bool enabled, string field = "points")
    {
        var button = new Button { Text = text, Disabled = !enabled, CustomMinimumSize = new Vector2(28, 0) };
        button.Pressed += () => Session.Request("psi-augment", new Dictionary<string, int> { [field] = value });
        _classInfo.AddChild(button);
    }

    static bool HasSecondAugment(JsonElement cls) =>
        cls.TryGetProperty("levels", out var levels) && levels.EnumerateArray().Any(l => l.TryGetProperty("spells", out var spells)
            && spells.EnumerateArray().Any(s => s.TryGetProperty("augment2", out var a) && a.ValueKind == JsonValueKind.Number && a.GetInt32() > 0));

    /// <summary>Request 781 item 1: a drop-down for each power that is manifested one way or another (psi-choice).</summary>
    void RenderPsiChoices(List<JsonElement> spells)
    {
        var row = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("h_separation", 12);
        row.AddThemeConstantOverride("v_separation", 4);
        foreach (var s in spells)
        {
            if (!s.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0) continue;
            int spell = I(s, "spell"), picked = I(s, "choice");
            var values = choices.EnumerateArray().Select(c => I(c, "value")).ToList();
            var box = new HBoxContainer();
            box.AddThemeConstantOverride("separation", 4);
            box.AddChild(Ui.Text(_info.GetValueOrDefault(spell)?.Name ?? spell.ToString(), Ui.TextStyle.Caption, Palette.TextSecondary));
            var option = new OptionButton { Name = $"PsiChoice_{spell}", FocusMode = FocusModeEnum.None };
            foreach (var c in choices.EnumerateArray()) option.AddItem(S(c, "label"));
            option.Selected = Math.Max(0, values.IndexOf(picked));
            option.ItemSelected += i => Session.Request("psi-choice", new { spell, value = values[(int)i] });
            box.AddChild(option);
            row.AddChild(box);
        }
        if (row.GetChildCount() > 0) _list.AddChild(row);
        else row.QueueFree();
    }

    void RenderCast(JsonElement cls, int classId, bool memorizes, List<JsonElement> levels)
    {
        _hint.Text = "Click a spell to cast it  ·  drag it to the action bar  ·  right-click for its description";
        RenderArm();
        _inCard.Clear();
        if (_knownKind.Length > 0 && !_buffPage) { RenderKnownLearn(cls, classId); RenderKnownControls(cls, classId); }
        if (!_buffPage) RenderPseudoDomain(cls, classId);
        bool powers = Prc(cls, out var prc);
        if (powers)
        {
            _hint.Text = UiLanguage.T("Click a power to manifest it  ·  drag it to the action bar  ·  right-click for its description");
            RenderPsiControls(prc);
            RenderPsiLearn(cls, classId);
        }
        bool any = false;
        foreach (var l in levels.Where(LevelShown))
        {
            int level = I(l, "level"), max = I(l, "max"), left = I(l, "left");
            // 便利性调整：0 环无限次（payload 的 unlimited 标记）
            bool unlimited = level == 0 && l.TryGetProperty("unlimited", out var ul) && ul.ValueKind == JsonValueKind.True;
            bool fiveE = l.TryGetProperty("fiveE", out var fv) && fv.ValueKind == JsonValueKind.True;
            var spells = l.GetProperty("spells").EnumerateArray().Where(x => !_inCard.Contains(I(x, "spell"))).ToList();
            if (spells.Count == 0) continue;
            any = true;
            bool psionic = _psionic;
            _list.AddChild(LevelHeader(level, left, max, psionic ? UiLanguage.T("Power points") : fiveE ? UiLanguage.T("Slots left") : memorizes ? UiLanguage.T("Prepared and ready") : UiLanguage.T("Slots left"), unlimited));
            var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            flow.AddThemeConstantOverride("h_separation", 6);
            flow.AddThemeConstantOverride("v_separation", 6);
            _list.AddChild(flow);
            foreach (var s in spells.Where(s => !HiddenSpells.LeftOut(HiddenSpells.Spell, I(s, "spell")) && !_inCard.Contains(I(s, "spell"))).OrderBy(s => _info.GetValueOrDefault(I(s, "spell"))?.Name))
            {
                int spell = I(s, "spell"), ready = I(s, "ready"), total = I(s, "total"), meta = I(s, "meta");
                if (meta != 0 && s.TryGetProperty("metaName", out var entryName) && entryName.GetString() is { Length: > 0 } en) _metaNames[meta] = en;
                bool freeCantrip = unlimited && meta == 0;
                string badge = freeCantrip ? "∞" : memorizes ? (total > 1 || ready != total ? $"{ready}/{total}" : "") : "";
                // Law of Sequence: an utterance still in effect waits until it ends.
                bool sequence = s.TryGetProperty("sequence", out var sq) && sq.ValueKind == JsonValueKind.True;
                // A16 native truename / shadow magic: the Law of Resistance today, a mystery's uses left and how it is used.
                var (nativeReady, nativeBadge, nativeTip) = NativeKnownCard(s);
                var tile = _powers.ContainsKey((classId, spell)) ? PowerTile(classId, spell)
                    : sequence ? SpellTile(spell, classId, meta, false, UiLanguage.T("Seq"), castable: true, tooltip: UiLanguage.T("Law of Sequence: this utterance is still in effect and can't be spoken again until it ends."))
                    : nativeBadge != null ? SpellTile(spell, classId, meta, nativeReady, nativeBadge, castable: true, tooltip: nativeTip)
                    : SpellTile(spell, classId, meta, freeCantrip || ready > 0, badge, castable: true);
                flow.AddChild(tile);
            }
            if (_psionic) RenderPsiChoices(spells);
        }
        var spontaneous = cls.TryGetProperty("spontaneous", out var sp) && sp.ValueKind == JsonValueKind.Array
            ? sp.EnumerateArray().ToList() : [];
        if (spontaneous.Count > 0)
        {
            any = true;
            bool song = cls.TryGetProperty("song", out var sung) && sung.ValueKind == JsonValueKind.True;
            _list.AddChild(Ui.Text(UiLanguage.T(song ? "Song of Deneir" : "Spontaneous conversion"), Ui.TextStyle.Caption, Palette.AccentDim.Lightened(0.3f)));
            var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            flow.AddThemeConstantOverride("h_separation", 6);
            flow.AddThemeConstantOverride("v_separation", 6);
            _list.AddChild(flow);
            foreach (var s in spontaneous)
            {
                int spell = I(s, "spell"), uses = I(s, "ready");
                flow.AddChild(SpellTile(spell, classId, 0, ready: uses > 0, badge: $"{UiLanguage.T(song ? "Sing" : "Convert")} {uses}", castable: true, spontaneous: true,
                    onClick: () => { if (uses > 0) Cast(spell, classId, 0, spontaneous: true); },
                    tooltip: UiLanguage.T(song ? "Cast without preparing it: a full round. Beyond the day's spells a Constitution check, or a headache."
                        : "Burn a prepared spell to cast this one instead (3.5 spontaneous conversion).")));
            }
        }
        if (!any)
        {
            var t = Ui.Text(powers ? "No powers known. Choose them with Learn powers above, or when you level up." : memorizes ? "No spells prepared. Open Prepare to choose spells, then rest." : "No spells known at this level.", Ui.TextStyle.Secondary);
            t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            t.CustomMinimumSize = new Vector2(360, 0);
            _list.AddChild(t);
        }
    }

    Control LevelHeader(int level, int left, int max, string what, bool unlimited = false)
    {
        var row = Ui.HBox(10);
        var title = Ui.Text(ShownLevelName(level).ToUpperInvariant(), Ui.TextStyle.Caption, Palette.AccentDim.Lightened(0.3f));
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
    /// <summary>
    /// 这个法术能不能放进当前正在编辑的方案：
    /// 敌对的不行；「自身」范围（P）的只能进自己的方案，编队友方案时也灰掉。
    /// </summary>
    bool BuffEligible(int spell)
    {
        if (_info.GetValueOrDefault(spell) is not { } i) return false;
        if (i.Hostile) return false;
        bool personal = i.Range.Equals("P", StringComparison.OrdinalIgnoreCase);
        // TargetType 位掩码：1 自身、2 单生物；0 按「自身」处理（与 Targets() 一致）
        if (BuffEditTarget == BuffSet.Self) return personal || i.TargetType == 0 || (i.TargetType & 3) != 0;
        return !personal && (i.TargetType & 2) != 0;
    }

    Control SpellTile(int spell, int classId, int meta, bool ready, string badge, bool castable, Action? onClick = null, string? tooltip = null, bool spontaneous = false, bool domain = false)
    {
        var info = _info.GetValueOrDefault(spell);
        // 「快速增益」页里，不能当 buff 用的法术灰掉，也不可拖进清单
        bool buffOk = !_buffPage || !_powers.ContainsKey((classId, spell)) && BuffEligible(spell);
        if (!buffOk) castable = false;
        var tile = new SpellTileControl { Name = "SpellTile", CustomMinimumSize = new Vector2(58, 72), MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand };
        if (!buffOk) tile.Modulate = new Color(1f, 1f, 1f, 0.32f);   // 灰掉：看得见但明显不可选
        tile.Drag = castable && !spontaneous ? new Godot.Collections.Dictionary { ["kind"] = "spell", ["spell"] = spell, ["class"] = classId, ["meta"] = meta, ["arg"] = _buffPage ? "" : ArmSlots.Current(_armSudden, _armInstant, _instantSub) } : null;
        tile.DragIcon = GameIcon(info?.Icon ?? "");
        bool selected = _selected.Spell == spell && _selected.Meta == meta;
        var normal = Styles.Box(selected ? new Color(0.2f, 0.17f, 0.11f) : Colors.Transparent, Palette.RadiusSmall, selected ? Palette.AccentDim : null, 1, 3, 3);
        var hover = Styles.Box(Palette.Bg3, Palette.RadiusSmall, Palette.AccentDim, 1, 3, 3);
        tile.AddThemeStyleboxOverride("panel", normal);
        tile.MouseEntered += () => { tile.AddThemeStyleboxOverride("panel", hover); Hover(spell, classId, meta); };
        tile.MouseExited += () => { tile.AddThemeStyleboxOverride("panel", normal); CancelHover(spell, classId, meta); };
        var v = Ui.VBox(4);
        v.MouseFilter = MouseFilterEnum.Ignore;
        tile.AddChild(v);
        var iconBox = new Control { CustomMinimumSize = new Vector2(40, 40), SizeFlagsHorizontal = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        var frame = new Panel { AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore };
        frame.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.5f), 6, domain ? Palette.Plot : meta != 0 ? Palette.Magic : ready ? Palette.LineStrong : Palette.Line, domain || meta != 0 ? 2 : 1, 0));
        iconBox.AddChild(frame);
        var icon = new TextureRect
        {
            // PRC8 leaves some mysteries without an icon (IconResRef ****): the system's sigil stands in.
            Texture = GameIcon(info?.Icon ?? "") ?? (_knownKind.Length > 0 ? Icons.Get("aura", 64) : null), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            AnchorRight = 1, AnchorBottom = 1, OffsetLeft = 3, OffsetTop = 3, OffsetRight = -3, OffsetBottom = -3, MouseFilter = MouseFilterEnum.Ignore,
            Modulate = ready ? Colors.White : new Color(0.45f, 0.45f, 0.5f, 0.8f),
        };
        iconBox.AddChild(icon);
        if (badge.Length > 0)
        {
            var b = Chip.Create(badge, domain ? Palette.Plot : ready ? Palette.Magic : Palette.TextMuted, solid: ready, fontSize: 10);
            b.AnchorLeft = b.AnchorRight = 1; b.AnchorTop = b.AnchorBottom = 1;
            b.GrowHorizontal = GrowDirection.Begin; b.GrowVertical = GrowDirection.Begin;
            b.OffsetRight = 4; b.OffsetBottom = 4;
            iconBox.AddChild(b);
        }
        if (meta != 0)
        {
            var m = Chip.Create(string.Join("", MetaNames.Where(x => (meta & x.Bit) != 0).Select(x => UiLanguage.T(x.Short))), Palette.Magic, solid: true, fontSize: 9);
            m.OffsetLeft = -4; m.OffsetTop = -4;
            iconBox.AddChild(m);
        }
        v.AddChild(iconBox);
        var name = Ui.Text(_knownKind.Length > 0 ? ShortName(info?.Name ?? $"Spell {spell}") : info?.Name ?? $"Spell {spell}", Ui.TextStyle.Small, ready ? Palette.Text : Palette.TextMuted, 10);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        // A long name ends in an ellipsis rather than losing both ends; the known-spell pages' long names (utterances'
        // "..., reverse") take two lines.
        bool twoLines = _knownKind.Length > 0;
        name.AutowrapMode = twoLines ? TextServer.AutowrapMode.Arbitrary : TextServer.AutowrapMode.Off;
        name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        name.CustomMinimumSize = new Vector2(54 * Math.Max(1f, Palette.FontScale), 0); // room for the same letters at a larger font size
        name.MaxLinesVisible = twoLines ? 2 : 1;
        v.AddChild(name);
        var metaText = meta != 0 ? $" ({MetaList(meta)})" : "";
        string footer = tooltip ?? (castable ? (ready ? UiLanguage.T("Click to cast  ·  drag to the action bar  ·  right-click: description") : UiLanguage.T("No uses left before resting.")) : "");
        string sub = info == null ? "" : (info.Innate == 0 ? UiLanguage.T("Cantrip") : info.Innate > 0 ? UiLanguage.F("Level {0}", info.Innate) : "") + (info.School.Length > 0 ? $" {info.School.ToLowerInvariant()}" : "") + metaText;
        tile.Tooltip = () => Tip.Card(info?.Name ?? $"Spell {spell}", sub, footer: footer, icon: GameIcon(info?.Icon ?? ""), width: 280);
        var action = onClick ?? (Action)(() => { if (castable && ready) Cast(spell, classId, meta, spontaneous); });
        tile.Clicked = () =>
        {
            if (Input.IsKeyPressed(Key.Ctrl))
            {
                HiddenSpells.Toggle(HiddenSpells.Spell, spell);
                Render();
                return;
            }
            action();
        };
        if (HiddenSpells.IsHidden(HiddenSpells.Spell, spell))
            tile.Modulate = new Color(1f, 1f, 1f, 0.35f);
        if (castable && !spontaneous) tile.RightClicked = () => ShowDescription(tile, spell);
        return tile;
    }

    /// <summary>
    /// The stolen spells' page: each held spell as a tile (its level, or a spell-like ability, as the badge); click casts it through
    /// the cast-stolen-spell feat, dragging puts that feat with the spell's sub on the action bar. The bar slot works while the
    /// spell is held; once it is cast or lost the slot has nothing to cast.
    /// </summary>
    void RenderStolen()
    {
        _levelTabs.Visible = _modeTabs.Visible = false;
        _classInfo.AddChild(Ui.Text(UiLanguage.T("Stolen spells"), Ui.TextStyle.Title));
        _hint.Text = _stolenCastable ? "Click a spell to cast it  ·  drag it to the action bar  ·  right-click for its description" : "You can't cast stolen spells yet.";
        var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        flow.AddThemeConstantOverride("h_separation", 6);
        flow.AddThemeConstantOverride("v_separation", 6);
        _list.AddChild(flow);
        foreach (var e in _stolen.OrderBy(e => e.TryGetProperty("sla", out var x) && x.ValueKind == JsonValueKind.True).ThenByDescending(e => I(e, "level")))
        {
            int spell = I(e, "spell"), sub = I(e, "sub"), left = I(e, "left");
            bool sla = e.TryGetProperty("sla", out var sv) && sv.ValueKind == JsonValueKind.True;
            string badge = sla ? UiLanguage.T("SLA") : UiLanguage.F("L{0}", I(e, "level"));
            string footer = UiLanguage.F("Caster level {0}  ·  lost in {1}", I(e, "casterLevel"), Clock(left))
                + "\n" + (_stolenCastable ? UiLanguage.T("Click to cast  ·  drag to the action bar  ·  right-click: description") : UiLanguage.T("You can't cast stolen spells yet."));
            var tile = SpellTile(spell, StolenClass, 0, _stolenCastable, badge, castable: true, onClick: () => { if (_stolenCastable) CastStolen(spell); }, tooltip: footer);
            ((SpellTileControl)tile).Drag = new Godot.Collections.Dictionary { ["kind"] = "feat", ["feat"] = _stolenFeat, ["id"] = _stolenFeat, ["sub"] = StolenSlots.Sub(spell) };
            flow.AddChild(tile);
        }
    }

    /// <summary>Shows the stolen spells' page (captures).</summary>
    internal void ShowStolen() { if (_stolen.Count > 0) _classTabs.Select(_classTabs.Count - 1); }

    static string Clock(int seconds) => seconds >= 60 ? $"{seconds / 60}:{seconds % 60:00}" : UiLanguage.F("{0} s", seconds);

    /// <summary>The first held stolen spell of this spell, as an action bar slot (the feat and its sub); null when none is held.</summary>
    BarSlot? StolenSlot(int spell)
    {
        foreach (var e in _stolen)
            if (I(e, "spell") == spell) return new BarSlot { Kind = "feat", Id = _stolenFeat, Sub = I(e, "sub") };
        return null;
    }

    void CastStolen(int spell)
    {
        if (StolenSlot(spell) is { } slot) Casting.CastByFeat(slot.Id, slot.Sub, spell);
    }

    void Cast(int spell, int classId, int meta, bool spontaneous = false)
    {
        Casting.Cast(spell, classId, meta, spontaneous);
        // Uses left change once the spell goes off.
        // 不再定时轮询：服务端在法术书内容变化时会主动推送 "spellbook"（AbilityRequests 比对 JSON），
        // 定时请求只会让服务端反复重建几百个法术的数据并让客户端重画整本书。
    }

    /// <summary>
    /// 悬停选中：停够 <see cref="HoverDelay"/> 才真的换详情。
    /// 鼠标从一格掠到详情栏的路上会经过别的格子，立刻换会导致详情乱跳、按钮点错法术。
    /// </summary>
    void Hover(int spell, int classId, int meta)
    {
        if (_detailHovered) return;
        if (_selected == (spell, classId, meta)) { _pending = null; return; }
        _pending = (spell, classId, meta);
        _hoverLeft = HoverDelay;
    }

    /// <summary>离开某格时，如果正等着换到它，就取消排队。</summary>
    void CancelHover(int spell, int classId, int meta)
    {
        if (_pending is { } p && p == (spell, classId, meta)) _pending = null;
    }

    public override void _Process(double delta)
    {
        // 只有指针「停住」才算数：移动中一直重置计时。
        // 这样从法术格滑到详情栏（中途掠过别的格子）不会把详情换掉。
        var mouse = GetGlobalMousePosition();
        bool moved = mouse != _lastMouse;
        _lastMouse = mouse;
        if (_pending is not { } p) return;
        if (moved) { _hoverLeft = HoverDelay; return; }
        _hoverLeft -= delta;
        if (_hoverLeft > 0) return;
        _pending = null;
        Select(p.Spell, p.Class, p.Meta);
    }

    /// <summary>右键法术格弹出的说明卡：贴在图标下方（下面放不下就翻到上方）。</summary>
    PopupPanel? _descPopup;
    int _descSpell = -1;

    void ShowDescription(Control tile, int spell)
    {
        _descSpell = spell;
        if (!_descriptions.ContainsKey(spell))
        {
            // 招式按 feat 取说明（PRC 把招式描述放在 feat.2da 的 DESCRIPTION），普通法术按 spell
            if (_maneuverFeat.TryGetValue(spell, out int feat))
                Session.Request("chargen-describe", new { kind = "feat", id = feat });
            else
                Session.Request("chargen-describe", new { kind = "spell", id = spell });
        }

        if (_descPopup == null)
        {
            _descPopup = new PopupPanel();
            AddChild(_descPopup);
        }
        FillDescription();

        var r = tile.GetGlobalRect();
        _descPopup.ResetSize();                       // 让弹窗按内容算好大小再定位
        var size = _descPopup.Size;
        var screen = GetViewportRect().Size;
        float x = Math.Clamp(r.Position.X, 8f, Math.Max(8f, screen.X - size.X - 8f));
        float y = r.End.Y + 6f;
        if (y + size.Y > screen.Y - 8f) y = Math.Max(8f, r.Position.Y - size.Y - 6f);   // 下面放不下就翻到上面
        _descPopup.Position = new Vector2I((int)x, (int)y);
        _descPopup.Popup();
    }

    void FillDescription()
    {
        if (_descPopup == null) return;
        foreach (var c in _descPopup.GetChildren()) { _descPopup.RemoveChild(c); c.QueueFree(); }

        var pad = new MarginContainer();
        pad.AddThemeConstantOverride("margin_left", 12);
        pad.AddThemeConstantOverride("margin_right", 12);
        pad.AddThemeConstantOverride("margin_top", 10);
        pad.AddThemeConstantOverride("margin_bottom", 10);
        _descPopup.AddChild(pad);

        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(320, 190),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        pad.AddChild(scroll);

        string text = _descriptions.TryGetValue(_descSpell, out var d) && d.Length > 0 ? d : UiLanguage.T("(Fetching the description…)");
        var label = Ui.Text(text, Ui.TextStyle.Reading, null, 15);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(300, 0);
        scroll.AddChild(label);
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

    /// <summary>
    /// The Sudden feats and Instant Metamagic above the spells: switches that arm metamagic for the next spell (the server
    /// keeps what is armed), with uses left. A spell dragged to the action bar while some are armed arms them again each time.
    /// </summary>
    void RenderArm()
    {
        if (_armSudden.Count == 0 && _armInstant.Count == 0) return;
        _metaRow.AddChild(Ui.Text("Next spell", Ui.TextStyle.Caption));
        foreach (var arm in _armSudden)
        {
            var a = arm;
            string uses = a.Left < 0 ? "" : $" {a.Left}";
            a = a with { Name = UiLanguage.T(a.Name) };
            var b = ArmButton(a.Name + uses, a.On, GameIcon(a.Icon),
                a.On ? UiLanguage.F("{0} waits on your next spell", a.Name) : a.Left == 0 ? UiLanguage.F("No uses of {0} left.", a.Name) : UiLanguage.F("Put {0} on your next spell", a.Name));
            b.Disabled = !a.On && a.Left == 0;
            int feat = a.Feat;
            b.Pressed += () => Session.Request("use-feat", new { feat, sub = 0, target = (long)Session.ControlledId });
            _metaRow.AddChild(b);
        }
        foreach (var f in _armInstant)
        {
            var menu = new MenuButton { Text = (_instantSub != 0 ? $"{f.Name}: {_instantName}" : f.Name) + (f.Left < 0 ? "" : $" {f.Left}"), FocusMode = FocusModeEnum.None,
                TooltipText = UiLanguage.T("Choose the metamagic your next spell takes without a higher slot"), Disabled = f.Left == 0 || f.Choices.Length == 0 };
            menu.AddThemeFontSizeOverride("font_size", Palette.FontSmall);
            var on = Styles.Box(Palette.Magic with { A = 0.18f }, 12, Palette.Magic, 1, 10, 4);
            menu.AddThemeStyleboxOverride("normal", _instantSub != 0 ? on : Styles.Box(new Color(0, 0, 0, 0.25f), 12, Palette.LineStrong, 1, 10, 4));
            var popup = menu.GetPopup();
            foreach (var (sub, name) in f.Choices) popup.AddItem(name, sub);
            int feat = f.Feat;
            popup.IdPressed += id => Session.Request("use-feat", new { feat, sub = (int)id, target = (long)Session.ControlledId });
            _metaRow.AddChild(menu);
        }
        if (_armSudden.Any(a => a.On) || _instantSub != 0)
            _hint.Text = UiLanguage.T("Armed metamagic goes on the next spell you cast  ·  drag a spell now to keep it on that action bar slot");
    }

    Button ArmButton(string text, bool on, Texture2D? icon, string tooltip)
    {
        var b = new Button { Text = text, ToggleMode = true, ButtonPressed = on, FocusMode = FocusModeEnum.None, TooltipText = tooltip, Icon = icon, ExpandIcon = true };
        b.AddThemeConstantOverride("icon_max_width", 18);
        b.AddThemeFontSizeOverride("font_size", Palette.FontSmall);
        var lit = Styles.Box(Palette.Magic with { A = 0.18f }, 12, Palette.Magic, 1, 10, 4);
        b.AddThemeStyleboxOverride("normal", Styles.Box(new Color(0, 0, 0, 0.25f), 12, Palette.LineStrong, 1, 10, 4));
        b.AddThemeStyleboxOverride("hover", Styles.Box(Palette.Bg3, 12, Palette.AccentDim, 1, 10, 4));
        b.AddThemeStyleboxOverride("pressed", lit);
        b.AddThemeStyleboxOverride("hover_pressed", lit);
        b.Toggled += _ => b.SetPressedNoSignal(on);   // the server says what is armed; the book comes back with it
        return b;
    }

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
                _pickNames[I(m, "meta")] = metaName;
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
            if (l.TryGetProperty("domainKept", out var dk) && dk.ValueKind == JsonValueKind.True)
            {
                bool taken = slots.Any(s => s.TryGetProperty("domain", out var d) && d.ValueKind == JsonValueKind.True);
                var kept = Ui.Text(taken ? UiLanguage.T("The gold-marked slot holds this level's domain spell.") : UiLanguage.T("The last slot of this level (gold) is kept for a domain spell; no other spell can take it."), Ui.TextStyle.Caption, Palette.Plot);
                kept.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                _list.AddChild(kept);
            }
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
                : $"{(spellbook ? UiLanguage.T("From your spellbook") : UiLanguage.T("Available"))}{(_meta != 0 ? $" · " + UiLanguage.F("level {0} spells, {1}", baseLevel, MetaCaption.Of(_picks.Select(p => p.Meta), m => _pickNames.TryGetValue(m, out var n) ? UiLanguage.T(n).ToLowerInvariant() : null)) : "")}", Ui.TextStyle.Caption);
            _list.AddChild(cap);
            var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            flow.AddThemeConstantOverride("h_separation", 8);
            flow.AddThemeConstantOverride("v_separation", 8);
            _list.AddChild(flow);
            // The domain slots (gold) take only the level's domain spells; the other spells take the plain slots.
            var keptSpells = l.TryGetProperty("keptSpells", out var ks) && ks.ValueKind == JsonValueKind.Array ? ks.EnumerateArray().Select(x => x.GetInt32()).ToHashSet() : new HashSet<int>();
            bool IsDomain(JsonElement s) => s.TryGetProperty("domain", out var d) && d.ValueKind == JsonValueKind.True;
            var freeSlots = slots.Where(s => I(s, "spell") < 0).ToList();
            int freeDomain = freeSlots.Where(IsDomain).Select(s => I(s, "index")).DefaultIfEmpty(-1).First();
            int freePlain = freeSlots.Where(s => !IsDomain(s)).Select(s => I(s, "index")).DefaultIfEmpty(-1).First();
            foreach (var sp in available.Where(x => !HiddenSpells.LeftOut(HiddenSpells.Spell, x)).OrderBy(sp => _info.GetValueOrDefault(sp)?.Name))
            {
                bool isKept = keptSpells.Contains(sp);
                // a domain spell prefers a free domain slot and may use a plain one; any other spell never takes a domain slot
                int spell = sp, lvl = level, slot = isKept ? (freeDomain >= 0 ? freeDomain : freePlain) : freePlain;
                flow.AddChild(SpellTile(sp, classId, _meta, ready: slot >= 0, badge: isKept ? UiLanguage.T("Domain") : "", castable: false,
                    onClick: () => { if (slot >= 0) Memorize(classId, lvl, slot, spell, _meta); },
                    tooltip: slot >= 0 ? (isKept && slot == freeDomain ? "Click to prepare it in the gold domain slot." : "Click to prepare it in the next free slot.")
                        : freeDomain >= 0 ? "The free slot is a gold domain slot: only a domain spell can go there." : "Every slot of this level is full: click a prepared slot to empty it.",
                    domain: isKept));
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
        // A domain slot is gold-edged, gold-tinted and carries a corner mark, so it cannot be mistaken for a plain slot.
        var normal = Styles.Box(domain ? Palette.Plot with { A = 0.18f } : spell >= 0 ? new Color(0, 0, 0, 0.5f) : new Color(1, 1, 1, 0.03f), 6, border, domain ? 2 : 1, 3);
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
            b.MouseEntered += () => Hover(spell, classId, meta);
            var metaText = meta != 0 ? " · " + MetaList(meta) : "";
            b.Tooltip = () => Tip.Card(info.Name, (domain ? UiLanguage.T("Domain slots") : UiLanguage.F("{0} slots", LevelName(level))) + metaText,
                footer: (ready ? UiLanguage.T("Ready to cast.") : UiLanguage.T("Prepared: usable after resting.")) + "  " + UiLanguage.T("Click to clear this slot."), icon: GameIcon(info.Icon), width: 260);
        }
        else
        {
            var plus = Ui.Text("+", Ui.TextStyle.Title, Palette.TextMuted, 22);
            plus.HorizontalAlignment = HorizontalAlignment.Center;
            plus.VerticalAlignment = VerticalAlignment.Center;
            plus.AnchorRight = plus.AnchorBottom = 1;
            b.AddChild(plus);
            b.TooltipText = domain ? UiLanguage.T("Empty domain slot: prepare a domain spell") : UiLanguage.F("Empty level-{0} slot: click a spell below to prepare it", LevelName(level));
        }
        if (domain)
        {
            var tag = Ui.Text(UiLanguage.T("Domain"), Ui.TextStyle.Caption, Palette.Plot, 10);
            tag.OffsetLeft = 4; tag.OffsetTop = 1; tag.MouseFilter = MouseFilterEnum.Ignore;
            b.AddChild(tag);
        }
        return b;
    }

    void Memorize(int classId, int level, int slot, int spell, int meta)
    {
        Session.Request("spell-memorize", new { @class = classId, level, slot, spell, meta });
    }

    // ------------------------------------------------------------------ detail pane

    // ------------------------------------------------------------------ one-click buff page

    /// <summary>
    /// 「快速增益」页：法术书只在这里**编辑方案**，施放在快捷施法栏上做。
    /// 每个目标一份方案——先选「自己」或某个队友，再把左边的法术拖进右边。
    /// </summary>
    void RenderBuffs()
    {
        foreach (var c in _detail.GetChildren()) { _detail.RemoveChild(c); c.QueueFree(); }

        // 只放名字标签，纯切换，不加任何说明文字
        var others = (PartySource?.Invoke() ?? Array.Empty<Vitals>()).Where(p => !p.Dead).ToList();
        var tabs = new HFlowContainer();
        tabs.AddThemeConstantOverride("h_separation", 6);
        tabs.AddThemeConstantOverride("v_separation", 4);
        tabs.AddChild(Ui.Button(UiLanguage.T("Myself"), () => { BuffEditTarget = BuffSet.Self; Render(); },
            BuffEditTarget == BuffSet.Self ? "PrimaryButton" : "GhostButton"));
        bool shortNames = others.Count > 1;   // 队友多于一个时标签只留前两个字，省横向空间
        foreach (var v in others)
        {
            var name = v.Name;
            var label = shortNames && name.Length > 2 ? name[..2] : name;
            var b = Ui.Button(label, () => { BuffEditTarget = name; Render(); },
                BuffEditTarget == name ? "PrimaryButton" : "GhostButton");
            b.TooltipText = name;             // 完整名字放 tooltip 里
            tabs.AddChild(b);
        }
        _detail.AddChild(tabs);

        var entries = BuffSet.Plan(BuffEditTarget);

        _detail.AddChild(new Divider { Color = Palette.AccentDim, CustomMinimumSize = new Vector2(0, 1) });

        // 拖放区
        var zone = new BuffZone { CustomMinimumSize = new Vector2(0, 46), MouseFilter = MouseFilterEnum.Stop };
        zone.AddThemeStyleboxOverride("panel",
            Styles.Box(Palette.AccentDim with { A = 0.10f }, 6, Palette.AccentDim with { A = 0.55f }, 1, 0));
        var hint = Ui.Text(entries.Count == 0 ? UiLanguage.T("Drag spells from the left here") : UiLanguage.F("{0} in the plan; drag more in", entries.Count), Ui.TextStyle.Caption, Palette.TextMuted);
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        hint.VerticalAlignment = VerticalAlignment.Center;
        hint.MouseFilter = MouseFilterEnum.Ignore;
        zone.AddChild(hint);
        zone.Dropped = (spell, cls) =>
        {
            if (!BuffEligible(spell)) return;   // 灰掉的（敌对 / 自身型法术给队友）不接受拖放
            if (!BuffSet.Contains(BuffEditTarget, spell, cls)) BuffSet.Toggle(BuffEditTarget, spell, cls, 255);
            RenderBuffs();
        };
        _detail.AddChild(zone);

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _detail.AddChild(scroll);
        var list = Ui.VBox(4);
        list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(list);

        if (entries.Count == 0)
        {
            list.AddChild(Ui.Text(UiLanguage.T("The plan is still empty."), Ui.TextStyle.Caption, Palette.TextMuted));
            return;
        }

        foreach (var e in entries)
        {
            var info = _info.GetValueOrDefault(e.Spell);
            var row = new PanelContainer();
            row.AddThemeStyleboxOverride("panel",
                Styles.Box(new Color(0, 0, 0, 0.30f), Palette.RadiusSmall, Palette.Line with { A = 0.30f }, 1, 8, 4));
            var h = Ui.HBox(8);
            row.AddChild(h);
            // 图标要和法术格一个画法：外面套固定尺寸的框，贴图锚在框里内缩 3 像素。
            // 直接给 TextureRect 设 CustomMinimumSize 是不行的——IgnoreSize 下它按贴图原尺寸铺，
            // 64×64 的图标会溢出到整行，看起来像一张奇怪的大花框。
            var iconBox = new Control { CustomMinimumSize = new Vector2(32, 32), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
            var iconFrame = new Panel { AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore };
            iconFrame.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.5f), 5, Palette.Line, 1, 0));
            iconBox.AddChild(iconFrame);
            iconBox.AddChild(new TextureRect
            {
                Texture = info is { } inf ? GameIcon(inf.Icon) : null,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                AnchorRight = 1, AnchorBottom = 1, OffsetLeft = 3, OffsetTop = 3, OffsetRight = -3, OffsetBottom = -3,
                MouseFilter = MouseFilterEnum.Ignore,
            });
            h.AddChild(iconBox);            var name = Ui.Text(info?.Name ?? $"#{e.Spell}", Ui.TextStyle.Strong, Palette.Text, 14);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            name.CustomMinimumSize = new Vector2(120, 0);
            h.AddChild(name);
            var del = Ui.Button(UiLanguage.T("Remove"), () => { BuffSet.Toggle(BuffEditTarget, e.Spell, e.Class, e.Meta); RenderBuffs(); }, "GhostButton");
            del.TooltipText = UiLanguage.T("Remove it from the plan (the spell itself is not affected)");
            h.AddChild(del);
            list.AddChild(row);
        }
    }

    void RenderDetail()
    {
        if (_detail == null) return;
        if (_buffPage) { RenderBuffs(); return; }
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
            if (metas.Count > 0) facts.AddChild(Ui.Stat(UiLanguage.T("Metamagic"), MetaList(info.Metamagic)));
        }
        if (_selected.Meta != 0) facts.AddChild(Ui.Stat(UiLanguage.T("Prepared as"), MetaList(_selected.Meta), Palette.Magic));
        RenderAmount(facts, _selected.Class, info.Spell);   // request 197: the number a power is manifested with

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
            bool stolen = sel.Class == StolenClass;
            bool power = _powers.TryGetValue((sel.Class, sel.Spell), out var by);
            var cast = Ui.Button("Cast", () => { if (stolen) CastStolen(sel.Spell); else if (power) Casting.CastByFeat(by.Feat, by.Sub, sel.Spell); else Cast(sel.Spell, sel.Class, sel.Meta); }, "PrimaryButton", "magic");
            cast.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            cast.TooltipText = "Cast this spell (pick a target if it needs one)";
            if (stolen && !_stolenCastable) cast.Disabled = true;
            actions.AddChild(cast);
            var quick = IconButton.Create("menu", "Add to the quickbar", 36, 18, () =>
            {
                if (power) AddSlotToQuickbar?.Invoke(new BarSlot { Kind = "feat", Id = by.Feat, Sub = by.Sub });
                else if (!stolen) AddToQuickbar?.Invoke(sel.Spell, sel.Class);
                else if (StolenSlot(sel.Spell) is { } slot) AddSlotToQuickbar?.Invoke(new BarSlot { Kind = "feat", Id = slot.Id, Sub = StolenSlots.Sub(sel.Spell) });
            });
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

    /// <summary>「一键 buff」清单的拖放区：接受法术格拖来的 {"kind":"spell","spell":id,"class":cls}。</summary>
    partial class BuffZone : PanelContainer
    {
        public Action<int, int>? Dropped;

        public override bool _CanDropData(Vector2 atPosition, Variant data) => SpellFromDrag(data) is not null;

        public override void _DropData(Vector2 atPosition, Variant data)
        {
            if (SpellFromDrag(data) is not { } d) return;
            Dropped?.Invoke(d.Spell, d.Class);
        }
    }

    /// <summary>从拖放数据里取法术；不是法术拖拽就返回 null。</summary>
    static (int Spell, int Class)? SpellFromDrag(Variant data)
    {
        if (data.VariantType != Variant.Type.Dictionary) return null;
        var d = data.AsGodotDictionary();
        if (d.TryGetValue("kind", out var kind) && kind.AsString() != "spell") return null;
        if (!d.TryGetValue("spell", out var sp)) return null;
        int spell = sp.AsInt32();
        if (spell <= 0) return null;
        int cls = d.TryGetValue("class", out var c) ? c.AsInt32() : -1;
        return (spell, cls);
    }

    /// <summary>A spell tile: click (on release, when not dragged), right-click, and drag with a spell payload.</summary>
    internal partial class SpellTileControl : TipPanel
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
