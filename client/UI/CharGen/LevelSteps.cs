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
public sealed class LevelSteps
{
    public required ChargenModel Model;
    public required ClientContent? Content;
    public required Func<LevelChoice> Choice;
    public required Func<LevelPlanView?> Plan;
    public Action? Changed;
    public Action<string, int>? Describe;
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

    /// <summary>
    /// 每步的滚动位置。选一个法术/专长会整步重绘，重绘后靠它把列表滚回原来的位置，
    /// 否则光标在表尾时点一下就被弹回第一排。
    /// </summary>
    public readonly Dictionary<string, int> ScrollMemory = [];

    /// <summary>专长搜索框的内容：重绘后要保留，否则选一个专长搜索词就没了。</summary>
    public string FeatFilter = "";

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
        b.AddThemeFontSizeOverride("font_size", 16);
        b.Pressed += pressed;
        return b;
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
            var name = Ui.Text(Model.SkillName(s.Id), Ui.TextStyle.Body, s.ClassSkill ? Palette.Text : Palette.TextSecondary, Palette.FontSmall + 1);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            name.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            name.ClipText = true;
            h.AddChild(name);
            if (info?.Str("ability") is { Length: > 0 } ab) h.AddChild(Chip.Create(ab.ToUpperInvariant(), Palette.TextSecondary, fontSize: 10));
            var minus = Round("−", added <= 0, () => { ch.Skills[id] = Math.Max(0, ch.SkillRanks(id) - 1); if (ch.Skills[id] == 0) ch.Skills.Remove(id); Changed?.Invoke(); }, "Remove a rank");
            h.AddChild(minus);
            var ranks = Ui.Text(added > 0 ? $"{s.Current}+{added}" : s.Current.ToString(), Ui.TextStyle.Number, added > 0 ? Palette.AccentBright : Palette.Text, Palette.FontLarge);
            ranks.CustomMinimumSize = new Vector2(48, 0);
            ranks.HorizontalAlignment = HorizontalAlignment.Center;
            ranks.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            h.AddChild(ranks);
            bool atMax = s.Current + added >= s.Max;
            var plus = Round("+", atMax || plan.SkillLeft < s.Cost, () => { ch.Skills[id] = ch.SkillRanks(id) + 1; Changed?.Invoke(); },
                atMax ? UiLanguage.F("At the maximum of {0} ranks", s.Max) : UiLanguage.F("Add a rank ({0} points)", s.Cost));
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
        int slots = plan.GeneralSlots + plan.BonusSlots;
        string note = UiLanguage.F("{0} general", plan.GeneralSlots) + (plan.BonusSlots > 0 ? UiLanguage.F("  ·  {0} {1} bonus", plan.BonusSlots, Model.ClassName(plan.Class)) : "");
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

        var options = plan.GeneralChoices.Union(plan.BonusChoices).Where(f => !ch.Feats.Contains(f)).OrderBy(Model.FeatName).ToList();
        var shown = new List<int>();
        void FillAvailable()
        {
            available.Clear();
            shown.Clear();
            string q = filter.Text.Trim();
            foreach (var f in options)
            {
                var name = Model.FeatName(f);
                if (q.Length > 0 && !name.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
                bool bonusOnly = !plan.GeneralChoices.Contains(f);
                int i = available.AddItem(name + (bonusOnly ? UiLanguage.T("  · bonus") : ""), ChargenModel.Icon(Content, Model.Feats.GetValueOrDefault(f)?.Icon ?? ""));
                if (bonusOnly) available.SetItemCustomFgColor(i, Palette.Accent);
                available.SetItemTooltip(i, bonusOnly ? UiLanguage.F("{0}: only as a {1} bonus feat", name, Model.ClassName(plan.Class)) : UiLanguage.F("{0}: double-click to take it", name));
                shown.Add(f);
            }
        }
        FillAvailable();
        filter.TextChanged += _ => { FeatFilter = filter.Text; FillAvailable(); };
        foreach (var f in ch.Feats)
        {
            int i = chosen.AddItem(Model.FeatName(f), ChargenModel.Icon(Content, Model.Feats.GetValueOrDefault(f)?.Icon ?? ""));
            chosen.SetItemTooltip(i, "Double-click to remove");
        }
        void Add()
        {
            var sel = available.GetSelectedItems();
            if (sel.Length == 0 || ch.Feats.Count >= slots) return;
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
        chosen.ItemSelected += i => Describe?.Invoke("feat", ch.Feats[(int)i]);
        chosen.ItemActivated += _ => Remove();
        var add = Ui.Button("Add", Add, "", null);
        add.CustomMinimumSize = new Vector2(96, 34);
        add.TooltipText = "Take the selected feat";
        add.Disabled = ch.Feats.Count >= slots;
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
        if (pick == null) { box.AddChild(Ui.Text("No new spells at this level.", Ui.TextStyle.Secondary)); return box; }
        int picked = ch.Spells.Values.Sum(l => l.Count);
        int needed = pick.AnyLevel > 0 ? pick.AnyLevel : pick.PerLevel.Values.Sum();
        string note = plan.ManeuverSlots + plan.StanceSlots > 0
            ? UiLanguage.F("{0} maneuvers + {1} stances: up to level {2} (set by the initiator level; same-discipline prerequisites must be met).", plan.ManeuverSlots, plan.StanceSlots, pick.MaxLevel)
            : pick.AnyLevel > 0
            ? UiLanguage.F("Add spells of level {0} to your spellbook.", pick.MaxLevel <= 0 ? "0" : string.Format("0–{0}", pick.MaxLevel))
            : string.Join("  ·  ", pick.PerLevel.Where(k => k.Value > 0).Select(k => UiLanguage.F("{0}: {1} of {2}", k.Key == 0 ? UiLanguage.T("Cantrips") : UiLanguage.F("Level {0}", k.Key), ch.Spells.GetValueOrDefault(k.Key)?.Count ?? 0, k.Value)));
        box.AddChild(Budget(plan.ManeuverSlots + plan.StanceSlots > 0 ? "Maneuvers to learn" : "Spells to learn", needed - picked, needed, note, !plan.ErrorsFor("spells").Any()));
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
            content.AddChild(Ui.Section(lvl == 0 ? "Cantrips" : UiLanguage.F("Level {0}", lvl)));
            var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            grid.AddThemeConstantOverride("h_separation", 8);
            grid.AddThemeConstantOverride("v_separation", 8);
            content.AddChild(grid);
            foreach (var sp in options.OrderBy(Model.SpellName))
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
                if (!card.Disabled) card.Pressed += () => { Describe?.Invoke("spell", spell); Toggle((level, spell)); };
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

    // ------------------------------------------------------------------ class options

    public Control Options()
    {
        var box = Ui.VBox(12);
        var plan = Plan();
        if (plan == null) return box;
        var ch = Choice();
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
            box.AddChild(PnpFamiliarToggle(ch));
            var familiarTable = ch.PnpFamiliars && Model.PnpFamiliars.Count > 0 ? Model.PnpFamiliars : Model.Familiars;
            string familiarSource = ch.PnpFamiliars && Model.PnpFamiliars.Count > 0 ? "prc_familiar" : "hen_familiar";
            AssociateRow(box, "Familiar", familiarSource, familiarTable, ch.Familiar, v => ch.Familiar = v, ch.FamiliarName, n => ch.FamiliarName = n);
        }
        if (plan.PickCompanion) AssociateRow(box, "Animal companion", "hen_companion", Model.Companions, ch.Companion, v => ch.Companion = v, ch.CompanionName, n => ch.CompanionName = n);
        if (!plan.HasOptions) box.AddChild(Ui.Text("No class options at this level.", Ui.TextStyle.Secondary));
        return box;
    }

    /// <summary>PnP 魔宠开关：打开用 PRC 的 prc_familiar，关闭用 NWN 的 hen_familiar。</summary>
    CheckButton PnpFamiliarToggle(LevelChoice ch)
    {
        bool has = Model.PnpFamiliars.Count > 0;
        var cb = new CheckButton
        {
            Text = UiLanguage.T("PnP familiars (3.5)"),
            ButtonPressed = has && ch.PnpFamiliars,
            Disabled = !has,
            TooltipText = has
                ? UiLanguage.T("On: bat, cat, hawk, owl, rat, raven, snake, weasel (PRC's prc_familiar).\nOff: the classic NWN familiars such as pixie, imp, fire or ice bat.")
                : UiLanguage.T("This module has no prc_familiar table; only the classic NWN familiars are available."),
        };
        cb.Toggled += on =>
        {
            ch.PnpFamiliars = on;
            var table = on && Model.PnpFamiliars.Count > 0 ? Model.PnpFamiliars : Model.Familiars;
            if (!table.ContainsKey(ch.Familiar))
                ch.Familiar = table.Keys.OrderBy(k => k).Cast<int?>().FirstOrDefault() ?? -1;
            Changed?.Invoke();
        };
        return cb;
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
            var card = SelectCard.Create(e.Name, null, ChargenModel.Icon(Content, e.Icon), 28, pad: 10);
            card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            card.Selected = e.Id == value;
            if (ChargenModel.AssociateLook(e) == null) card.Trailing.AddChild(Chip.Create("No model", Palette.TextMuted, fontSize: 10));
            var entry = e;
            card.Pressed += () => { set(entry.Id); Changed?.Invoke(); };
            if (e.Description.Length > 0) card.Tooltip = () => Tip.Card(entry.Name, title, Tip.Trim(NwnText.Strip(entry.Description), 420), width: 320);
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
            var (loaded, sheet) = AssociateSheet(source, chosen.Id, Math.Max(1, Plan()?.NewClassLevel ?? 1));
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
}
