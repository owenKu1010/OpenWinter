using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Client.Views;
using OpenWinter.Game.Progression;
using Godot;

namespace OpenWinter.Client.UI.CharGen;

/// <summary>
/// The level steps shared by character creation and level-up: skills, feats, spells and the
/// first-level class options (domains, school, familiar, companion). Each builds its controls from
/// the server's plan and edits the <see cref="LevelChoice"/>; <see cref="Changed"/> asks the owner
/// to fetch a new plan, <see cref="Describe"/> to show an entry's description. The Recommended
/// action lives in the window's footer (<see cref="WizardFrame.Recommend"/>).
/// </summary>
public sealed partial class LevelSteps
{
    public required ChargenModel Model;
    public required ClientContent? Content;
    public required Func<LevelChoice> Choice;
    public required Func<LevelPlanView?> Plan;
    public Action? Changed;
    public Action<string, int>? Describe;
    /// <summary>Shows a title and text in the description pane (a variant's full text: the cards only carry its first words).</summary>
    public Action<string, string>? DescribeText;
    /// <summary>The variant whose text the pane shows (kept across the redraw a click causes).</summary>
    public static string DescribedVariant = "";
    /// <summary>Asks the server to fill one part ("skills", "feats", "spells") from the class package.</summary>
    public Action<string>? Recommend;
    /// <summary>发请求给服务器（伙伴/魔宠的属性用 chargen-associate）；不设就不显示属性。</summary>
    public Action<string, object>? Request;

    /// <summary>伙伴/魔宠的记录（服务器 chargen-associate 回的 record，表、行、等级为键；null 表示服务器回了没有）。</summary>
    readonly Dictionary<(string Table, int Id, int Level), System.Text.Json.JsonElement?> _associates = [];
    /// <summary>已请求、还没回的。</summary>
    readonly HashSet<(string Table, int Id, int Level)> _associatesAsked = [];

    /// <summary>窗口收到 chargen-associate 时转给这里；返回 true 表示要重绘。</summary>
    public bool TakeAssociate(string json)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var r = doc.RootElement;
        var key = (r.GetProperty("table").GetString() ?? "", r.GetProperty("id").GetInt32(), r.GetProperty("level").GetInt32());
        _associatesAsked.Remove(key);
        _associates[key] = r.TryGetProperty("record", out var rec) && rec.ValueKind == System.Text.Json.JsonValueKind.Object ? rec.Clone() : null;
        return true;
    }

    /// <summary>Loaded = 服务器已回（Sheet 可能是 null：没有记录，就不显示属性）。</summary>
    (bool Loaded, System.Text.Json.JsonElement? Sheet) AssociateSheet(string table, int id, int level)
    {
        if (id < 0 || Request == null) return (true, null);
        var key = (table, id, level);
        if (_associates.TryGetValue(key, out var rec))
            return (true, rec is { } x && x.TryGetProperty("sheet", out var sh) ? sh : null);
        if (_associatesAsked.Add(key)) Request("chargen-associate", new { table, id, level });
        return (false, null);
    }

    /// <summary>Shows the language system's explanation (character creation).</summary>
    public Action? ExplainLanguages;
    /// <summary>Whether the rarer languages are unfolded; kept across redraws.</summary>
    public bool OtherLanguagesOpen;

    /// <summary>
    /// 每步的滚动位置。选一个法术/专长会整步重绘，重绘后靠它把列表滚回原来的位置，
    /// 否则光标在表尾时点一下就被弹回第一排。
    /// </summary>
    public readonly Dictionary<string, int> ScrollMemory = [];

    /// <summary>专长搜索框的内容：重绘后要保留，否则选一个专长搜索词就没了。</summary>
    public string FeatFilter = "";
    /// <summary>专长分页（all/combat/defense/cast/psionic/class/other）与「显示未满足前置的专长」开关，重绘后保留。</summary>
    public string FeatTab = "all";
    public bool ShowLockedFeats;
    /// <summary>The kinds the player has opened on the feat list's "All" tab (all start folded: the list is long).</summary>
    static readonly HashSet<string> FeatOpenGroups = new();

    string FeatTabOf(int feat) => Model.FeatTab(feat);

    /// <summary>同 <see cref="WizardFrame.KeepScroll"/>，给 <see cref="ItemList"/> 用（专长那两栏）。</summary>
    void KeepListScroll(ItemList list, string key)
    {
        if (ScrollMemory.TryGetValue(key, out int remembered) && remembered > 0)
            Callable.From(() =>
            {
                if (GodotObject.IsInstanceValid(list)) list.GetVScrollBar().Value = remembered;
            }).CallDeferred();
        list.GetVScrollBar().ValueChanged += value => ScrollMemory[key] = (int)value;
    }

    static Control Waiting() => Ui.Text("Waiting for the server…", Ui.TextStyle.Secondary);

    /// <summary>The budget banner at the top of a step: a label, a big remaining count and a note.</summary>
    static Control Budget(string label, int left, int total, string note, bool done)
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg2, Palette.Radius, done ? Palette.Success with { A = 0.5f } : Palette.Line, 1, 16, 10));
        var row = Ui.HBox(12);
        card.AddChild(row);
        var names = Ui.VBox(0);
        names.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        names.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        names.AddChild(Ui.Text(label.ToUpperInvariant(), Ui.TextStyle.Caption, Palette.TextSecondary));
        if (note.Length > 0)
        {
            var n = Ui.Text(note, Ui.TextStyle.Small);
            n.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            n.CustomMinimumSize = new Vector2(300, 0);
            names.AddChild(n);
        }
        row.AddChild(names);
        row.AddChild(Ui.Text(left.ToString(), Ui.TextStyle.Display, done ? Palette.Success : left < 0 ? Palette.Danger : Palette.AccentBright, 32));
        var of = Ui.Text($"/ {total}", Ui.TextStyle.Secondary);
        of.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(of);
        return card;
    }

    static Button Round(string text, bool disabled, Action pressed, string tooltip)
    {
        var b = new Button { Text = text, Disabled = disabled, CustomMinimumSize = new Vector2(30, 30), FocusMode = Control.FocusModeEnum.None, TooltipText = tooltip, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        b.AddThemeStyleboxOverride("normal", Styles.Box(new Color(0, 0, 0, 0.3f), 15, Palette.LineStrong, 1, 0, 0));
        b.AddThemeStyleboxOverride("hover", Styles.Box(Palette.Bg4, 15, Palette.Accent, 1, 0, 0));
        b.AddThemeStyleboxOverride("pressed", Styles.Box(Palette.AccentDim, 15, Palette.Accent, 1, 0, 0));
        b.AddThemeStyleboxOverride("disabled", Styles.Box(Colors.Transparent, 15, Palette.Line, 1, 0, 0));
        b.AddThemeFontOverride("font", Fonts.UiBold);
        b.AddThemeFontSizeOverride("font_size", Palette.Scaled(16));
        b.Pressed += pressed;
        return b;
    }

    // ------------------------------------------------------------------ languages

    public Control Languages()
    {
        var box = Ui.VBox(10);
        box.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        bool offered = LanguageRuleSwitch.Available;
        if (offered)
        {
            var row = Ui.HBox(Palette.Space3);
            var use = new CheckBox { Text = UiLanguage.T(LanguageRuleSwitch.Question), ButtonPressed = LanguageRuleSwitch.On, FocusMode = Control.FocusModeEnum.None, Name = "LanguageRule" };
            use.Toggled += on => { LanguageRuleSwitch.Set(on); Changed?.Invoke(); };
            row.AddChild(use);
            row.AddChild(Ui.Ghost(LanguageRuleSwitch.Explain, () => ExplainLanguages?.Invoke()));
            box.AddChild(row);
            if (!LanguageRuleSwitch.On)
            {
                var note = Ui.Text(UiLanguage.T(LanguageRuleSwitch.Off), Ui.TextStyle.Secondary);
                note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                box.AddChild(note);
                return box;
            }
        }
        var plan = Plan();
        if (plan == null) { box.AddChild(Waiting()); return box; }
        var chosen = Choice().Languages;
        int left = plan.LanguageSlots - chosen.Count;
        box.AddChild(Budget("Languages", left, plan.LanguageSlots,
            plan.OwnLanguages.Count > 0 ? UiLanguage.F("You already speak: {0}", string.Join(UiLanguage.T(", "), plan.OwnLanguages.Select(l => l.Name))) : "", left == 0));
        var (main, other) = plan.LanguageGroups();
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        WizardFrame.KeepScroll(scroll, ScrollMemory, "languages");
        box.AddChild(scroll);
        var column = Ui.VBox(10);
        column.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(Ui.Pad(column, 2, 2, 12, 2));
        ((MarginContainer)column.GetParent()).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        GridContainer Grid()
        {
            var g = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            g.AddThemeConstantOverride("h_separation", 10);
            g.AddThemeConstantOverride("v_separation", 10);
            column.AddChild(g);
            return g;
        }
        void Card(GridContainer grid, int id, string name)
        {
            var card = SelectCard.Create(name, "");
            card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            card.CustomMinimumSize = new Vector2(0, 48);
            card.Selected = chosen.Contains(id);
            card.Pressed += () =>
            {
                if (!chosen.Remove(id))
                {
                    if (chosen.Count >= plan.LanguageSlots) chosen.RemoveAt(0);      // the oldest makes room
                    chosen.Add(id);
                }
                Changed?.Invoke();
            };
            grid.AddChild(card);
        }
        var first = Grid();
        foreach (var (id, name) in main) Card(first, id, name);
        if (other.Count > 0)
        {
            var fold = Ui.Ghost(UiLanguage.F(OtherLanguagesOpen ? "▾ Other languages ({0})" : "▸ Other languages ({0})", other.Count),
                () => { OtherLanguagesOpen = !OtherLanguagesOpen; Changed?.Invoke(); });
            fold.Name = "OtherLanguages";
            fold.Alignment = HorizontalAlignment.Left;
            column.AddChild(fold);
            // folded: only the chosen ones stay in sight
            var rest = Grid();
            foreach (var (id, name) in other)
                if (OtherLanguagesOpen || chosen.Contains(id)) Card(rest, id, name);
        }
        return box;
    }

    // ------------------------------------------------------------------ skills

    public Control Skills()
    {
        var box = Ui.VBox(10);
        box.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        var plan = Plan();
        if (plan == null) { box.AddChild(Waiting()); return box; }
        var ch = Choice();
        box.AddChild(Budget("Skill points", plan.SkillLeft, plan.SkillAvailable,
            plan.SkillCarried > 0 ? UiLanguage.F("Includes {0} saved from earlier levels.", plan.SkillCarried) : "Unspent points are saved for your next level.", plan.SkillLeft == 0));
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        box.AddChild(scroll);
        WizardFrame.KeepScroll(scroll, ScrollMemory, "skills");
        var list = Ui.VBox(2);
        list.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(Ui.Pad(list, 0, 0, 12, 0));
        ((MarginContainer)list.GetParent()).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        bool crossHeader = false;
        list.AddChild(Ui.Section("Class skills"));
        foreach (var s in plan.Skills.OrderBy(s => !s.ClassSkill).ThenBy(s => Model.SkillName(s.Id)))
        {
            if (Model.Skills.TryGetValue(s.Id, out var info) && info.Bool("hidden")) continue;
            if (!s.ClassSkill && !crossHeader) { crossHeader = true; list.AddChild(Ui.Section("Cross-class skills  ·  2 points per rank")); }
            int added = ch.SkillRanks(s.Id);
            int id = s.Id;
            var row = new TipPanel { MouseFilter = Control.MouseFilterEnum.Stop };
            var normal = Styles.Box(added > 0 ? Palette.Accent with { A = 0.07f } : Colors.Transparent, Palette.RadiusSmall, null, 0, 8, 3);
            row.AddThemeStyleboxOverride("panel", normal);
            row.MouseEntered += () => row.AddThemeStyleboxOverride("panel", Styles.Box(new Color(1, 1, 1, 0.05f), Palette.RadiusSmall, null, 0, 8, 3));
            row.MouseExited += () => row.AddThemeStyleboxOverride("panel", normal);
            row.GuiInput += e => { if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) Describe?.Invoke("skill", id); };
            var h = Ui.HBox(10);
            h.MouseFilter = Control.MouseFilterEnum.Ignore;
            row.AddChild(h);
            var icon = UiTheme.Icon(Content!, new[] { info?.Icon ?? "" }, size: 28);
            h.AddChild(icon);
            var name = Ui.Text(Model.SkillName(s.Id), Ui.TextStyle.Body, s.ClassSkill ? Palette.Text : Palette.TextSecondary, 14);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            name.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            name.ClipText = true;
            h.AddChild(name);
            if (info?.Str("ability") is { Length: > 0 } ab) h.AddChild(Chip.Create(ab.ToUpperInvariant(), Palette.TextSecondary, fontSize: 10));
            void Click(bool up)
            {
                int now = ch.SkillRanks(id);
                ch.Skills[id] = SkillRankStep.After(now, up, Input.IsKeyPressed(Key.Shift), s.Current, s.Max, s.Cost, plan.SkillLeftWith(ch.Skills));
                if (ch.Skills[id] == 0) ch.Skills.Remove(id);
                Changed?.Invoke();
            }
            string shift = "\n" + UiLanguage.T("Hold Shift while clicking to go straight to the highest or lowest rank.");
            var minus = Round("−", added <= 0, () => Click(false), UiLanguage.T("Remove a rank") + shift);
            h.AddChild(minus);
            var ranks = Ui.Text(added > 0 ? $"{s.Current}+{added}" : s.Current.ToString(), Ui.TextStyle.Number, added > 0 ? Palette.AccentBright : Palette.Text, 17);
            ranks.CustomMinimumSize = new Vector2(48, 0);
            ranks.HorizontalAlignment = HorizontalAlignment.Center;
            ranks.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            h.AddChild(ranks);
            bool atMax = s.Current + added >= s.Max;
            var plus = Round("+", atMax || plan.SkillLeft < s.Cost, () => Click(true),
                atMax ? UiLanguage.F("At the maximum of {0} ranks", s.Max) : UiLanguage.F("Add a rank ({0} points)", s.Cost) + shift);
            h.AddChild(plus);
            var max = Ui.Text(UiLanguage.F("max {0}", s.Max), Ui.TextStyle.Caption);
            max.CustomMinimumSize = new Vector2(46, 0);
            max.HorizontalAlignment = HorizontalAlignment.Right;
            max.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            h.AddChild(max);
            list.AddChild(row);
        }
        return box;
    }

    // ------------------------------------------------------------------ feats

    public Control Feats()
    {
        var box = Ui.VBox(10);
        box.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        var plan = Plan();
        if (plan == null) { box.AddChild(Waiting()); return box; }
        var ch = Choice();
        int slots = plan.FeatSlots;
        string note = UiLanguage.F("{0} general", plan.GeneralSlots) + (plan.BonusSlots > 0 ? UiLanguage.F("  ·  {0} {1} bonus", plan.BonusSlots, Model.ClassName(plan.Class)) : "");
        foreach (var g in plan.PickGroups) note += $"  ·  {g.Slots} {g.Name}";
        box.AddChild(Budget("Feats to choose", slots - ch.Feats.Count, slots, note, slots == 0 || ch.Feats.Count >= slots));
        if (plan.Granted.Count > 0)
        {
            var granted = new HFlowContainer();
            granted.AddThemeConstantOverride("h_separation", 6);
            granted.AddThemeConstantOverride("v_separation", 6);
            var cap = Ui.Text("Gained automatically", Ui.TextStyle.Caption);
            cap.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            granted.AddChild(cap);
            foreach (var f in plan.Granted)
            {
                int id = f;
                var chip = new TipPanel { MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.PointingHand };
                chip.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg2, Palette.RadiusSmall, Palette.Line, 1, 6, 2));
                var h = Ui.HBox(6);
                h.MouseFilter = Control.MouseFilterEnum.Ignore;
                if (ChargenModel.Icon(Content, Model.Feats.GetValueOrDefault(f)?.Icon ?? "") is { } t)
                    h.AddChild(new TextureRect { Texture = t, CustomMinimumSize = new Vector2(20, 20), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore });
                h.AddChild(Ui.Text(Model.FeatName(f), Ui.TextStyle.Small, Palette.Text));
                chip.AddChild(h);
                chip.GuiInput += e => { if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) Describe?.Invoke("feat", id); };
                // Let the wheel reach the scroll box around the chips.
                chip.MouseFilter = Control.MouseFilterEnum.Pass;
                granted.AddChild(chip);
            }
            // PRC grants dozens at once: they scroll in a fixed strip so the lists below keep their height.
            if (plan.Granted.Count <= 8) box.AddChild(granted);
            else
            {
                var strip = new ScrollContainer { CustomMinimumSize = new Vector2(0, 108), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, Name = "GrantedFeats" };
                granted.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                strip.AddChild(granted);
                box.AddChild(strip);
            }
        }
        var filter = new LineEdit { PlaceholderText = "Search feats", ClearButtonEnabled = true, Text = FeatFilter };
        box.AddChild(filter);
        var locked = plan.LockedChoices.Where(l => !ch.Feats.Contains(l.Feat)).ToDictionary(l => l.Feat);
        var tabRow = new HFlowContainer();
        tabRow.AddThemeConstantOverride("h_separation", 4);
        tabRow.AddThemeConstantOverride("v_separation", 4);
        box.AddChild(tabRow);
        var showLocked = new CheckButton { Text = UiLanguage.T("Show feats you do not qualify for"), ButtonPressed = ShowLockedFeats, FocusMode = Control.FocusModeEnum.None, Name = "ShowLockedFeats" };
        box.AddChild(showLocked);
        var lists = Ui.HBox(10);
        lists.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        lists.CustomMinimumSize = new Vector2(0, 220);
        box.AddChild(lists);
        var available = new ItemList { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, FixedIconSize = new Vector2I(30, 30) };
        var chosen = new ItemList { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, FixedIconSize = new Vector2I(30, 30) };
        // 选一个专长会整步重绘：两栏的滚动位置要留住
        KeepListScroll(available, "feats-available");
        KeepListScroll(chosen, "feats-chosen");
        foreach (var l in new[] { available, chosen }) l.AddThemeFontSizeOverride("font_size", Palette.FontSmall + 1);
        var left = Ui.VBox(6);
        left.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        left.AddChild(Ui.Section("Available"));
        left.AddChild(available);
        var mid = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        mid.AddThemeConstantOverride("separation", 8);
        var right = Ui.VBox(6);
        right.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        right.AddChild(Ui.Section(UiLanguage.F("Chosen  ·  {0} of {1}", ch.Feats.Count, slots)));
        right.AddChild(chosen);
        lists.AddChild(left);
        lists.AddChild(mid);
        lists.AddChild(right);

        // 某一类名额用完后，只能用那类名额的专长就先不列出来；退回一个专长会再出现
        var options = plan.FeatOptions(ch.Feats).OrderBy(Model.FeatName).ToList();
        var lockedOptions = locked.Keys.OrderBy(Model.FeatName).ToList();
        var shown = new List<int>();
        var headerKeys = new Dictionary<int, string>();   // list row of a kind's heading -> the kind
        void FillAvailable()
        {
            available.Clear();
            shown.Clear();
            string q = filter.Text.Trim();
            bool Visible(int f) => (FeatTab == "all" || FeatTabOf(f) == FeatTab)
                && (q.Length == 0 || Model.FeatName(f).Contains(q, StringComparison.OrdinalIgnoreCase));
            headerKeys.Clear();
            // The "All" tab folds the feats by kind (a heading each, click to open); a search keeps every group open, and so
            // does a single kind's own tab, which has no headings at all.
            bool folding = FeatTab == "all";
            bool Open(string key) => q.Length > 0 || FeatOpenGroups.Contains(key);
            int KindOrder(int f) => Array.FindIndex(FeatPicking.Tabs, t => t.Key == FeatTabOf(f));
            string GroupLabel(string key) => key.StartsWith("class:", StringComparison.Ordinal) && int.TryParse(key[6..], out int cls)
                ? Model.ClassName(cls) : UiLanguage.T(FeatPicking.Tabs.FirstOrDefault(t => t.Key == key).Label ?? "Other");
            // 可选的在前、未满足前置条件的（灰色，不能加入，悬停和点选都能看到缺什么）接在同一种类后面
            var rows = options.Where(Visible).Select(f => (F: f, Locked: false))
                .Concat(ShowLockedFeats ? lockedOptions.Where(Visible).Select(f => (F: f, Locked: true)) : [])
                .OrderBy(r => folding ? KindOrder(r.F) : 0).ThenBy(r => folding ? Model.FeatGroup(r.F) : "", StringComparer.Ordinal).ThenBy(r => r.Locked).ToList();
            string? current = null;
            foreach (var (f, isLocked) in rows)
            {
                string kind = Model.FeatGroup(f);
                if (folding && kind != current)
                {
                    current = kind;
                    int count = rows.Count(r => Model.FeatGroup(r.F) == kind);
                    int h = available.AddItem($"{(Open(kind) ? "▾" : "▸")}  {GroupLabel(kind)}   {count}", null, false);
                    available.SetItemCustomFgColor(h, Palette.AccentBright);
                    available.SetItemTooltip(h, UiLanguage.T("Click to fold or unfold"));
                    headerKeys[h] = kind;
                    shown.Add(-1);
                }
                if (folding && !Open(kind)) continue;
                var name = Model.FeatName(f);
                var icon = ChargenModel.Icon(Content, Model.Feats.GetValueOrDefault(f)?.Icon ?? "");
                if (isLocked)
                {
                    int i = available.AddItem(name, icon);
                    available.SetItemCustomFgColor(i, Palette.TextSecondary with { A = 0.6f });
                    available.SetItemTooltip(i, UiLanguage.T("Prerequisites not met") + "\n" + ClassReasonText.FeatChinese(locked[f].Why));
                }
                else
                {
                    var groups = plan.GroupsOf(f);
                    bool bonusOnly = !plan.GeneralChoices.Contains(f) && groups.Length == 0;
                    int i = available.AddItem(name + (groups.Length > 0 ? "  · " + groups : bonusOnly ? UiLanguage.T("  · bonus") : ""), icon);
                    if (bonusOnly) available.SetItemCustomFgColor(i, Palette.Accent);
                    available.SetItemTooltip(i, bonusOnly ? UiLanguage.F("{0}: only as a {1} bonus feat", name, Model.ClassName(plan.Class)) : UiLanguage.F("{0}: double-click to take it", name));
                }
                shown.Add(f);
            }
        }
        void BuildTabs()
        {
            foreach (var c in tabRow.GetChildren()) c.QueueFree();
            var pool = options.Concat(ShowLockedFeats ? lockedOptions : []).ToList();
            foreach (var (key, label) in FeatPicking.Tabs)
            {
                int count = key == "all" ? pool.Count : pool.Count(f => FeatTabOf(f) == key);
                if (key != "all" && count == 0 && FeatTab != key) continue;
                string k = key;
                var b = new Button { Text = $"{UiLanguage.T(label)}  {count}", ToggleMode = true, ButtonPressed = FeatTab == key, FocusMode = Control.FocusModeEnum.None, Name = "FeatTab_" + key };
                b.Pressed += () => { FeatTab = k; BuildTabs(); FillAvailable(); };
                tabRow.AddChild(b);
            }
        }
        BuildTabs();
        FillAvailable();
        filter.TextChanged += _ => { FeatFilter = filter.Text; FillAvailable(); };
        showLocked.Toggled += on => { ShowLockedFeats = on; BuildTabs(); FillAvailable(); };
        foreach (var f in ch.Feats)
        {
            int i = chosen.AddItem(Model.FeatName(f), ChargenModel.Icon(Content, Model.Feats.GetValueOrDefault(f)?.Icon ?? ""));
            chosen.SetItemTooltip(i, "Double-click to remove");
        }
        void Add()
        {
            var sel = available.GetSelectedItems();
            if (sel.Length == 0 || locked.ContainsKey(shown[sel[0]]) || !plan.FeatFits(shown[sel[0]], ch.Feats)) return;
            ch.Feats.Add(shown[sel[0]]);
            Changed?.Invoke();
        }
        void Remove()
        {
            var sel = chosen.GetSelectedItems();
            if (sel.Length == 0) return;
            ch.Feats.RemoveAt(sel[0]);
            Changed?.Invoke();
        }
        available.ItemSelected += i => Describe?.Invoke("feat", shown[(int)i]);
        available.ItemActivated += _ => Add();
        available.ItemClicked += (i, _, button) =>
        {
            if (button != (long)MouseButton.Left || !headerKeys.TryGetValue((int)i, out var kind)) return;
            if (!FeatOpenGroups.Remove(kind)) FeatOpenGroups.Add(kind);
            FillAvailable();
        };
        chosen.ItemSelected += i => Describe?.Invoke("feat", ch.Feats[(int)i]);
        chosen.ItemActivated += _ => Remove();
        var add = Ui.Button("Add", Add, "", null);
        add.CustomMinimumSize = new Vector2(96, 34);
        add.TooltipText = "Take the selected feat";
        add.Disabled = ch.Feats.Count >= slots;
        available.ItemSelected += i => add.Disabled = ch.Feats.Count >= slots || locked.ContainsKey(shown[(int)i]);
        mid.AddChild(add);
        var remove = Ui.Button("Remove", Remove, "GhostButton", null);
        remove.CustomMinimumSize = new Vector2(96, 34);
        remove.TooltipText = "Give back the selected chosen feat";
        mid.AddChild(remove);
        return box;
    }

    // ------------------------------------------------------------------ spells

    public Control Spells()
    {
        var box = Ui.VBox(10);
        box.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        var plan = Plan();
        if (plan == null) { box.AddChild(Waiting()); return box; }
        var ch = Choice();
        var pick = plan.Spells.FirstOrDefault(p => p.Needed);
        if (pick == null && !plan.CanSwapSpells)
        {
            box.AddChild(Ui.Text("No new spells at this level.", Ui.TextStyle.Secondary));
            if (plan.CanSwapMantles) box.AddChild(MantleSwapRow(plan, ch));
            return box;
        }
        pick ??= new LevelPlanView.SpellPickView();
        if (pick.Kind.Length > 0) return KnownSpells(plan, pick, ch);   // invocations, utterances, mysteries: the system's own step
        int picked = ch.Spells.Values.Sum(l => l.Count);
        int needed = pick.AnyLevel > 0 ? pick.AnyLevel : pick.PerLevel.Values.Sum();
        string note = pick.Kind.Length > 0 ? PrcKnownNote(pick, ch)
            : plan.ManeuverSlots + plan.StanceSlots > 0
            ? UiLanguage.F("{0} maneuvers + {1} stances: up to level {2} (set by the initiator level; same-discipline prerequisites must be met).", plan.ManeuverSlots, plan.StanceSlots, pick.MaxLevel)
            : pick.AdvancedLearning
            ? UiLanguage.F("Advanced Learning: add a spell of level {0} from the wider list to the spells you know.", pick.MaxLevel <= 0 ? "0" : string.Format("0–{0}", pick.MaxLevel))
            : pick.AnyLevel > 0
            ? UiLanguage.F("Add spells of level {0} to your spellbook.", pick.MaxLevel <= 0 ? "0" : string.Format("0–{0}", pick.MaxLevel))
            : string.Join("  ·  ", pick.PerLevel.Where(k => k.Value > 0).Select(k => UiLanguage.F("{0}: {1} of {2}", k.Key == 0 ? UiLanguage.T("Cantrips") : UiLanguage.F("Level {0}", k.Key), ch.Spells.GetValueOrDefault(k.Key)?.Count ?? 0, k.Value)));
        if (needed > 0)
            box.AddChild(Budget(pick.Kind switch
            {
                "invocation" => "Invocations to learn", "utterance" => "Utterances to learn", "mystery" => "Mysteries to learn",
                _ => plan.ManeuverSlots + plan.StanceSlots > 0 ? "Maneuvers to learn" : "Spells to learn",
            }, needed - picked, needed, note, !plan.ErrorsFor("spells").Any()));
        // 自发施法换法术（术士等）：忘掉一个已知法术，换成同环的另一个
        if (plan.CanSwapSpells) box.AddChild(SpellSwapRow(plan, ch));
        if (plan.CanSwapMantles) box.AddChild(MantleSwapRow(plan, ch));
        // 换招式：三个武术职业在第 4 级及之后的偶数等级可以用一个普通招式换掉一个已知招式
        if (plan.CanSwapManeuvers)
        {
            var swapRow = Ui.HBox(8);
            swapRow.AddChild(Ui.Text(UiLanguage.T("Swap a maneuver:"), Ui.TextStyle.Small));
            var forgetables = plan.KnownManeuvers.Where(k => !k.Stance).ToList();
            var forget = new OptionButton { CustomMinimumSize = new Vector2(200, 0) };
            forget.AddItem(UiLanguage.T("(no swap)"));
            foreach (var k in forgetables) forget.AddItem(Model.SpellName(k.Spell));
            int forgetIndex = forgetables.FindIndex(k => k.Spell == ch.ManeuverSwapForget);
            forget.Selected = forgetIndex + 1;
            var learn = new OptionButton { CustomMinimumSize = new Vector2(200, 0) };
            learn.AddItem(UiLanguage.T("(no swap)"));
            var learnables = plan.ManeuverEntries
                .Where(e => !e.Stance && (e.Enabled || e.Spell == ch.ManeuverSwapLearn)).ToList();
            foreach (var e in learnables) learn.AddItem(Model.SpellName(e.Spell));
            int learnIndex = learnables.FindIndex(e => e.Spell == ch.ManeuverSwapLearn);
            learn.Selected = learnIndex + 1;
            void Sync()
            {
                ch.ManeuverSwapForget = forget.Selected <= 0 ? -1 : forgetables[forget.Selected - 1].Spell;
                ch.ManeuverSwapLearn = learn.Selected <= 0 ? -1 : learnables[learn.Selected - 1].Spell;
                if ((ch.ManeuverSwapForget < 0) != (ch.ManeuverSwapLearn < 0))
                {
                    ch.ManeuverSwapForget = -1;
                    ch.ManeuverSwapLearn = -1;
                    forget.Selected = 0;
                    learn.Selected = 0;
                }
                Changed?.Invoke();
            }
            forget.ItemSelected += _ => Sync();
            learn.ItemSelected += _ => Sync();
            swapRow.AddChild(forget);
            swapRow.AddChild(Ui.Text("→", Ui.TextStyle.Small));
            swapRow.AddChild(learn);
            box.AddChild(swapRow);
        }
        foreach (var (lvl, list) in pick.Granted)
        {
            var g = Ui.Text(UiLanguage.F("Learnt automatically ({0}): ", lvl == 0 ? UiLanguage.T("cantrips") : UiLanguage.F("level {0}", lvl)) + string.Join(", ", list.Select(Model.SpellName)), Ui.TextStyle.Small);
            g.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            g.CustomMinimumSize = new Vector2(400, 0);
            box.AddChild(g);
        }
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        box.AddChild(scroll);
        WizardFrame.KeepScroll(scroll, ScrollMemory, "spells");
        var content = Ui.VBox(10);
        content.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(Ui.Pad(content, 2, 2, 12, 2));
        ((MarginContainer)content.GetParent()).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        // 招式模式：把招式表里的条目全列出来（不可选的置灰）；否则用浮现法术候选。
        var maneuverMode = plan.ManeuverSlots + plan.StanceSlots > 0;
        string stowKind = maneuverMode ? HiddenSpells.Maneuver : HiddenSpells.Spell;
        var stowRow = Ui.HBox(8);
        stowRow.AddChild(HiddenSpells.ToggleChip(stowKind, () => Changed?.Invoke()));
        stowRow.AddChild(Ui.Text(UiLanguage.T("Hold Ctrl and click a spell (or maneuver) to hide it."), Ui.TextStyle.Caption, Palette.TextMuted));
        box.AddChild(stowRow);
        // 架势集合：优先用服务端下发的全量条目（含已选），回退到 stanceSpells。
        var stanceSet = plan.ManeuverEntries.Count > 0
            ? plan.ManeuverEntries.Where(e => e.Stance).Select(e => e.Spell).ToHashSet()
            : plan.StanceSpells;
        IEnumerable<(int Lvl, List<int> Options)> choiceGroups = maneuverMode
            ? plan.ManeuverEntries.GroupBy(e => e.Level).OrderBy(g => g.Key)
                .Select(g => (g.Key, g.Select(e => e.Spell).ToList()))
            : pick.Choices.OrderBy(k => k.Key).Select(kv => (kv.Key, kv.Value));
        foreach (var (lvl, options) in choiceGroups)
        {
            if (pick.AnyLevel == 0 && pick.PerLevel.GetValueOrDefault(lvl) == 0) continue;
            content.AddChild(Ui.Section(pick.Kind.Length > 0 ? PrcKnownGroup(pick.Kind, lvl) : lvl == 0 ? "Cantrips" : UiLanguage.F("Level {0}", lvl)));
            var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            grid.AddThemeConstantOverride("h_separation", 8);
            grid.AddThemeConstantOverride("v_separation", 8);
            content.AddChild(grid);
            // One already picked stays in the list, or it couldn't be taken back.
            foreach (var sp in options.Where(x => !HiddenSpells.LeftOut(stowKind, x) || ch.Spells.GetValueOrDefault(lvl)?.Contains(x) == true).OrderBy(Model.SpellName))
            {
                bool on = ch.Spells.GetValueOrDefault(lvl)?.Contains(sp) == true;
                bool isStance = stanceSet.Contains(sp);
                // 服务端已经把「前置不够 / 环位不够 / 名额用完」都算进 enabled：不可选的直接置灰。
                var entryInfo = plan.ManeuverEntries.FirstOrDefault(x => x.Spell == sp);
                bool entryOk = entryInfo is null || entryInfo.Enabled;
                var card = SelectCard.Create(Model.SpellName(sp),
                    maneuverMode ? (isStance ? UiLanguage.T("Stance") : UiLanguage.T("maneuver")) : null,
                    ChargenModel.Icon(Content, Model.Spells.GetValueOrDefault(sp)?.Icon ?? ""), 32, pad: 8);
                card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                card.Selected = on;
                if (HiddenSpells.IsHidden(stowKind, sp)) card.Modulate = new Color(1f, 1f, 1f, 0.35f);
                if (on) card.Trailing.AddChild(Chip.Create("Learnt", Palette.Accent, solid: true, fontSize: 10));
                // 招式 / 架势各占各的名额；已满的那一类直接置灰不可选。
                if (maneuverMode && !on)
                {
                    var all = ch.Spells.Values.SelectMany(x => x).ToList();
                    int stancesPicked = all.Count(stanceSet.Contains);
                    int maneuversPicked = all.Count - stancesPicked;
                    bool budgetFull = isStance ? stancesPicked >= plan.StanceSlots : maneuversPicked >= plan.ManeuverSlots;
                    card.Disabled = !entryOk || budgetFull;
                    if (!entryOk && entryInfo is { Why.Length: > 0 }) card.TooltipText = entryInfo.Why;
                }
                int level = lvl, spell = sp;
                card.MouseEntered += () => Describe?.Invoke("spell", spell);
                if (!card.Disabled) card.Pressed += () =>
                {
                    if (Input.IsKeyPressed(Key.Ctrl)) { HiddenSpells.Toggle(stowKind, spell); Changed?.Invoke(); return; }
                    Describe?.Invoke("spell", spell);
                    Toggle((level, spell));
                };
                grid.AddChild(card);
            }
        }
        void Toggle((int Level, int Spell) r)
        {
            var l = ch.Spells.TryGetValue(r.Level, out var existing) ? existing : ch.Spells[r.Level] = new List<int>();
            if (!l.Remove(r.Spell))
            {
                int limit = pick.AnyLevel > 0 ? pick.AnyLevel - ch.Spells.Values.Sum(x => x.Count) : pick.PerLevel.GetValueOrDefault(r.Level) - l.Count;
                if (limit <= 0) return;
                l.Add(r.Spell);
            }
            if (l.Count == 0) ch.Spells.Remove(r.Level);
            Changed?.Invoke();
        }
        return box;
    }

    /// <summary>Request 774: the primary mantle that goes secondary and the secondary one that takes its place; both or neither.</summary>
    Control MantleSwapRow(LevelPlanView plan, OpenWinter.Game.Progression.LevelChoice ch)
    {
        var col = Ui.VBox(4);
        var row = Ui.HBox(8);
        row.AddChild(Ui.Text(UiLanguage.T("Exchange mantles:"), Ui.TextStyle.Small));
        OptionButton Pick(string name, string none, List<int> feats, int now, Action<int> set)
        {
            var box = new OptionButton { CustomMinimumSize = new Vector2(220, 0), Name = name };
            box.AddItem(UiLanguage.T(none));
            foreach (int f in feats) box.AddItem(Model.FeatName(f));
            box.Selected = feats.IndexOf(now) + 1;
            box.ItemSelected += i =>
            {
                set(i <= 0 ? -1 : feats[(int)i - 1]);
                if (i > 0) Describe?.Invoke("feat", feats[(int)i - 1]);
                Changed?.Invoke();
            };
            return box;
        }
        row.AddChild(Pick("MantleSwapPrimary", "(primary mantle to give up)", plan.MantlePrimary, ch.MantleSwapPrimary, f => ch.MantleSwapPrimary = f));
        row.AddChild(Ui.Text("⇄", Ui.TextStyle.Small));
        row.AddChild(Pick("MantleSwapSecondary", "(secondary mantle to raise)", plan.MantleSecondary, ch.MantleSwapSecondary, f => ch.MantleSwapSecondary = f));
        col.AddChild(row);
        foreach (var err in plan.ErrorsFor("mantle-swap")) col.AddChild(Ui.Text(err, Ui.TextStyle.Small));
        return col;
    }

    /// <summary>换法术：左边选要忘掉的已知法术，右边选同环的新法术（选了左边才列右边）。</summary>
    Control SpellSwapRow(LevelPlanView plan, OpenWinter.Game.Progression.LevelChoice ch)
    {
        var col = Ui.VBox(4);
        var row = Ui.HBox(8);
        // An invoker trades an invocation for one of the same grade or lower (PRC8's "[Replace]").
        bool invocation = plan.Spells.Any(p => p.Class == plan.SpellSwapClass && p.Kind == "invocation");
        row.AddChild(Ui.Text(UiLanguage.T(invocation ? "Exchange a known invocation:" : "Exchange a known spell:"), Ui.TextStyle.Small));
        var forgetables = plan.SwappableSpells.Where(k => plan.SwapChoices.ContainsKey(k.Level))
            .OrderBy(k => k.Level).ThenBy(k => Model.SpellName(k.Spell)).ToList();
        var forget = new OptionButton { CustomMinimumSize = new Vector2(220, 0), Name = "SpellSwapForget" };
        forget.AddItem(UiLanguage.T("(no exchange)"));
        foreach (var k in forgetables) forget.AddItem(SwapLabel(k.Level, k.Spell));
        int fi = forgetables.FindIndex(k => k.Spell == ch.SpellSwapForget);
        forget.Selected = fi + 1;
        var learn = new OptionButton { CustomMinimumSize = new Vector2(220, 0), Name = "SpellSwapLearn" };
        learn.AddItem(UiLanguage.T(invocation ? "(choose the new invocation: same grade or lower)" : "(choose the new spell)"));
        var learnables = fi >= 0 ? plan.SwapChoices[forgetables[fi].Level].OrderBy(Model.SpellName).ToList() : new List<int>();
        foreach (var sp in learnables) learn.AddItem(Model.SpellName(sp));
        learn.Selected = learnables.IndexOf(ch.SpellSwapLearn) + 1;
        learn.Disabled = fi < 0;
        forget.ItemSelected += i =>
        {
            ch.SpellSwapForget = i <= 0 ? -1 : forgetables[(int)i - 1].Spell;
            ch.SpellSwapLearn = -1;
            Changed?.Invoke();
        };
        learn.ItemSelected += i =>
        {
            ch.SpellSwapLearn = i <= 0 ? -1 : learnables[(int)i - 1];
            Changed?.Invoke();
        };
        forget.ItemSelected += _ => { if (ch.SpellSwapForget >= 0) Describe?.Invoke("spell", ch.SpellSwapForget); };
        learn.ItemSelected += _ => { if (ch.SpellSwapLearn >= 0) Describe?.Invoke("spell", ch.SpellSwapLearn); };
        row.AddChild(forget);
        row.AddChild(Ui.Text("→", Ui.TextStyle.Small));
        row.AddChild(learn);
        col.AddChild(row);
        foreach (var err in plan.ErrorsFor("spell-swap")) col.AddChild(Ui.Text(err, Ui.TextStyle.Small));
        return col;

        string SwapLabel(int level, int spell) => (invocation ? UiLanguage.T(level switch { 1 => "Least invocation", 2 => "Lesser invocation", 3 => "Greater invocation", _ => "Dark invocation" })
            : level == 0 ? UiLanguage.T("Cantrip") : UiLanguage.F("Level {0}", level)) + "  " + Model.SpellName(spell);
    }

    // ------------------------------------------------------------------ class options

    /// <summary>The class options, scrollable (the variant list alone can be long; without this the wheel did nothing and the lower cards were out of reach).</summary>
    public Control Options() => OptionsBody();

    ScrollContainer OptionsBody()
    {
        var box = Ui.VBox(12);
        box.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, Name = "OptionsScroll" };
        scroll.AddChild(box);
        WizardFrame.KeepScroll(scroll, ScrollMemory, "options");   // a click redraws the step: back to where it was, not the top
        var plan = Plan();
        if (plan == null) return scroll;
        var ch = Choice();
        if (plan.Variants.Count > 0) VariantCards(box, plan, ch);   // first: what a variant replaces decides the rest
        if (plan.PickDomains)
        {
            box.AddChild(Ui.Section("Domains  ·  choose two"));
            var row = Ui.HBox(12);
            row.AddChild(Picker(Model.Domains, ch.Domain1, v => { ch.Domain1 = v; Changed?.Invoke(); }, "domain"));
            row.AddChild(Picker(Model.Domains, ch.Domain2, v => { ch.Domain2 = v; Changed?.Invoke(); }, "domain"));
            box.AddChild(row);
        }
        if (plan.PickSchool)
        {
            box.AddChild(Ui.Section("School of magic"));
            box.AddChild(Picker(Model.Schools, ch.School, v => { if (v != ch.School) ch.Barred.Clear(); ch.School = v; Changed?.Invoke(); }, "school"));
            if (plan.BarredSchools > 0)
            {
                box.AddChild(Ui.Section(plan.BarredSchools == 1 ? "School to give up" : "Schools to give up  ·  choose two"));
                // Neither the specialty, divination, nor "General" (rows 0, 3 and the chosen one) can be given up.
                var rest = Model.Schools.Where(e => e.Key is >= 1 and <= 8 && e.Key != 3 && e.Key != ch.School).ToDictionary(e => e.Key, e => e.Value);
                var line = Ui.HBox(12);
                for (int n = 0; n < plan.BarredSchools; n++)
                {
                    int at = n;
                    line.AddChild(Picker(rest, at < ch.Barred.Count ? ch.Barred[at] : -1, v =>
                    {
                        while (ch.Barred.Count <= at) ch.Barred.Add(-1);
                        ch.Barred[at] = v;
                        Changed?.Invoke();
                    }, "school"));
                }
                box.AddChild(line);
            }
        }
        if (plan.PickFamiliar)
        {
            var familiarTable = ch.PnpFamiliars && Model.PnpFamiliars.Count > 0 ? Model.PnpFamiliars : Model.Familiars;
            string familiarSource = ch.PnpFamiliars && Model.PnpFamiliars.Count > 0 ? "prc_familiar" : "hen_familiar";
            AssociateRow(box, "Familiar", familiarSource, familiarTable, ch.Familiar, v => ch.Familiar = v, ch.FamiliarName, n => ch.FamiliarName = n);
        }
        if (plan.PickCompanion)
        {
            // request 280: a stronger companion only once the master's level is above what it takes off
            // F8-74: and only those its variants allow (a druid's elementals come with Elemental Companion and nothing else)
            var companions = Model.Companions.Where(e => plan.CompanionOffered(e.Key))
                .Where(e => LevelAdj(e.Value) is var adj && (adj == 0 || plan.CompanionLevel - adj >= 1))
                .ToDictionary(e => e.Key, e => e.Value);
            AssociateRow(box, "Animal companion", Model.CompanionTable, companions, ch.Companion, v => ch.Companion = v, ch.CompanionName, n => ch.CompanionName = n);
        }
        if (plan.ClassAdvanceChoices.Count > 1)   // request 693: one class gives the features and the casting
            CastAdvanceRow(box, "Class this level raises", plan.ClassAdvanceChoices, ch.ClassAdvance >= 0 ? ch.ClassAdvance : plan.ClassAdvanceChosen,
                v => { ch.ClassAdvance = v; ch.CastAdvance = -1; });
        else if (plan.PickCastAdvance)
        {
            bool two = plan.CastAdvanceDivineChoices.Count > 0;
            if (plan.CastAdvanceChoices.Count > 1)
                CastAdvanceRow(box, two ? "Arcane spellcasting class this level raises" : "Spellcasting class this level raises",
                    plan.CastAdvanceChoices, ch.CastAdvance >= 0 ? ch.CastAdvance : plan.CastAdvanceChosen, v => ch.CastAdvance = v);
            if (plan.CastAdvanceDivineChoices.Count > 1)
                CastAdvanceRow(box, "Divine spellcasting class this level raises",
                    plan.CastAdvanceDivineChoices, ch.CastAdvanceDivine >= 0 ? ch.CastAdvanceDivine : plan.CastAdvanceDivineChosen, v => ch.CastAdvanceDivine = v);
        }
        if (!plan.HasOptions) box.AddChild(Ui.Text("No class options at this level.", Ui.TextStyle.Secondary));
        // After the redraw the host may have put its own help back: show the variant being read again.
        if (DescribedVariant.Length > 0 && plan.Variants.FirstOrDefault(v => v.Label == DescribedVariant) is { } shown)
            Callable.From(() => DescribeVariant(shown)).CallDeferred();
        return scroll;
    }

    /// <summary>
    /// Class variants, alternate class features and substitution levels (fork_variant): a card each, "replaces" under the name.
    /// Several can be taken as long as they replace different features; a card that clashes with a taken one is greyed and says
    /// which feature both want. A substitution level takes the place of this class level (only one of them).
    /// Request 417: tabs as on the class page (every variant / only fully played), a search over names, descriptions and
    /// replaced features, and the cards grouped as the player picks (by source book, by the feature they replace, or by kind)
    /// under headings that fold; each card carries its grade in the class page's gold frame, and the book and kind it isn't
    /// grouped by. The most complete come first, ones held back by an earlier choice last.
    /// </summary>
    void VariantCards(VBoxContainer box, LevelPlanView plan, LevelChoice ch)
    {
        box.AddChild(Ui.Section("Class variants"));
        var hint = Ui.Text("Variants that replace different features can be taken together; ones that replace the same feature can't.", Ui.TextStyle.Secondary);
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(hint);
        bool Taken(LevelPlanView.VariantView v) => v.SubLevel ? ch.SubLevel == v.Label : ch.Variants.Contains(v.Label);

        var empty = Ui.Text("No variant matches. Clear the search or pick \"All variants\".", Ui.TextStyle.Secondary);
        empty.Visible = false;
        var groups = new List<(string Key, Control Section, Button Head, Control Grid, string Title, List<(LevelPlanView.VariantView V, SelectCard Card)> Cards)>();
        var cards = new List<(LevelPlanView.VariantView V, SelectCard Card, Label Status)>();
        var holder = Ui.VBox(10);

        // The bar: the grade tabs, how to group, the search.
        var bar = Ui.HBox(6);
        box.AddChild(bar);
        var shown = new List<Control>();
        var none = Ui.Text("This level takes no variant: the class as the book first wrote it. Pick another tab to choose one.", Ui.TextStyle.Secondary);
        none.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        var tabGroup = new ButtonGroup();
        var tabs = new List<(string Text, int Mode, string Name)> { (UiLanguage.F("All variants ({0})", plan.Variants.Count), 0, "VariantsAllTab") };
        if (plan.Variants.Any(v => v.RestoreRank < 3)) tabs.Add((UiLanguage.F("Fully played ({0})", plan.Variants.Count(v => v.RestoreRank == 0)), 1, "VariantsFullTab"));
        tabs.Add((UiLanguage.T("No variant"), 2, "VariantsNoneTab"));
        if (VariantsTab == 1 && tabs.Count == 2) VariantsTab = 0;
        foreach (var (text, mode, name) in tabs)
        {
            var tab = new Button { Text = text, ToggleMode = true, ButtonGroup = tabGroup, ButtonPressed = VariantsTab == mode, FocusMode = Control.FocusModeEnum.None, Name = name };
            if (mode == 2) tab.TooltipText = UiLanguage.T("Take the class as written: clears the variants picked at this level and hides the list.");
            tab.Pressed += () => { VariantsTab = mode; if (mode == 2) DropAll(); Filter(); };
            bar.AddChild(tab);
        }
        bar.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        var groupBy = new OptionButton { FocusMode = Control.FocusModeEnum.None, Name = "VariantsGroupBy", TooltipText = UiLanguage.T("How the variants are grouped") };
        foreach (var text in new[] { "Group by source book", "Group by replaced feature", "Group by kind" }) groupBy.AddItem(UiLanguage.T(text));
        groupBy.Selected = VariantsGroupBy;
        groupBy.ItemSelected += i => { VariantsGroupBy = (int)i; Build(); };
        bar.AddChild(groupBy);
        shown.Add(groupBy);
        var search = new LineEdit
        {
            Text = VariantsSearch, PlaceholderText = UiLanguage.T("Search names, descriptions, replaced features"), ClearButtonEnabled = true,
            CustomMinimumSize = new Vector2(240, 0), Name = "VariantsSearch",
        };
        search.TextChanged += t => { VariantsSearch = t; Filter(); };
        bar.AddChild(search);
        shown.Add(search);
        if (plan.Variants.Any(v => v.RestoreRank < 3))
        {
            var legend = Ui.Text("Gold \"Fully played\": every ability the book gives is in the game. \"Partly played\": some are, the description lists the rest. Grey \"Marker only\": only its feat for now.", Ui.TextStyle.Caption, Palette.AccentBright);
            legend.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            box.AddChild(legend);
            shown.Add(legend);
        }
        box.AddChild(holder);
        box.AddChild(empty);
        box.AddChild(none);
        shown.Add(holder);

        // "No variant": nothing this level offers stays picked.
        void DropAll()
        {
            bool any = false;
            foreach (var v in plan.Variants)
                if (v.SubLevel ? ch.SubLevel == v.Label : ch.Variants.Contains(v.Label))
                {
                    if (v.SubLevel) ch.SubLevel = ""; else ch.Variants.Remove(v.Label);
                    any = true;
                }
            if (any) { Refresh(); Changed?.Invoke(); }
        }

        void Refresh()
        {
            foreach (var (v, card, status) in cards)
            {
                bool taken = Taken(v);
                string? why = null;
                if (!taken)
                    foreach (var (o, _, _) in cards)
                        if (o != v && Taken(o) && v.ClashWith(o) is { } on) { why = UiLanguage.F("Can't be combined with {0}: both want {1}", o.Name, on); break; }
                if (why == null && v.Blocked) why = UiLanguage.T("Clashes with a variant already taken");
                card.Selected = taken;
                card.Disabled = !taken && why != null;
                string replaces = v.Replaces.Count > 0 ? UiLanguage.F("Replaces: {0}", string.Join(UiLanguage.T(", "), v.Replaces.Select(r => r.Name))) : "";
                string kind = v.SubLevel ? UiLanguage.F("Substitution level for class level {0}", v.Level) : "";
                status.Text = string.Join('\n', new[] { kind, replaces, why ?? "" }.Where(t => t.Length > 0));
                status.Visible = status.Text.Length > 0;
                status.AddThemeColorOverride("font_color", why != null ? Palette.Danger.Lightened(0.2f) : Palette.TextSecondary);
            }
        }
        void Filter()
        {
            bool off = VariantsTab == 2;
            foreach (var c in shown) c.Visible = !off;
            none.Visible = off;
            if (off) { empty.Visible = false; return; }
            foreach (var (key, section, head, grid, title, list) in groups)
            {
                int shown = 0;
                foreach (var (v, card) in list)
                {
                    card.Visible = Taken(v) || (VariantsTab != 1 || v.RestoreRank == 0) && Matches(v, VariantsSearch);
                    if (card.Visible) shown++;
                }
                // Folded until opened; a search, or a variant already taken in the group, keeps it open.
                bool folded = !(VariantsOpen.Contains(key) || VariantsSearch.Length > 0 || list.Any(x => Taken(x.V)));
                section.Visible = shown > 0;
                grid.Visible = !folded;
                head.Text = $"{(folded ? "▸" : "▾")}  {title}   {shown}";
            }
            empty.Visible = groups.All(g => !g.Section.Visible);
        }
        void Build()
        {
            foreach (var child in holder.GetChildren()) child.QueueFree();
            groups.Clear();
            cards.Clear();
            int mode = VariantsGroupBy;
            IEnumerable<(string Key, string Title, int Order)> KeysOf(LevelPlanView.VariantView v) => mode switch
            {
                0 => [(v.Source.Length > 0 ? v.Source : "~", v.Source.Length > 0 ? BookName(v.Source) : UiLanguage.T("Other sources"), v.Source.Length > 0 ? 0 : 1)],
                1 => v.Replaces.Count > 0 && v.Replaces.Any(r => r.Name.Length > 0)
                    ? v.Replaces.Where(r => r.Name.Length > 0).Select(r => (r.Name, UiLanguage.F("Replaces {0}", r.Name), 0))
                    : [("~", UiLanguage.T("Replaces nothing"), 1)],
                _ => [(v.Kind, KindName(v.Kind), Array.IndexOf(Kinds, v.Kind) is int k and >= 0 ? k : Kinds.Length)],
            };
            // A variant replacing two features shows under each; the first group it lands in owns the card's selection all the same.
            var byGroup = plan.Variants.SelectMany(v => KeysOf(v).Select(k => (k.Key, k.Title, k.Order, V: v)))
                .GroupBy(x => x.Key).Select(g => (Key: g.Key, g.First().Title, g.First().Order, Items: g.Select(x => x.V).ToList()))
                .OrderBy(g => g.Order).ThenByDescending(g => g.Items.Count).ThenBy(g => g.Title, StringComparer.CurrentCulture);
            foreach (var g in byGroup)
            {
                string key = mode + ":" + g.Key;
                var section = Ui.VBox(6);
                // The heading folds its cards away; a rule runs to the edge.
                var headRow = Ui.HBox(8);
                var head = new Button { Flat = true, FocusMode = Control.FocusModeEnum.None, Alignment = HorizontalAlignment.Left, Name = "VariantsGroup", MouseDefaultCursorShape = Control.CursorShape.PointingHand };
                head.AddThemeFontSizeOverride("font_size", 15);
                head.AddThemeColorOverride("font_color", Palette.AccentBright);
                head.AddThemeColorOverride("font_hover_color", Palette.AccentBright.Lightened(0.2f));
                head.TooltipText = UiLanguage.T("Click to fold or unfold");
                head.Pressed += () => { if (!VariantsOpen.Remove(key)) VariantsOpen.Add(key); Filter(); };
                headRow.AddChild(head);
                headRow.AddChild(new ColorRect { Color = Palette.Accent with { A = 0.3f }, CustomMinimumSize = new Vector2(0, 1), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore });
                section.AddChild(headRow);
                var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                grid.AddThemeConstantOverride("h_separation", 8);
                grid.AddThemeConstantOverride("v_separation", 8);
                section.AddChild(grid);
                holder.AddChild(section);
                var list = new List<(LevelPlanView.VariantView, SelectCard)>();
                // The most complete first; those an earlier level already rules out at the end.
                foreach (var v in g.Items.OrderBy(v => v.Blocked ? 1 : 0).ThenBy(v => v.RestoreRank).ThenBy(v => v.Name, StringComparer.CurrentCulture))
                {
                    var (card, status) = VariantCard(v, mode, ch, Taken, () => { Refresh(); Filter(); Changed?.Invoke(); });
                    cards.Add((v, card, status));
                    list.Add((v, card));
                    grid.AddChild(card);
                }
                groups.Add((key, section, head, grid, g.Title, list));
            }
            Refresh();
            Filter();
        }
        Build();
    }

    /// <summary>One variant's card: its name, its grade, the book and kind it isn't grouped by, the first words of its description.</summary>
    void DescribeVariant(LevelPlanView.VariantView v)
    {
        DescribedVariant = v.Label;
        string replaces = v.Replaces.Count > 0 ? UiLanguage.F("Replaces: {0}", string.Join(UiLanguage.T(", "), v.Replaces.Select(r => r.Name))) : "";
        string kind = v.SubLevel ? UiLanguage.F("Substitution level for class level {0}", v.Level) : KindName(v.Kind);
        string book = v.Source.Length > 0 ? BookName(v.Source) : "";
        string text = string.Join("\n\n", new[] { v.Desc, replaces, string.Join("  ·  ", new[] { kind, book }.Where(t => t.Length > 0)) }.Where(t => t.Length > 0));
        DescribeText?.Invoke(v.Name, text);
    }

    (SelectCard Card, Label Status) VariantCard(LevelPlanView.VariantView v, int groupedBy, LevelChoice ch, Func<LevelPlanView.VariantView, bool> taken, Action changed)
    {
        var card = SelectCard.Create(v.Name, null, null, 0, pad: 10);
        // Every card the same size (the grid's rows and columns stayed uneven when a description or status line came and went):
        // one fixed footprint, the text clipped to its lines.
        card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        card.SizeFlagsVertical = Control.SizeFlags.Fill;
        card.CustomMinimumSize = new Vector2(300, 132);
        card.ClipContents = true;
        card.TitleLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        card.TitleLabel.MaxLinesVisible = 2;
        card.TitleLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        card.TitleLabel.AddThemeFontSizeOverride("font_size", 15);
        card.TooltipText = v.Desc;
        var tags = new List<(string, Color)>();
        if (groupedBy != 0 && v.Source.Length > 0) tags.Add((BookName(v.Source), Palette.AccentBright));
        if (groupedBy != 2) tags.Add((KindName(v.Kind), Palette.TextSecondary));
        if (tags.Count > 0)
        {
            card.CornerTags(tags);
            // The tags sit over the card's top-left corner: leave a line for them above the name instead of drawing over it.
            var gap = new Control { CustomMinimumSize = new Vector2(0, 16), MouseFilter = Control.MouseFilterEnum.Ignore };
            card.Body.AddChild(gap);
            card.Body.MoveChild(gap, 0);
        }
        if (RestoreTag(v.RestoreRank) is { } tag) { card.Trailing.AddChild(tag); card.Trailing.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin; }   // level with the name
        string plain = NwnText.Strip(v.Desc).Replace('\n', ' ').Trim();
        if (plain.Length > 0)
        {
            var gist = Ui.Text(Tip.Trim(plain, 54), Ui.TextStyle.Caption, Palette.TextMuted, 12);
            gist.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            gist.MaxLinesVisible = 2;
            gist.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            gist.MouseFilter = Control.MouseFilterEnum.Ignore;
            card.Body.AddChild(gist);
        }
        var status = Ui.Text("", Ui.TextStyle.Small, Palette.TextSecondary, 12);
        status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        status.MaxLinesVisible = 3;
        status.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        status.MouseFilter = Control.MouseFilterEnum.Ignore;
        card.Body.AddChild(status);
        card.MouseEntered += () => DescribeVariant(v);   // the right pane carries the whole text
        card.Pressed += () =>
        {
            DescribeVariant(v);
            if (card.Disabled) return;
            if (v.SubLevel) ch.SubLevel = ch.SubLevel == v.Label ? "" : v.Label;
            else if (!ch.Variants.Remove(v.Label)) ch.Variants.Add(v.Label);
            changed();
        };
        return (card, status);
    }

    static readonly string[] Kinds = ["VARIANT", "ALT", "SUBLEVEL", "RACIAL"];
    static string KindName(string kind) => UiLanguage.T(kind switch
    {
        "VARIANT" => "Class variant", "ALT" => "Alternate class feature", "SUBLEVEL" => "Substitution level", "RACIAL" => "Racial substitution level", _ => "Other variant",
    });

    /// <summary>A source book's name from fork_variant's Source code (the 3R names in cn.tsv); an unknown code as it is.</summary>
    static string BookName(string code) => code.ToUpperInvariant() switch
    {
        "UA" => UiLanguage.T("Unearthed Arcana"), "PHB2" => UiLanguage.T("Player's Handbook II"), "CW" => UiLanguage.T("Complete Warrior"),
        "CC" => UiLanguage.T("Complete Champion"), "CM" => UiLanguage.T("Complete Mage"), "CPSI" or "CP" => UiLanguage.T("Complete Psionic"),
        "ROS" => UiLanguage.T("Races of Stone"), "ROTW" => UiLanguage.T("Races of the Wild"), "ROD" => UiLanguage.T("Races of Destiny"),
        "ROTD" => UiLanguage.T("Races of the Dragon"), "ROE" => UiLanguage.T("Races of Eberron"), "MOI" => UiLanguage.T("Magic of Incarnum"),
        "DRM" => UiLanguage.T("Dragon Magic"), "DOTU" or "DRU" => UiLanguage.T("Drow of the Underdark"), "CITY" => UiLanguage.T("Cityscape"),
        "DSCAPE" or "DUNGEONS" => UiLanguage.T("Dungeonscape"), "SAND" => UiLanguage.T("Sandstorm"), "STORM" => UiLanguage.T("Stormwrack"),
        "FROST" => UiLanguage.T("Frostburn"), "RPH" or "RLPH" or "RAVENLOFT" => UiLanguage.T("Ravenloft Player's Handbook"),
        _ => code,
    };

    /// <summary>The tab, grouping, search and folded groups stay as the player left them while the window is open.</summary>
    static int VariantsTab;   // 0 all, 1 fully played, 2 none
    static int VariantsGroupBy;
    static string VariantsSearch = "";
    /// <summary>The variant groups the player has opened (all start folded: the list is long).</summary>
    static readonly HashSet<string> VariantsOpen = new();

    /// <summary>Whether a variant's name, description, book or replaced features hold every word typed (any case).</summary>
    static bool Matches(LevelPlanView.VariantView v, string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        string hay = string.Join(' ', new[] { v.Name, NwnText.Strip(v.Desc), v.Label, v.Source, v.Source.Length > 0 ? BookName(v.Source) : "", KindName(v.Kind) }.Concat(v.Replaces.Select(r => r.Name)));
        return query.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => hay.Contains(w, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>A variant's grade, in the class page's gold frame: solid gold fully played, thin gold partly, grey marker only.</summary>
    static PanelContainer? RestoreTag(int rank)
    {
        if (rank > 2) return null;
        var colour = rank == 2 ? Palette.TextMuted : Palette.AccentBright;
        var p = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Stop,
            TooltipText = UiLanguage.T(rank switch
            {
                0 => "Every ability the book gives this variant is in the game.",
                1 => "Some of its abilities are in the game; the description lists what isn't yet.",
                _ => "Only its marker feat is given for now: the abilities themselves aren't in the game yet.",
            }),
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
        };
        p.AddThemeStyleboxOverride("panel", Styles.Box(colour with { A = rank == 0 ? 0.22f : 0.08f }, 4, colour with { A = rank == 0 ? 1f : 0.6f }, rank == 0 ? 2 : 1, 7, 1));
        var l = Ui.Text(UiLanguage.T(rank switch { 0 => "Fully played", 1 => "Partly played", _ => "Marker only" }), Ui.TextStyle.Caption, rank == 0 ? colour.Lightened(0.25f) : colour, 11);
        l.AddThemeFontOverride("font", Fonts.UiBold);
        l.HorizontalAlignment = HorizontalAlignment.Center;
        p.AddChild(l);
        return p;
    }

    static int LevelAdj(ChargenEntry e) => e.Raw.TryGetProperty("levelAdj", out var adj) ? adj.GetInt32() : 0;

    /// <summary>What a tabletop familiar gives its master, as the server read it from the module's table; null when nothing.</summary>
    static string? AssociateBenefit(ChargenEntry e)
    {
        if (!e.Raw.TryGetProperty("benefit", out var b) || b.ValueKind != System.Text.Json.JsonValueKind.Object) return null;
        int amount = b.GetProperty("amount").GetInt32();
        string kind = b.GetProperty("kind").GetString() ?? "";
        if (kind == "hp") return UiLanguage.F("Master gains {0} hit points", amount);
        string name = kind == "sv"
            ? b.GetProperty("param").GetInt32() switch { 1 => UiLanguage.T("Fortitude"), 2 => UiLanguage.T("Reflex"), _ => UiLanguage.T("Will") }
            : NwnText.Strip(b.GetProperty("name").GetString() ?? "");
        return name.Length == 0 ? null : $"{name} +{amount}";
    }

    /// <summary>
    /// A familiar or animal companion: the choices as cards on the left, a turnable 3D preview of the
    /// chosen creature (its level-1 blueprint) on the right, and its name.
    /// </summary>
    void AssociateRow(VBoxContainer box, string title, string source, Dictionary<int, ChargenEntry> table, int value, Action<int> set, string name, Action<string> setName)
    {
        box.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        box.AddChild(Ui.Section(title));
        var row = Ui.HBox(14);
        row.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        box.AddChild(row);

        var left = Ui.VBox(8);
        left.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(left);
        var nameRow = Ui.HBox(10);
        var nameLabel = Ui.Text("Name", Ui.TextStyle.Small);
        nameLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        nameRow.AddChild(nameLabel);
        var edit = new LineEdit { Text = name, PlaceholderText = "Optional", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MaxLength = 32 };
        edit.TextChanged += t => setName(t);
        nameRow.AddChild(edit);
        left.AddChild(nameRow);
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(0, 150) };
        left.AddChild(scroll);
        WizardFrame.KeepScroll(scroll, ScrollMemory, "associate:" + title);
        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        scroll.AddChild(Ui.Pad(grid, 0, 0, 10, 0));
        ((MarginContainer)grid.GetParent()).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        foreach (var e in table.Values.OrderBy(e => e.Name))
        {
            string? benefit = AssociateBenefit(e);
            var card = SelectCard.Create(e.Name, benefit, ChargenModel.Icon(Content, e.Icon), 28, pad: 10);
            card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            card.Selected = e.Id == value;
            if (ChargenModel.AssociateLook(e) == null) card.Trailing.AddChild(Chip.Create("No model", Palette.TextMuted, fontSize: 10));
            var entry = e;
            card.Pressed += () => { set(entry.Id); Changed?.Invoke(); };
            if (benefit != null || e.Description.Length > 0)
                card.Tooltip = () => Tip.Card(entry.Name, title,
                    e.Description.Length > 0 ? Tip.Trim(NwnText.Strip(entry.Description), 420)
                        : UiLanguage.T("What the master gains while this familiar is around."), width: 320);
            grid.AddChild(card);
        }

        // The preview.
        var right = Ui.VBox(8);
        right.CustomMinimumSize = new Vector2(250, 0);
        right.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        row.AddChild(right);
        var frame = new PanelContainer { CustomMinimumSize = new Vector2(250, 220), SizeFlagsVertical = Control.SizeFlags.ExpandFill, ClipContents = true };
        frame.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg0, Palette.Radius, Palette.AccentDim with { A = 0.6f }, 1, 0));
        right.AddChild(frame);
        var chosen = table.GetValueOrDefault(value);
        // 属性：服务器按主人这一级的蓝图算（同经典界面 CgFlow），回来前显示“读取中”。
        if (chosen != null && Request != null)
        {
            var (loaded, sheet) = AssociateSheet(source, chosen.Id, Math.Max(1, source == "fork_companion"
                ? (Plan()?.CompanionLevel ?? 1) - LevelAdj(chosen) : Plan()?.NewClassLevel ?? 1));
            if (!loaded || sheet != null) right.AddChild(AssociateStats(sheet));
        }
        var stage = PreviewStage.Create(Content);
        frame.AddChild(stage);
        if (ChargenModel.AssociateLook(chosen) is { } look)
        {
            stage.Preview.Show(look);
            stage.SetCaption(name.Trim().Length > 0 ? name.Trim() : chosen!.Name, name.Trim().Length > 0 ? chosen!.Name : title);
            edit.TextChanged += t => stage.SetCaption(t.Trim().Length > 0 ? t.Trim() : chosen!.Name, t.Trim().Length > 0 ? chosen!.Name : title);
        }
        else
        {
            var hint = Ui.Text(chosen == null ? UiLanguage.F("Choose your {0} to see it here.", UiLanguage.T(title)) : "This module has no model for it.", Ui.TextStyle.Secondary);
            hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            hint.HorizontalAlignment = HorizontalAlignment.Center;
            hint.CustomMinimumSize = new Vector2(200, 0);
            var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            center.AddChild(hint);
            stage.AddChild(center);
        }
    }

    /// <summary>
    /// The spellcasting class a prestige level adds a caster level to (tabletop "+1 level of an existing spellcasting class"):
    /// one card per class it could raise, highest caster level first as the server sends them; the server's pick is shown
    /// selected until the player chooses.
    /// </summary>
    void CastAdvanceRow(VBoxContainer box, string title, List<int> choices, int value, Action<int> set)
    {
        box.AddChild(Ui.Section(title));
        var hint = Ui.Text("This level adds a spellcasting level (spells per day, spells known, caster level) to one class you have.", Ui.TextStyle.Secondary);
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(hint);
        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        box.AddChild(grid);
        foreach (int k in choices)
        {
            var e = Model.Classes.GetValueOrDefault(k);
            var card = SelectCard.Create(Model.ClassName(k), null, ChargenModel.Icon(Content, e?.Icon ?? ""), 28, pad: 10);
            card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            card.Selected = k == value;
            int cls = k;
            card.Pressed += () => { set(cls); Changed?.Invoke(); };
            grid.AddChild(card);
        }
    }

    static readonly string[] AbilityLabels = ["Strength", "Dexterity", "Constitution", "Intelligence", "Wisdom", "Charisma"];

    /// <summary>伙伴/魔宠的六项属性、生命值、基础攻击加值和专长。</summary>
    static Control AssociateStats(System.Text.Json.JsonElement? sheet)
    {
        var v = Ui.VBox(4);
        if (sheet is not { } s)
        {
            v.AddChild(Ui.Text("Loading…", Ui.TextStyle.Secondary));
            return v;
        }
        int I(string n) => s.TryGetProperty(n, out var x) && x.ValueKind == System.Text.Json.JsonValueKind.Number ? x.GetInt32() : 0;
        string Signed(int n) => n >= 0 ? $"+{n}" : n.ToString();
        v.AddChild(Ui.Text("Abilities", Ui.TextStyle.Strong));
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 14);
        if (s.TryGetProperty("abilities", out var abs))
        {
            int i = 0;
            foreach (var a in abs.EnumerateArray())
            {
                if (i >= 6) break;
                var line = Ui.HBox(6);
                line.AddChild(Ui.Text(AbilityLabels[i++], Ui.TextStyle.Small));
                line.AddChild(Ui.Text($"{a.GetProperty("score").GetInt32()} ({Signed(a.GetProperty("mod").GetInt32())})", Ui.TextStyle.Number));
                grid.AddChild(line);
            }
        }
        v.AddChild(grid);
        var combat = Ui.HBox(14);
        var hp = Ui.HBox(6);
        hp.AddChild(Ui.Text("Hit points", Ui.TextStyle.Small));
        hp.AddChild(Ui.Text(I("maxHp").ToString(), Ui.TextStyle.Number));
        combat.AddChild(hp);
        var bab = Ui.HBox(6);
        bab.AddChild(Ui.Text("Base attack bonus", Ui.TextStyle.Small));
        bab.AddChild(Ui.Text(Signed(I("bab")), Ui.TextStyle.Number));
        combat.AddChild(bab);
        v.AddChild(combat);
        if (s.TryGetProperty("feats", out var fs) && fs.GetArrayLength() > 0)
        {
            v.AddChild(Ui.Text("Feats", Ui.TextStyle.Strong));
            var names = fs.EnumerateArray().Select(f => NwnText.Strip(f.GetProperty("name").GetString() ?? "")).Where(n => n.Length > 0);
            var feats = Ui.Text(string.Join("、", names), Ui.TextStyle.Small);
            feats.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            feats.CustomMinimumSize = new Vector2(240, 0);
            v.AddChild(feats);
        }
        return v;
    }

    OptionButton Picker(Dictionary<int, ChargenEntry> table, int value, Action<int> set, string? describeKind)
    {
        var o = new OptionButton { CustomMinimumSize = new Vector2(240, 38), FocusMode = Control.FocusModeEnum.None, FitToLongestItem = false, ClipText = true };
        o.AddItem("Choose…", -1);
        foreach (var e in table.Values.OrderBy(e => e.Name))
        {
            o.AddItem(e.Name, e.Id);
            if (ChargenModel.Icon(Content, e.Icon) is { } icon) o.SetItemIcon(o.ItemCount - 1, icon);
            if (e.Id == value) o.Select(o.ItemCount - 1);
        }
        o.AddThemeConstantOverride("icon_max_width", 24);
        o.ItemSelected += i =>
        {
            int id = o.GetItemId((int)i);
            if (describeKind != null && id >= 0) Describe?.Invoke(describeKind, id);
            set(id);
        };
        return o;
    }

    /// <summary>PRC8 祈唤／真名／暗影奥秘一组的标题：祈唤按等阶，真名按词典，奥秘按等级。</summary>
    static string PrcKnownGroup(string kind, int key) => kind switch
    {
        "invocation" => key switch
        {
            1 => UiLanguage.T("Least invocations"), 2 => UiLanguage.T("Lesser invocations"),
            3 => UiLanguage.T("Greater invocations"), 4 => UiLanguage.T("Dark invocations"), _ => UiLanguage.F("Grade {0}", key),
        },
        "utterance" => key switch
        {
            1 => UiLanguage.T("Lexicon of the Evolving Mind"), 2 => UiLanguage.T("Lexicon of the Crafted Tool"),
            3 => UiLanguage.T("Lexicon of the Perfected Map"), _ => UiLanguage.F("Lexicon {0}", key),
        },
        _ => UiLanguage.F("Level {0} mysteries", key),
    };

    static string PrcKnownNote(LevelPlanView.SpellPickView pick, LevelChoice ch) => pick.Kind switch
    {
        "invocation" => UiLanguage.T("Each new invocation may be of a grade you had when you gained it (a higher one can hold a lower one); Extra Invocation's are below your highest grade."),
        "utterance" => string.Join("  ·  ", pick.PerLevel.Where(k => k.Value > 0).Select(k => UiLanguage.F("{0}: {1} of {2}",
            PrcKnownGroup("utterance", k.Key), ch.Spells.GetValueOrDefault(k.Key)?.Count ?? 0, k.Value))),
        _ => UiLanguage.T("Mysteries of a level open once you know two of the level below (initiate from 7th, master from 13th shadowcaster level)."),
    };
}
