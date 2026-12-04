using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Game.Progression;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI.CharGen;

/// <summary>
/// The class planner (职业规划器规格.md §4.5): lay out levels ahead of time, every level checked by the server's rules.
/// Left: the levels, each marked when the rules refuse it or it is built on a refused one. Middle: the selected level's
/// class, ability, options, skills, feats and spells (the same steps as level-up, <see cref="LevelSteps"/>). Right: pinned
/// target classes with each requirement's figures and the earliest level. The server works it out ("classplan" /
/// "classplan-result", <see cref="ClassPlanRequests"/>) on copies; plans are saved here, in the player's own folder.
/// </summary>
public partial class ClassPlannerWindow : UiTheme.Window
{
    enum Tab { Class, Ability, Options, Skills, Feats, Spells }
    static readonly string[] TabNames = { "Class", "Ability", "Class options", "Skills", "Feats", "Spells" };

    public ClientSession Session = null!;
    /// <summary>Where plans are saved (the player's user folder).</summary>
    public string Folder = "";
    ChargenModel? _model;
    LevelSteps? _steps;
    ClassPlanFile _file = new();
    int _selected;
    Tab _tab;
    JsonElement? _result;
    LevelPlanView? _plan;
    readonly ClassCards _classCards = new();
    LineEdit _name = null!;
    VBoxContainer _levels = null!, _middle = null!, _right = null!;
    Label _status = null!;
    // The description card above the targets: what the entry the player points at or picks does (as in level-up).
    PanelContainer _descCard = null!;
    Label _descTitle = null!;
    RichTextLabel _desc = null!;
    TextureRect _descIcon = null!;
    Control _descIconFrame = null!;
    readonly Dictionary<(string, int), (string Name, string Text)> _descCache = new();
    (string, int) _describing;
    /// <summary>A choice to hand <see cref="LevelSteps"/> while no level is selected.</summary>
    readonly LevelChoice _none = new();

    public static ClassPlannerWindow Create(ClientSession session, string? folder = null)
    {
        var w = Create<ClassPlannerWindow>("Class planner", new Vector2(1320, 720));
        w.Session = session;
        w.Folder = folder ?? DefaultFolder();
        w.Material = null;
        w.AnchorLeft = w.AnchorRight = w.AnchorTop = w.AnchorBottom = 0.5f;
        w.OffsetLeft = -660; w.OffsetRight = 660; w.OffsetTop = -360; w.OffsetBottom = 360;
        return w;
    }

    /// <summary>classplans/ in the player's user folder (the sandbox in development runs), found the way the rest of the client finds it.</summary>
    public static string DefaultFolder()
    {
        try
        {
            var cfg = OpenWinter.Content.LocalConfig.Find(ProjectSettings.GlobalizePath("res://"))
                ?? OpenWinter.Content.LocalConfig.Detect(System.IO.Path.Combine(OS.GetUserDataDir(), "userdata"));
            if (cfg != null) return System.IO.Path.Combine(cfg.WriteRoot ?? cfg.UserRoot, "classplans");
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException) { }
        return System.IO.Path.Combine(OS.GetUserDataDir(), "classplans");
    }

    /// <summary>
    /// Opens the planner from anywhere: the one window under <paramref name="host"/> (made the first time). With a
    /// <paramref name="character"/> it plans that new character (character creation); without, the controlled character.
    /// <paramref name="model"/> saves asking the server for the "chargen-data" the caller already has.
    /// </summary>
    public static ClassPlannerWindow Show(Node host, ClientSession session, NewCharacter? character = null, ChargenModel? model = null)
    {
        var w = host.GetChildren().OfType<ClassPlannerWindow>().FirstOrDefault();
        if (w == null) { w = Create(session); host.AddChild(w); }
        if (model != null && w._model == null) w.UseModel(model);
        if (character != null) w.Open(character); else w.Open();
        return w;
    }

    void UseModel(ChargenModel model)
    {
        _model = model;
        _steps = new LevelSteps
        {
            Model = _model, Content = Session.Content, Choice = () => Current ?? _none, Plan = () => _plan,
            Changed = () => { Send(); Render(); }, Recommend = Recommend, Describe = Describe,
        };
    }

    public override void _Ready()
    {
        Theme = GameTheme.Theme;
        var root = Ui.VBox(10);
        root.SizeFlagsHorizontal = root.SizeFlagsVertical = SizeFlags.ExpandFill;
        Body.AddChild(root);

        var top = Ui.HBox(8);
        root.AddChild(top);
        top.AddChild(Ui.Text("Plan", Ui.TextStyle.Strong));
        _name = new LineEdit { CustomMinimumSize = new Vector2(260, 0), PlaceholderText = UiLanguage.T("Plan name") };
        _name.TextChanged += t => _file.Name = t;
        top.AddChild(_name);
        top.AddChild(Ui.Button("Save", Save));
        top.AddChild(Ui.Button("Load", ShowLoadMenu));
        top.AddChild(Ui.Ghost("Start over", () => { _file = new ClassPlanFile { Module = Session.ModuleName, ExistingName = _file.ExistingName, NewStart = _file.NewStart }; Select(0); }));
        top.AddChild(Ui.Spacer());
        _status = Ui.Text("", Ui.TextStyle.Small);
        top.AddChild(_status);

        var columns = Ui.HBox(12);
        columns.SizeFlagsVertical = SizeFlags.ExpandFill;
        root.AddChild(columns);
        _levels = Column(columns, 250, false);
        _middle = Ui.VBox(8);
        _middle.SizeFlagsHorizontal = _middle.SizeFlagsVertical = SizeFlags.ExpandFill;
        columns.AddChild(_middle);
        var rightSide = Ui.VBox(8);
        rightSide.CustomMinimumSize = new Vector2(330, 0);
        rightSide.SizeFlagsHorizontal = SizeFlags.Fill;
        columns.AddChild(rightSide);
        BuildDescriptionCard(rightSide);
        _right = Column(rightSide, 330, true);

        var note = Ui.Text("PRC8 scripts may take a level back when it is gained (for example too many choices); the planner can't foresee that.", Ui.TextStyle.Caption, Palette.Warning);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        root.AddChild(note);
        Session.NotifyReceived += OnNotify;
    }

    void BuildDescriptionCard(Container parent)
    {
        _descCard = new PanelContainer { Visible = false, CustomMinimumSize = new Vector2(0, 190) };
        _descCard.AddThemeStyleboxOverride("panel", Styles.Card(12));
        parent.AddChild(_descCard);
        var box = Ui.VBox(8);
        _descCard.AddChild(box);
        var title = Ui.HBox(10);
        box.AddChild(title);
        var frame = new PanelContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        frame.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.45f), Palette.RadiusSmall, Palette.AccentDim, 1, 2));
        _descIcon = new TextureRect { CustomMinimumSize = new Vector2(40, 40), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered };
        frame.AddChild(_descIcon);
        _descIconFrame = frame;
        title.AddChild(frame);
        _descTitle = Ui.Text("", Ui.TextStyle.Strong);
        _descTitle.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _descTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _descTitle.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _descTitle.CustomMinimumSize = new Vector2(120, 0);
        title.AddChild(_descTitle);
        _desc = new RichTextLabel { SizeFlagsVertical = SizeFlags.ExpandFill, ScrollActive = true, FitContent = false, BbcodeEnabled = false, CustomMinimumSize = new Vector2(0, 110) };
        _desc.AddThemeFontOverride("normal_font", Fonts.Reading);
        _desc.AddThemeFontSizeOverride("normal_font_size", Palette.Scaled(15));
        _desc.AddThemeColorOverride("default_color", Palette.Text);
        box.AddChild(_desc);
    }

    /// <summary>Shows the description of a feat, spell, maneuver (a spell), skill or class; asks the server for it the first time.</summary>
    void Describe(string kind, int id)
    {
        _describing = (kind, id);
        if (_descCache.ContainsKey((kind, id))) ShowDescription((kind, id));
        else Session.Request("chargen-describe", new { kind, id });
    }

    void ShowDescription((string Kind, int Id) key)
    {
        var (name, text) = _descCache[key];
        string icon = key.Kind switch
        {
            "feat" => _model?.Feats.GetValueOrDefault(key.Id)?.Icon ?? "",
            "spell" => _model?.Spells.GetValueOrDefault(key.Id)?.Icon ?? "",
            "skill" => _model?.Skills.GetValueOrDefault(key.Id)?.Icon ?? "",
            "domain" => _model?.Domains.GetValueOrDefault(key.Id)?.Icon ?? "",
            "class" => _model?.Classes.GetValueOrDefault(key.Id)?.Icon ?? "",
            _ => "",
        };
        var tex = ChargenModel.Icon(Session.Content, icon);
        _descTitle.Text = NwnText.Strip(name);
        _desc.Text = NwnText.Strip(text);
        _desc.ScrollToLine(0);
        _descIcon.Texture = tex;
        _descIconFrame.Visible = tex != null;
        _descCard.Visible = true;
    }

    static VBoxContainer Column(BoxContainer parent, int width, bool scroll)
    {
        var box = Ui.VBox(6);
        box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        if (!scroll)
        {
            box.CustomMinimumSize = new Vector2(width, 0);
            box.SizeFlagsHorizontal = SizeFlags.Fill;
            parent.AddChild(box);
            return box;
        }
        var s = new ScrollContainer { CustomMinimumSize = new Vector2(width, 0), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        s.SizeFlagsVertical = SizeFlags.ExpandFill;
        s.AddChild(box);
        parent.AddChild(s);
        return box;
    }

    /// <summary>Plans the controlled character's next levels.</summary>
    public void Open()
    {
        _file = new ClassPlanFile { Module = Session.ModuleName, ExistingName = Session.Controlled?.DisplayName };
        Begin();
    }

    /// <summary>Plans a character that isn't made yet (character creation's race, abilities and so on).</summary>
    public void Open(NewCharacter character)
    {
        _file = new ClassPlanFile { Module = Session.ModuleName, NewStart = character };
        Begin();
    }

    void Begin()
    {
        Visible = true;
        _name.Text = _file.Name;
        if (_model == null) Session.Request("chargen-data");
        Select(0);
    }

    // ---- Server --------------------------------------------------------------------------

    void Send(bool auto = false)
    {
        _status.Text = UiLanguage.T("Working it out…");
        Session.Request("classplan", new { plan = _file.ToJson(), selected = _selected, auto });
    }

    void OnNotify(NotifyMessage m)
    {
        switch (m.Kind)
        {
            case "chargen-data":
                if (_model != null) return;
                UseModel(ChargenModel.Parse(m.Json));
                if (Visible) Render();
                break;
            case "chargen-describe":
            {
                using var doc = JsonDocument.Parse(m.Json);
                var r = doc.RootElement;
                var key = (r.GetProperty("kind").GetString() ?? "", r.GetProperty("id").GetInt32());
                _descCache[key] = (r.GetProperty("name").GetString() ?? "", r.GetProperty("text").GetString() ?? "");
                if (_describing == key && Visible) ShowDescription(key);
                break;
            }
            case "classplan-result" when Visible:
            {
                var root = JsonDocument.Parse(m.Json).RootElement.Clone();
                _result = root;
                _plan = root.TryGetProperty("plan", out var p) && p.ValueKind == JsonValueKind.Object ? LevelPlanView.Parse(p) : null;
                if (_plan?.Auto is { } auto && Current != null) _file.Levels[_selected] = LevelChoice.FromJson(auto);
                if (root.TryGetProperty("start", out var st) && st.ValueKind == JsonValueKind.Object && _file.ExistingLevel == 0)
                    _file.ExistingLevel = st.GetProperty("level").GetInt32();
                _status.Text = "";
                Render();
                break;
            }
        }
    }

    // ---- Editing -------------------------------------------------------------------------

    /// <summary>The selected level's choice; null on "the next level".</summary>
    LevelChoice? Current => _selected >= 0 && _selected < _file.Levels.Count ? _file.Levels[_selected] : null;

    void Select(int index)
    {
        _selected = Math.Clamp(index, 0, _file.Levels.Count);
        if (_tab != Tab.Class && Current == null) _tab = Tab.Class;
        _plan = null;
        Send();
        Render();
    }

    void SetClass(int cls)
    {
        if (Current == null)
        {
            if (_file.Levels.Count >= ClassPlanner.MaxLevels) return;
            _file.Levels.Add(new LevelChoice { Class = cls });
        }
        else if (Current.Class != cls) _file.Levels[_selected] = new LevelChoice { Class = cls };
        _plan = null;
        Send();
        Render();
    }

    void Recommend(string part)
    {
        if (Current is not { } c) return;
        if (part is "skills" or "all") c.Skills.Clear();
        if (part is "feats" or "all") c.Feats.Clear();
        if (part is "spells" or "all") c.Spells.Clear();
        Send(auto: true);
    }

    /// <summary>Another level of the same class after this one, with the same skills (feats and spells are left to choose).</summary>
    void Repeat()
    {
        if (Current is not { } c || _file.Levels.Count >= ClassPlanner.MaxLevels) return;
        _file.Levels.Insert(_selected + 1, new LevelChoice { Class = c.Class, Skills = new Dictionary<int, int>(c.Skills) });
        Select(_selected + 1);
    }

    void Delete()
    {
        if (Current == null) return;
        _file.Levels.RemoveAt(_selected);
        Select(Math.Min(_selected, _file.Levels.Count));
    }

    void Pin(int cls)
    {
        if (_file.Targets.Any(t => t.Row == cls)) return;
        string label = Session.Content?.Resources?.TwoDA("classes").Get(cls, "Label") ?? "";
        _file.Targets.Add(new ClassRef(cls, label));
        Send();
    }

    void Unpin(int cls)
    {
        _file.Targets.RemoveAll(t => t.Row == cls);
        Send();
    }

    // ---- Files ---------------------------------------------------------------------------

    void Save()
    {
        if (_file.Name.Trim().Length == 0) _file.Name = _name.Text = UiLanguage.T("Plan");
        _file.Module = Session.ModuleName;
        try { var path = ClassPlanner.Save(Folder, _file); _status.Text = UiLanguage.F("Saved to {0}", path); }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { BuildFileUi.Tell(this, "Save plan", e.Message); }
    }

    void ShowLoadMenu()
    {
        var files = ClassPlanner.List(Folder).Take(40).ToList();
        if (files.Count == 0) { BuildFileUi.Tell(this, "Load plan", UiLanguage.T("No saved plans yet.")); return; }
        var menu = new PopupMenu();
        foreach (var f in files) menu.AddItem(System.IO.Path.GetFileNameWithoutExtension(f));
        menu.IdPressed += id =>
        {
            if (ClassPlanner.Load(files[(int)id]) is not { } plan) { BuildFileUi.Tell(this, "Load plan", UiLanguage.T("The plan can't be read.")); return; }
            _file = plan;
            _name.Text = plan.Name;
            Select(0);
        };
        menu.PopupHide += () => menu.QueueFree();
        AddChild(menu);
        menu.Position = (Vector2I)GetGlobalMousePosition();
        menu.Popup();
    }

    // ---- Drawing -------------------------------------------------------------------------

    static void Clear(Node box)
    {
        foreach (var c in box.GetChildren()) { box.RemoveChild(c); c.QueueFree(); }
    }

    string ClassName(int cls) => _model?.ClassName(cls) ?? $"Class {cls}";

    bool Chinese => _model != null && ClassReasonText.HasChinese(_model.ClassName(0));

    string Reason(string r) => Chinese ? ClassReasonText.Chinese(r) : r;

    void Render()
    {
        if (!IsInsideTree()) return;
        TitleLabel.Text = _file.NewStart != null ? UiLanguage.T("Class planner  —  new character")
            : UiLanguage.F("Class planner  —  {0}", _file.ExistingName ?? "");
        RenderLevels();
        RenderMiddle();
        RenderTargets();
    }

    IEnumerable<JsonElement> Items(string name) =>
        _result is { } r && r.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray() : Enumerable.Empty<JsonElement>();

    void RenderLevels()
    {
        Clear(_levels);
        _levels.AddChild(Ui.Section("Levels"));
        var (scroll, list) = WizardFrame.CardGrid(1, 4);
        scroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        _levels.AddChild(scroll);
        var rows = Items("levels").ToList();
        for (int i = 0; i < _file.Levels.Count; i++)
        {
            int index = i;
            var row = i < rows.Count ? rows[i] : (JsonElement?)null;
            int level = row?.GetProperty("level").GetInt32() ?? 0, classLevel = row?.GetProperty("classLevel").GetInt32() ?? 0;
            bool ok = row?.GetProperty("ok").GetBoolean() ?? true, broken = row?.GetProperty("afterBroken").GetBoolean() ?? false;
            string first = row is { } rr && rr.GetProperty("errors").GetArrayLength() > 0 ? Reason(rr.GetProperty("errors")[0].GetProperty("message").GetString() ?? "") : "";
            var card = SelectCard.Create($"{(level > 0 ? UiLanguage.F("Lv {0}", level) + "  " : "")}{ClassName(_file.Levels[i].Class)} {(classLevel > 0 ? classLevel : "")}",
                ok ? (broken ? UiLanguage.T("Built on a refused level") : null) : first, null, 0, pad: 8);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            card.Selected = i == _selected;
            if (!ok) card.Trailing.AddChild(Chip.Create("!", Palette.Danger));
            else if (broken) card.Trailing.AddChild(Chip.Create("?", Palette.Warning));
            if (row is { } r2 && r2.GetProperty("errors").GetArrayLength() > 0)
            {
                var all = string.Join("\n", r2.GetProperty("errors").EnumerateArray().Select(e => "•  " + Reason(e.GetProperty("message").GetString() ?? "")).Distinct().Take(8));
                card.Tooltip = () => Tip.Card(UiLanguage.T("Not allowed yet"), "", footer: all, width: 320);
            }
            card.Pressed += () => Select(index);
            list.AddChild(card);
        }
        if (_file.Levels.Count < ClassPlanner.MaxLevels)
        {
            var next = SelectCard.Create(UiLanguage.T("+  Add a level"), UiLanguage.T("Choose its class"), null, 0, pad: 8);
            next.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            next.Selected = Current == null;
            next.Pressed += () => Select(_file.Levels.Count);
            list.AddChild(next);
        }
        var buttons = Ui.HBox(6);
        _levels.AddChild(buttons);
        var repeat = Ui.Button("Repeat", Repeat);
        repeat.TooltipText = UiLanguage.T("Add another level of this class after this one, with the same skills.");
        repeat.Disabled = Current == null;
        buttons.AddChild(repeat);
        var delete = Ui.Ghost("Delete", Delete);
        delete.Disabled = Current == null;
        buttons.AddChild(delete);
        if (_result is { } res && res.TryGetProperty("start", out var st) && st.ValueKind == JsonValueKind.Object
            && st.GetProperty("planLevel").GetInt32() > 0 && st.GetProperty("level").GetInt32() != st.GetProperty("planLevel").GetInt32())
        {
            var warn = Ui.Text(UiLanguage.F("The character is level {0} now; this plan was made at level {1}.", st.GetProperty("level").GetInt32(), st.GetProperty("planLevel").GetInt32()), Ui.TextStyle.Small, Palette.Warning);
            warn.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _levels.AddChild(warn);
        }
    }

    List<Tab> Tabs()
    {
        var tabs = new List<Tab> { Tab.Class };
        if (Current == null || _plan == null) return tabs;
        if (_plan.AbilityIncrease) tabs.Add(Tab.Ability);
        if (_plan.HasOptions) tabs.Add(Tab.Options);
        tabs.Add(Tab.Skills);
        tabs.Add(Tab.Feats);
        if (_plan.HasSpells) tabs.Add(Tab.Spells);
        return tabs;
    }

    void RenderMiddle()
    {
        Clear(_middle);
        if (_model == null || _steps == null || _result == null) { _middle.AddChild(Ui.Text("Loading…", Ui.TextStyle.Secondary)); return; }
        var startErrors = Items("startErrors").Select(e => e.GetProperty("message").GetString() ?? "").ToList();
        if (startErrors.Count > 0)
        {
            var t = Ui.Text(string.Join("\n", startErrors.Select(UiLanguage.T)), Ui.TextStyle.Body, Palette.Warning);
            t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _middle.AddChild(t);
            return;
        }
        var tabs = Tabs();
        if (!tabs.Contains(_tab)) _tab = Tab.Class;
        var bar = Ui.HBox(8);
        _middle.AddChild(bar);
        var pills = new PillTabs();
        foreach (var t in tabs) pills.Add(TabNames[(int)t]);
        pills.Select(tabs.IndexOf(_tab), notify: false);
        pills.Changed += i => { _tab = tabs[i]; Render(); };
        bar.AddChild(pills);
        bar.AddChild(Ui.Spacer());
        if (Current != null && _model.Recommended)
        {
            var rec = Ui.Button("Recommend", () => Recommend("all"));
            rec.TooltipText = UiLanguage.T("Fill this level from the class package.");
            bar.AddChild(rec);
        }
        if (Current != null && _plan?.Errors.Count > 0 && _tab != Tab.Class)
        {
            var e = Ui.Text(string.Join("\n", _plan.Errors.Select(x => "•  " + x.Message).Distinct().Take(4)), Ui.TextStyle.Small, Palette.Warning);
            e.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _middle.AddChild(e);
        }
        switch (_tab)
        {
            case Tab.Class: RenderClasses(); break;
            case Tab.Ability: RenderAbility(); break;
            case Tab.Options: _middle.AddChild(_steps.Options()); break;
            case Tab.Skills: _middle.AddChild(_steps.Skills()); break;
            case Tab.Feats: _middle.AddChild(_steps.Feats()); break;
            case Tab.Spells: _middle.AddChild(_steps.Spells()); break;
        }
    }

    void RenderClasses()
    {
        var m = _model!;
        var pinned = _file.Targets.Select(t => t.Row).ToHashSet();
        int chosen = Current?.Class ?? -1;
        var rows = Items("classes")
            .Select(c => (Id: c.GetProperty("id").GetInt32(), Level: c.GetProperty("level").GetInt32(), Available: c.GetProperty("available").GetBoolean(),
                Reasons: c.GetProperty("reasons").EnumerateArray().Select(x => Reason(x.GetString() ?? "")).ToList()))
            .OrderByDescending(c => c.Level).ThenByDescending(c => c.Available).ThenBy(c => m.ClassName(c.Id)).ToList();
        if (rows.Count == 0) { _middle.AddChild(Ui.Text("Fix the levels before this one first.", Ui.TextStyle.Secondary)); return; }
        var (scroll, grid) = WizardFrame.CardGrid(2);
        var column = Ui.VBox(8);
        column.SizeFlagsVertical = SizeFlags.ExpandFill;
        column.AddChild(_classCards.Header(canHide: true, filters: true));
        column.AddChild(scroll);
        _classCards.KeepScroll(scroll);
        _middle.AddChild(column);
        foreach (var c in rows)
        {
            var e = m.Classes.GetValueOrDefault(c.Id);
            string sub = c.Level > 0 ? UiLanguage.F("Level {0}  →  {1}", c.Level, c.Level + 1) : c.Available ? UiLanguage.F("New class  ·  d{0} hit die", e?.Int("hitDie") ?? 0) : "Requirements not met";
            var card = SelectCard.Create(m.ClassName(c.Id), sub, ChargenModel.Icon(Session.Content, e?.Icon ?? ""), 36);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            card.Selected = c.Id == chosen;
            card.Disabled = !c.Available;
            if (e?.Bool("prestige") == true) card.Trailing.AddChild(Chip.Create("Prestige", Palette.Plot));
            var cls = c;
            var pin = Ui.Ghost(pinned.Contains(c.Id) ? "Pinned" : "Pin");
            pin.TooltipText = UiLanguage.T("Pin as a target: see what it still needs and the earliest level.");
            pin.Disabled = pinned.Contains(c.Id);
            pin.Pressed += () => Pin(cls.Id);
            card.Trailing.AddChild(pin);
            if (!c.Available)
                card.Tooltip = () => Tip.Card(m.ClassName(cls.Id), "Not available yet", footer: string.Join("\n", cls.Reasons), width: 300);
            card.MouseEntered += () => Describe("class", cls.Id);
            card.Pressed += () => { if (cls.Available) SetClass(cls.Id); };
            _classCards.Add(card, e, m.ClassName(c.Id), c.Available);
            grid.AddChild(card);
        }
        _classCards.Apply();
    }

    void RenderAbility()
    {
        var p = _plan!;
        var grid = new GridContainer { Columns = 3, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);
        _middle.AddChild(grid);
        for (int i = 0; i < 6; i++)
        {
            int a = i;
            var card = SelectCard.Create(ChargenModel.AbilityNames[i], p.Abilities.Length == 6 ? p.Abilities[i].ToString() : "", vertical: true, pad: 16);
            card.CustomMinimumSize = new Vector2(0, 80);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            card.Selected = Current?.Ability == a;
            card.Pressed += () =>
            {
                if (Current is not { } c) return;
                c.Ability = a;
                Send();
                Render();
            };
            grid.AddChild(card);
        }
    }

    void RenderTargets()
    {
        Clear(_right);
        _right.AddChild(Ui.Section("Targets"));
        var targets = Items("targets").ToList();
        if (_file.Targets.Count == 0)
        {
            var hint = Ui.Text("Pin a class from the class list to see what it still needs and from which level it can be taken.", Ui.TextStyle.Small);
            hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _right.AddChild(hint);
        }
        foreach (var t in targets)
        {
            int cls = t.GetProperty("class").GetInt32();
            var panel = new PanelContainer();
            panel.AddThemeStyleboxOverride("panel", Styles.Card(10));
            _right.AddChild(panel);
            var v = Ui.VBox(3);
            panel.AddChild(v);
            var head = Ui.HBox(6);
            v.AddChild(head);
            var name = Ui.Text(ClassName(cls), Ui.TextStyle.Strong);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            head.AddChild(name);
            head.AddChild(Ui.Ghost("Remove", () => Unpin(cls)));
            if (t.GetProperty("labelMismatch").GetBoolean())
            {
                v.AddChild(Ui.Text(UiLanguage.F("The class table changed since this plan was saved (was {0}). Pin the class again.", t.GetProperty("label").GetString() ?? ""), Ui.TextStyle.Small, Palette.Warning));
                continue;
            }
            int earliest = t.GetProperty("earliestLevel").GetInt32();
            v.AddChild(Ui.Text(earliest > 0 ? UiLanguage.F("Earliest: level {0}", earliest) : UiLanguage.T("Not reached in this plan"), Ui.TextStyle.Body, earliest > 0 ? Palette.Success : Palette.TextSecondary));
            foreach (var q in t.GetProperty("requirements").EnumerateArray())
            {
                var met = q.GetProperty("met");
                bool? ok = met.ValueKind == JsonValueKind.True ? true : met.ValueKind == JsonValueKind.False ? false : null;
                string text = Reason(q.GetProperty("text").GetString() ?? "");
                if (q.GetProperty("have").ValueKind == JsonValueKind.Number)
                    text += $"  ({q.GetProperty("have").GetInt32()}/{q.GetProperty("need").GetInt32()})";
                if (ok == null) text += "  " + UiLanguage.T("(check yourself)");
                var line = Ui.Text((ok == true ? "✓  " : ok == false ? "✗  " : "?  ") + text, Ui.TextStyle.Small,
                    ok == true ? Palette.Success : ok == false ? Palette.Danger : Palette.Warning);
                line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                line.CustomMinimumSize = new Vector2(280, 0);
                v.AddChild(line);
            }
            if (t.GetProperty("script").GetArrayLength() > 0)
            {
                var s = Ui.Text(UiLanguage.T("Script conditions: not checked by the planner; read the class's description."), Ui.TextStyle.Caption, Palette.Warning);
                s.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                v.AddChild(s);
            }
        }
        if (_file.NewStart != null && _file.Targets.Count > 0)
        {
            var n = Ui.Text("A new character has no script variables yet, so script conditions may be stricter in play.", Ui.TextStyle.Caption);
            n.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _right.AddChild(n);
        }
        if (_result is { } r && r.TryGetProperty("end", out var end) && end.ValueKind == JsonValueKind.Object && _file.Levels.Count > 0)
        {
            _right.AddChild(Ui.Section("At the end of the plan"));
            var classes = string.Join(" / ", end.GetProperty("classes").EnumerateArray().Select(c => $"{ClassName(c.GetProperty("id").GetInt32())} {c.GetProperty("level").GetInt32()}"));
            var t = Ui.Text(UiLanguage.F("Level {0}: {1}", end.GetProperty("level").GetInt32(), classes), Ui.TextStyle.Small);
            t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _right.AddChild(t);
            _right.AddChild(Ui.Text(UiLanguage.F("BAB {0}   Fort {1}   Ref {2}   Will {3}",
                ChargenModel.Signed(end.GetProperty("bab").GetInt32()), ChargenModel.Signed(end.GetProperty("fortitude").GetInt32()),
                ChargenModel.Signed(end.GetProperty("reflex").GetInt32()), ChargenModel.Signed(end.GetProperty("will").GetInt32())), Ui.TextStyle.Small));
        }
    }
}
