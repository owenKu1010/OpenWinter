using OpenWinter.Client.Gameplay.Logic;
using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Game.Progression;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI.CharGen;

/// <summary>
/// Level-up from the character sheet: class (prestige classes with their unmet requirements),
/// ability increase, class options, skills, feats, spells, confirm. The server plans and checks
/// every step ("levelup-data" / "levelup-plan") and applies the level ("levelup-apply").
/// Laid out by <see cref="WizardFrame"/> like character creation.
/// </summary>
public partial class LevelUpWindow : UiTheme.Window
{
    public enum Step { Class, Ability, Options, Skills, Feats, Spells, Confirm }
    static readonly string[] StepNames = { "Class", "Ability", "Class options", "Skills", "Feats", "Spells", "Confirm" };
    static readonly string[] StepHints =
    {
        "Advance a class you have, or take a new one. Prestige classes appear once you meet their requirements.",
        "Every fourth level raises one ability score by one point.",
        "Choices this class makes at its first level.",
        "Spend this level's skill points. Class skills cost one point per rank, cross-class skills two.",
        "Choose the feats this level gives you. Double-click to add or remove.",
        "Choose the spells this level adds.",
        "Check the new level, then confirm it.",
    };

    public ClientSession Session = null!;
    /// <summary>Single player (this client hosts the game): the window pauses the game while open, like the classic level-up.</summary>
    public bool SinglePlayer;
    bool _paused;
    int _pauseState;
    ChargenModel? _model;
    LevelSteps? _steps;
    LevelChoice _choice = new();
    public LevelChoice Choice => _choice;
    LevelPlanView? _plan;
    JsonElement? _summary;
    string? _pendingAutoPart;
    Step _step;
    public Step Current => _step;
    /// <summary>The henchman whose level this is (the player chooses it; zero is the controlled character itself).</summary>
    uint _target;
    readonly Dictionary<(string, int), (string Name, string Text)> _descCache = new();
    (string, int) _describing;
    WizardFrame _f = null!;
    List<Step> _shownSteps = new();

    public static LevelUpWindow Create(ClientSession session)
    {
        var w = Create<LevelUpWindow>("Level up", new Vector2(1180, 680));
        w.Session = session;
        // 统一的金色双线框（Styles.Window），和角色卡/背包/对话窗口同一套皮。
        w.Material = null;
        w.AnchorLeft = w.AnchorRight = w.AnchorTop = w.AnchorBottom = 0.5f;
        w.OffsetLeft = -590; w.OffsetRight = 590; w.OffsetTop = -340; w.OffsetBottom = 340;
        return w;
    }

    public override void _Ready()
    {
        // The HUD is a CanvasLayer, which stops the root window's theme reaching its windows.
        Theme = GameTheme.Theme;
        _f = WizardFrame.Build(Body, "Level up", summary: true);
        _f.Cancel.Pressed += () => Close();
        _f.Back.Pressed += () => Go(-1);
        _f.Next.Pressed += () => { if (_step == Step.Confirm) Apply(); else Go(+1); };
        _f.Export.Pressed += () => { if (_model != null) BuildFileUi.Save(this, Session, _model, _choice); };
        _f.Import.Pressed += () => BuildFileUi.Load(this, Session, ApplyBuild, _summary is { } sm && sm.TryGetProperty("level", out var lv) ? lv.GetInt32() : -1);
        _f.Recommend.Pressed += () => Recommend(_step switch { Step.Skills => "skills", Step.Feats => "feats", Step.Spells => "spells", _ => "all" });
        _f.Rail.StepClicked += i => { if (i < _shownSteps.Count) GoTo(_shownSteps[i]); };
        _f.SetDescription("Level up", "Choose a class to advance. Select a class to read about it; classes you can't take yet show what they need.", null);
        Session.NotifyReceived += OnNotify;
        // Any way the window closes (Cancel, Esc, a confirmed level) lifts the pause it made.
        VisibilityChanged += () =>
        {
            if (Visible || !_paused) return;
            _paused = false;
            Session.Request("pause", new { state = 0 });
        };
    }

    /// <summary>Opens at the class step for the controlled character.</summary>
    public void Open() => Open(0);

    /// <summary>Opens at the class step for the controlled character, or for one of its henchmen when a target is given.</summary>
    public void Open(uint target)
    {
        Visible = true;
        _target = target;
        _summary = null;
        // Single player pauses while the window is open, as the classic level-up does; a pause the player made stays.
        if (!_paused && SinglePlayer && (_pauseState & 2) == 0)
        {
            _paused = true;
            Session.Request("pause", new { state = 1 });
        }
        _choice = new LevelChoice();
        _plan = null;
        _step = Step.Class;
        if (_model == null) Session.Request("chargen-data");
        Req("levelup-data");
        Render();
    }

    /// <summary>The server says which familiars: the character's own rule, or the host's for a new one.</summary>
    void FamiliarRule() => _choice.PnpFamiliars = _summary is { ValueKind: JsonValueKind.Object } s && s.TryGetProperty("pnpFamiliar", out var pnp) && pnp.ValueKind == JsonValueKind.True;

    /// <summary>A level-up request, with the henchman it is about when there is one.</summary>
    void Req(string kind, object? data = null)
    {
        var body = new Dictionary<string, object?>();
        if (data != null)
            foreach (var p in data.GetType().GetProperties()) body[p.Name] = p.GetValue(data);
        if (_target != 0) body["target"] = _target;
        Session.Request(kind, body);
    }

    /// <summary>Whether a level-up answer is about the creature this window is for.</summary>
    bool Mine(NotifyMessage m) => _target != 0 ? m.Subject == _target : m.Subject == 0 || m.Subject == Session.ControlledId || Session.ControlledId == 0;

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind is "levelup-data" or "levelup-plan" or "levelup-result" && Visible && !Mine(m)) return;
        switch (m.Kind)
        {
            case "pause":
            {
                using var doc = JsonDocument.Parse(m.Json);
                if (doc.RootElement.TryGetProperty("state", out var st)) _pauseState = st.GetInt32();
                break;
            }
            case "chargen-data":
                if (_model != null) return;
                _model = ChargenModel.Parse(m.Json);
                _steps = new LevelSteps
                {
                    Model = _model, Content = Session.Content, Choice = () => _choice, Plan = () => _plan,
                    Changed = () => { Validate(); Render(); }, Describe = Describe, DescribeText = (title, text) => _f.SetDescription(title, text, null), Recommend = Recommend,
                    Request = (kind, data) => Session.Request(kind, data),
                };
                FamiliarRule();
                if (Visible) Render();
                break;
            case "levelup-data" when Visible:
            {
                var root = JsonDocument.Parse(m.Json).RootElement.Clone();
                // Racial Hit Dice owed: only the racial class, chosen for the player (PRC8 would take any other back).
                _summary = LockRacialDice(Session, _model, root, out int racial);
                if (racial >= 0 && _choice.Class != racial) SetClass(racial);
                FamiliarRule();
                Render();
                break;
            }
            case "levelup-plan" when Visible:
            {
                using var doc = JsonDocument.Parse(m.Json);
                _plan = LevelPlanView.Parse(doc.RootElement);
                if (_plan.Auto is { } auto && _pendingAutoPart != null)
                {
                    var completed = LevelChoice.FromJson(auto);
                    if (_pendingAutoPart is "skills" or "all") _choice.Skills = completed.Skills;
                    if (_pendingAutoPart is "feats" or "all") _choice.Feats = completed.Feats;
                    if (_pendingAutoPart is "spells" or "all") _choice.Spells = completed.Spells;
                    if (_pendingAutoPart == "all") { _choice.Ability = completed.Ability; _choice.Domain1 = completed.Domain1; _choice.Domain2 = completed.Domain2; _choice.School = completed.School; _choice.CastAdvance = completed.CastAdvance; _choice.CastAdvanceDivine = completed.CastAdvanceDivine; _choice.ClassAdvance = completed.ClassAdvance; }
                    _pendingAutoPart = null;
                    Validate();
                }
                Render();
                break;
            }
            case "levelup-result" when Visible:
            {
                using var doc = JsonDocument.Parse(m.Json);
                var r = doc.RootElement;
                if (r.GetProperty("ok").GetBoolean()) { Close(); return; }
                _f.ShowErrors(r.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("message").GetString() ?? ""));
                break;
            }
            case "chargen-describe":
            {
                using var doc = JsonDocument.Parse(m.Json);
                var r = doc.RootElement;
                var key = (r.GetProperty("kind").GetString() ?? "", r.GetProperty("id").GetInt32());
                _descCache[key] = (r.GetProperty("name").GetString() ?? "", r.GetProperty("text").GetString() ?? "");
                if (_describing == key) ShowDescription(key);
                break;
            }
            case "chargen-associate" when Visible:
            {
                if (_steps?.TakeAssociate(m.Json) == true) Render();
                break;
            }
        }
    }

    void Validate(bool auto = false) => Req("levelup-data", new { choice = _choice.ToJson(), auto });

    public void Recommend(string part)
    {
        _pendingAutoPart = part;
        if (part is "skills" or "all") _choice.Skills.Clear();
        if (part is "feats" or "all") _choice.Feats.Clear();
        if (part is "spells" or "all") _choice.Spells.Clear();
        Validate(auto: true);
    }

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
            _ => "",
        };
        _f.SetDescription(name, text, ChargenModel.Icon(Session.Content, icon));
    }

    bool StepShown(Step s) => s switch
    {
        Step.Ability => _plan?.AbilityIncrease == true,
        Step.Options => _plan?.HasOptions == true,
        Step.Spells => _plan?.HasSpells == true,
        _ => true,
    };

    List<string> StepErrors(Step s)
    {
        var p = _plan;
        if (s == Step.Class) return _choice.Class < 0 ? new() { "Choose a class." } : p?.ErrorsFor("class", "prereq", "alignment").ToList() ?? new();
        if (p == null) return new() { "Waiting for the server..." };
        return s switch
        {
            Step.Ability => p.ErrorsFor("ability").ToList(),
            Step.Options => p.ErrorsFor("domains", "school", "familiar", "companion", "cast-advance").ToList(),
            Step.Skills => p.ErrorsFor("skills").ToList(),
            Step.Feats => p.ErrorsFor("feats", "feat-prereq", "feats-unspent").ToList(),
            Step.Spells => p.ErrorsFor("spells", "spell-swap", "mantle-swap").ToList(),
            Step.Confirm => p.Errors.Select(e => e.Message).ToList(),
            _ => new(),
        };
    }

    void Go(int dir)
    {
        if (dir > 0 && StepErrors(_step) is { Count: > 0 } errs) { _f.ShowErrors(errs); return; }
        var s = _step;
        do s = (Step)Math.Clamp((int)s + dir, 0, (int)Step.Confirm);
        while (!StepShown(s) && s != Step.Confirm && s != Step.Class);
        GoTo(s);
    }

    public void GoTo(Step s)
    {
        _step = s;
        Render();
    }

    /// <summary>Fills this level in from a build file; a class that can't be taken now is refused with its reasons.</summary>
    void ApplyBuild(ImportedBuild build)
    {
        if (_model == null || _summary is not { } summary) return;
        int cls = build.Choice.Class;
        var row = summary.GetProperty("classes").EnumerateArray().FirstOrDefault(c => c.GetProperty("id").GetInt32() == cls);
        if (row.ValueKind != JsonValueKind.Object || !row.GetProperty("available").GetBoolean())
        {
            var reasons = row.ValueKind == JsonValueKind.Object
                ? string.Join("\n", row.GetProperty("reasons").EnumerateArray().Select(r => "•  " + r.GetString())) : "";
            BuildFileUi.Tell(this, "Import build", UiLanguage.F("{0} can't be taken now.", NwnText.Strip(_model.ClassName(cls))) + "\n" + reasons);
            return;
        }
        SetClass(cls);
        _choice = build.Choice;
        Validate();
        Render();
        BuildFileUi.Report(this, build, Array.Empty<string>());
    }

    /// <summary>The summary with only the racial class open while racial Hit Dice are owed (<see cref="RacialHitDice"/>).</summary>
    internal static JsonElement LockRacialDice(ClientSession session, ChargenModel? model, JsonElement summary, out int racial)
    {
        var ecl = session.Content?.Resources.TwoDA("ecl");
        return RacialHitDice.Lock(summary, (row, column) => ecl?.Get(row, column) ?? "",
            (left, cls) => UiLanguage.F(RacialHitDice.Reason, left, NwnText.Strip(model?.ClassName(cls) ?? cls.ToString())), out racial);
    }

    public void SetClass(int cls)
    {
        if (_choice.Class != cls) _choice = new LevelChoice { Class = cls };
        if (_model != null && _model.Classes.TryGetValue(cls, out var c)) _f.SetDescription(c.Name, c.Description, ChargenModel.Icon(Session.Content, c.Icon));
        Validate();
        Render();
    }

    public void SetAbility(int a)
    {
        _choice.Ability = a;
        _choice.Skills.Clear();
        _choice.Feats.Clear();
        Validate();
        Render();
    }

    void Render()
    {
        if (!IsInsideTree()) return;
        _shownSteps = Enumerable.Range(0, (int)Step.Confirm + 1).Select(i => (Step)i).Where(StepShown).ToList();
        var entries = new List<StepRail.Entry>();
        for (int i = 0; i < _shownSteps.Count; i++)
        {
            var s = _shownSteps[i];
            bool reachable = s <= _step || !_shownSteps.Take(i).Any(x => StepErrors(x).Count > 0);
            entries.Add(new StepRail.Entry(StepNames[(int)s], s < _step, s == _step, reachable));
        }
        int level = _summary is { } sum ? sum.GetProperty("level").GetInt32() + 1 : 0;
        string who = _target != 0 && _summary is { } hs && hs.TryGetProperty("name", out var nm) ? NwnText.Strip(nm.GetString() ?? "") : "";
        _f.Caption.Text = level > 0 ? UiLanguage.F("LEVEL UP  ·  LEVEL {0}", level) : "LEVEL UP";
        if (who.Length > 0) _f.Caption.Text += "  ·  " + who;
        _f.SetSteps(entries, Math.Max(0, _shownSteps.IndexOf(_step)), StepNames[(int)_step], StepHints[(int)_step]);
        TitleLabel.Text = (level > 0 ? UiLanguage.F("Level up  —  level {0}", level) : "Level up") + (who.Length > 0 ? "  —  " + who : "");
        RenderSummary(level);

        var content = _f.Content;
        foreach (var c in content.GetChildren()) { content.RemoveChild(c); c.QueueFree(); }
        if (_model == null || _steps == null || _summary == null) content.AddChild(Ui.Text("Loading…", Ui.TextStyle.Secondary));
        else switch (_step)
            {
                case Step.Class: RenderClasses(); break;
                case Step.Ability: RenderAbility(); break;
                case Step.Options: content.AddChild(_steps.Options()); break;
                case Step.Skills: content.AddChild(_steps.Skills()); break;
                case Step.Feats: content.AddChild(_steps.Feats()); break;
                case Step.Spells: content.AddChild(_steps.Spells()); break;
                case Step.Confirm: RenderConfirm(); break;
            }
        _f.Back.Disabled = _step == Step.Class;
        _f.Next.Text = _step == Step.Confirm ? "Level up" : "Next";
        _f.Export.Visible = _choice.Class >= 0;
        _f.Recommend.Visible = _model?.Recommended == true && _step is Step.Skills or Step.Feats or Step.Spells;
        _f.ShowErrors(Array.Empty<string>());
    }

    void RenderSummary(int level)
    {
        var box = _f.SummaryBox;
        foreach (var c in box.GetChildren()) { box.RemoveChild(c); c.QueueFree(); }
        if (_summary is not { } s || _model == null) { _f.SummaryCard.Visible = false; return; }
        _f.SummaryCard.Visible = true;
        var row = Ui.HBox(12);
        box.AddChild(row);
        row.AddChild(new LevelBadge { Level = level, CustomMinimumSize = new Vector2(56, 56) });
        var v = Ui.VBox(2);
        v.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        v.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(v);
        v.AddChild(Ui.Text(_choice.Class >= 0 ? $"{_model.ClassName(_choice.Class)} {(_plan?.NewClassLevel > 0 ? _plan.NewClassLevel : "")}" : "Choose a class", Ui.TextStyle.Title, _choice.Class >= 0 ? null : Palette.TextMuted));
        v.AddChild(Ui.Text(UiLanguage.F("Character level {0}", level), Ui.TextStyle.Small));
        if (s.TryGetProperty("xp", out var xp) && s.TryGetProperty("nextLevelXp", out var next))
            v.AddChild(Ui.Text($"{xp.GetInt32():N0} / {next.GetInt32():N0} XP", Ui.TextStyle.Caption));
    }

    readonly ClassCards _classCards = new();

    void RenderClasses()
    {
        var m = _model!;
        var rows = _summary!.Value.GetProperty("classes").EnumerateArray()
            .Select(c => (Id: c.GetProperty("id").GetInt32(), Level: c.GetProperty("level").GetInt32(), Available: c.GetProperty("available").GetBoolean(),
                LaOnly: c.TryGetProperty("laOnly", out var only) && only.ValueKind == System.Text.Json.JsonValueKind.True,
                Choice: c.TryGetProperty("choice", out var ch) && ch.ValueKind == System.Text.Json.JsonValueKind.Object ? ch.Clone() : default(System.Text.Json.JsonElement),
                Reasons: c.GetProperty("reasons").EnumerateArray().Select(x => x.GetString() ?? "")
                    .Select(r => ClassReasonText.HasChinese(m.ClassName(c.GetProperty("id").GetInt32())) ? ClassReasonText.Chinese(r) : r).ToList()))
            .OrderByDescending(c => c.Level).ThenByDescending(c => c.Available).ThenBy(c => m.ClassName(c.Id)).ToList();
        var (scroll, grid) = WizardFrame.CardGrid(2);
        var column = Ui.VBox(8);
        column.SizeFlagsVertical = SizeFlags.ExpandFill;
        column.AddChild(_classCards.Header(canHide: true, filters: true));
        column.AddChild(scroll);
        _classCards.KeepScroll(scroll);
        _f.Content.AddChild(column);
        bool newHeader = false;
        foreach (var c in rows)
        {
            var e = m.Classes.GetValueOrDefault(c.Id);
            string sub = c.LaOnly ? UiLanguage.T("Level adjustment +1 only (no Hit Die)") : c.Level > 0 ? UiLanguage.F("Level {0}  →  {1}", c.Level, c.Level + 1) : c.Available ? UiLanguage.F("New class  ·  d{0} hit die", e?.Int("hitDie") ?? 0) : "Requirements not met";
            var card = SelectCard.Create(m.ClassName(c.Id), sub, ChargenModel.Icon(Session.Content, e?.Icon ?? ""), 36);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            card.Selected = c.Id == _choice.Class;
            card.Disabled = !c.Available;
            if (e?.Bool("prestige") == true) card.Chips.AddChild(Chip.Create("Prestige", Palette.Plot));
            if (c.Level > 0) card.Chips.AddChild(Chip.Create("Current", Palette.Accent));
            var cls = c;
            if (!c.Available)
                card.Tooltip = () => Tip.Card(m.ClassName(cls.Id), "Not available yet", footer: string.Join("\n", cls.Reasons), width: 300);
            void AskChoice() { if (cls.Choice.ValueKind == System.Text.Json.JsonValueKind.Object) ClassChoiceWindow.Open(this, Session, cls.Id, m.ClassName(cls.Id), cls.Choice); }
            card.Pressed += () =>
            {
                if (cls.Available) { SetClass(cls.Id); AskChoice(); }
                else if (cls.Choice.ValueKind == System.Text.Json.JsonValueKind.Object) AskChoice();
                else _f.SetDescription(m.ClassName(cls.Id), UiLanguage.T("Not available yet:") + "\n" + string.Join("\n", cls.Reasons.Select(r => "•  " + r)) + "\n\n" + (e?.Description ?? ""), ChargenModel.Icon(Session.Content, e?.Icon ?? ""));
            };
            card.DoubleClicked += () => { if (cls.Available) { SetClass(cls.Id); Go(+1); } };
            if (c.Level == 0 && !newHeader) newHeader = true;
            _classCards.Add(card, e, m.ClassName(c.Id), c.Available);
            grid.AddChild(card);
        }
        _classCards.Apply();
    }

    void RenderAbility()
    {
        var abilities = _summary!.Value.GetProperty("abilities").EnumerateArray().Select(a => a.GetInt32()).ToArray();
        var grid = new GridContainer { Columns = 3, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);
        _f.Content.AddChild(grid);
        for (int i = 0; i < 6; i++)
        {
            int a = i;
            bool on = _choice.Ability == a;
            var card = SelectCard.Create(ChargenModel.AbilityNames[i], on ? $"{abilities[i]}  →  {abilities[i] + 1}" : abilities[i].ToString(), vertical: true, pad: 16);
            card.CustomMinimumSize = new Vector2(0, 92);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            card.Selected = on;
            card.Pressed += () => SetAbility(a);
            grid.AddChild(card);
        }
    }

    void RenderConfirm()
    {
        var m = _model!;
        var p = _plan;
        if (p == null) return;
        var box = Ui.VBox(14);
        _f.Content.AddChild(box);
        var hero = new PanelContainer();
        hero.AddThemeStyleboxOverride("panel", Styles.Card(14));
        box.AddChild(hero);
        var row = Ui.HBox(16);
        hero.AddChild(row);
        if (ChargenModel.Icon(Session.Content, m.Classes.GetValueOrDefault(_choice.Class)?.Icon ?? "") is { } icon)
            row.AddChild(new TextureRect { Texture = icon, CustomMinimumSize = new Vector2(56, 56), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered });
        var v = Ui.VBox(4);
        row.AddChild(v);
        v.AddChild(Ui.Text($"{m.ClassName(_choice.Class)} {p.NewClassLevel}", Ui.TextStyle.Heading));
        v.AddChild(Ui.Text(UiLanguage.F("Character level {0}   ·   hit points up to +{1} plus Constitution", p.NewLevel, p.HitDie), Ui.TextStyle.Secondary));
        if (p.Abilities.Length == 6)
        {
            var stats = Ui.HBox(8);
            foreach (var (label, value) in new[] { ("BAB", ChargenModel.Signed(p.Bab)), ("FORT", ChargenModel.Signed(p.Fortitude)), ("REF", ChargenModel.Signed(p.Reflex)), ("WILL", ChargenModel.Signed(p.Will)) })
            {
                var tile = new PanelContainer { CustomMinimumSize = new Vector2(70, 0) };
                tile.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg2, Palette.RadiusSmall, Palette.Line, 1, 8, 5));
                var t = Ui.VBox(0);
                var l = Ui.Text(label, Ui.TextStyle.Caption, Palette.TextSecondary, 10);
                l.HorizontalAlignment = HorizontalAlignment.Center;
                t.AddChild(l);
                var n = Ui.Text(value, Ui.TextStyle.Display, null, 20);
                n.HorizontalAlignment = HorizontalAlignment.Center;
                t.AddChild(n);
                tile.AddChild(t);
                stats.AddChild(tile);
            }
            box.AddChild(stats);
        }
        void Line(string title, IEnumerable<string> items)
        {
            var list = items.ToList();
            if (list.Count == 0) return;
            box.AddChild(Ui.Section(title));
            var text = Ui.Text(string.Join("   ·   ", list), Ui.TextStyle.Body, null, 14);
            text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            text.CustomMinimumSize = new Vector2(420, 0);
            box.AddChild(text);
        }
        if (_choice.Ability >= 0) Line("Ability increase", new[] { UiLanguage.T(ChargenModel.AbilityNames[_choice.Ability]) + " +1" });
        Line(UiLanguage.T("Skills") + (p.SkillLeft > 0 ? UiLanguage.F("  ·  {0} points saved", p.SkillLeft) : ""), _choice.Skills.Where(k => k.Value > 0).Select(k => $"{m.SkillName(k.Key)} +{k.Value}"));
        Line("Feats", p.Granted.Concat(_choice.Feats).Select(m.FeatName));
        Line("Spells", _choice.Spells.SelectMany(k => k.Value).Select(m.SpellName));
        if (p.Errors.Count > 0)
        {
            var e = new PanelContainer();
            e.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Warning with { A = 0.08f }, Palette.RadiusSmall, Palette.Warning with { A = 0.4f }, 1, 12, 8));
            // 接口 265: the server's reasons come in English with names and numbers in them; ClassReasonText words them in Chinese.
            string title = UiLanguage.T("Still to do:");
            bool chinese = ClassReasonText.HasChinese(title);
            var t = Ui.Text(title + "\n" + string.Join("\n", p.Errors.Select(x => "•  " + (chinese ? ClassReasonText.Line(x.Message, UiLanguage.T) : x.Message)).Distinct().Take(6)), Ui.TextStyle.Small, Palette.Warning);
            t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            t.CustomMinimumSize = new Vector2(380, 0);
            e.AddChild(t);
            box.AddChild(e);
        }
    }

    public void Apply()
    {
        if (StepErrors(Step.Confirm) is { Count: > 0 } errs) { _f.ShowErrors(errs); return; }
        Req("levelup-apply", new { choice = _choice.ToJson() });
    }

    /// <summary>The new level in a brass ring.</summary>
    partial class LevelBadge : Control
    {
        public int Level;

        public override void _Draw()
        {
            var c = Size / 2;
            float r = Math.Min(Size.X, Size.Y) / 2 - 2;
            DrawCircle(c, r + 2, Palette.AccentGlow);
            DrawCircle(c, r, Palette.Bg0);
            DrawArc(c, r, 0, Mathf.Tau, 48, Palette.AccentBright, 2f, true);
            var font = Fonts.DisplayBold;
            var s = Level.ToString();
            var w = font.GetStringSize(s, HorizontalAlignment.Left, -1, 24).X;
            DrawString(font, new Vector2(c.X - w / 2, c.Y + 9), s, HorizontalAlignment.Left, -1, 24, Palette.AccentBright);
        }
    }
}
