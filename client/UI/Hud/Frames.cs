using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using Godot;
using System.Text.Json;

namespace OpenWinter.Client.UI.HudParts;

/// <summary>
/// Top-left: the player's portrait, name, level, hit points and experience, with the active
/// effect icons beneath. The level badge glows when a level-up is waiting; clicking it opens the level-up.
/// </summary>
public partial class PlayerFrame : PanelContainer
{
    public ClientSession Session = null!;
    public HudState State = null!;
    public Action? OpenCharacter, OpenLevelUp;
    public Func<uint, bool>? TargetPortrait;
    /// <summary>Effect icons go here (PlayerFx fills it).</summary>
    public HFlowContainer Effects = null!;

    TextureRect _portrait = null!;
    Label _name = null!, _level = null!;
    PanelContainer _badge = null!;
    Bar _hp = null!, _xp = null!;
    string _shownPortrait = "\0";
    double _pulse;
    StyleBoxFlat? _glow;

    public override void _Ready()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        // DragonUI HD 玩家框：BACKGROUND 打底 → 血条/经验填进两个框 → BORDER 压在最上层
        AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        MouseFilter = MouseFilterEnum.Stop;
        const int topPad = 24;                     // 顶部留给名字/等级
        const float k = 0.82f;                     // 整体缩放（1 = 原生大小）
        var holder = new Control { CustomMinimumSize = new Vector2(384 * k, 176 * k) };
        AddChild(holder);
        var root = new Control { Size = new Vector2(384, 176), Scale = new Vector2(k, k), PivotOffset = Vector2.Zero };
        holder.AddChild(root);

        var artPos = new Vector2(-8, topPad - 4);

        var bgArt = new PlayerFrameArt { Tex = Icons.Get("playerbg", 1024), Offset = artPos };
        root.AddChild(bgArt);
        bgArt.SetAnchorsPreset(LayoutPreset.FullRect);

        _portrait = Portraits.View(new Vector2(112, 112), 56);
        _portrait.Position = new Vector2(10, topPad + 10);
        _portrait.MouseFilter = MouseFilterEnum.Pass;
        _portrait.TooltipText = "Character (C)";
        _portrait.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }
            && TargetPortrait?.Invoke(Session.ControlledId) != true) OpenCharacter?.Invoke();
        };
        root.AddChild(_portrait);

        // 上格：血量（DragonUI 绿色材质，按进度采样）
        // 上格内沿：贴图 y 52..91 → 根坐标 y 72..111
        _hp = new Bar { CustomMinimumSize = new Vector2(248, 39), FontSize = 14, FillTexture = Icons.Get("barhealth", 256) };
        _hp.Position = new Vector2(128, topPad + 48);
        _hp.Size = new Vector2(248, 39);
        root.AddChild(_hp);

        // 下格：经验
        _xp = new Bar
        {
            CustomMinimumSize = new Vector2(248, 19), ShowText = false, Radius = 1,
            Fill = Palette.Xp.Darkened(0.1f), FillTop = Palette.Xp.Lightened(0.25f), Trail = Palette.Xp,
            Track = new Color(0, 0, 0, 0.35f),
        };
        // 下格内沿：贴图 y 94..113 → 根坐标 y 114..133
        _xp.Position = new Vector2(128, topPad + 90);
        _xp.Size = new Vector2(248, 19);
        _xp.MouseFilter = MouseFilterEnum.Pass;
        root.AddChild(_xp);

        // 边框压在最上层（框内的分割线要盖住血条）
        var borderArt = new PlayerFrameArt { Tex = Icons.Get("playerborder_hd", 1024), Offset = artPos };
        root.AddChild(borderArt);
        borderArt.SetAnchorsPreset(LayoutPreset.FullRect);

        _name = Ui.Text("", Ui.TextStyle.Title, Palette.Text, 17);
        // 名字放进框内、绿条正上方
        _name.Position = new Vector2(129, 46);
        _name.Size = new Vector2(180, 20);
        _name.ClipText = true;
        _name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        root.AddChild(_name);

        _badge = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, TooltipText = "Level" };
        var badgeBox = new StyleBoxEmpty();
        badgeBox.ContentMarginLeft = 2; badgeBox.ContentMarginRight = 2;
        badgeBox.ContentMarginTop = 0; badgeBox.ContentMarginBottom = 0;
        _badge.AddThemeStyleboxOverride("panel", badgeBox);
        _level = Ui.Text("", Ui.TextStyle.Caption, Palette.AccentBright, 12);
        _level.AddThemeFontOverride("font", Fonts.UiBold);
        _badge.AddChild(_level);
        // 等级和名字同一行，只显示数字，放在框内右侧
        _badge.Position = new Vector2(330, 49);
        _badge.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && State.CanLevelUp) OpenLevelUp?.Invoke(); };
        root.AddChild(_badge);

        // 效果图标放在框下面，一行放不下就换行；框跟着长高，下面的队友框让位
        Effects = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(366, 0) };
        PlayerFx.WrapSpacing(Effects, 4);
        Effects.Position = new Vector2(10, topPad + 132);
        Effects.Size = new Vector2(366, 26);
        Effects.MinimumSizeChanged += () => holder.CustomMinimumSize = new Vector2(384 * k, (176 + Math.Max(0, Effects.GetCombinedMinimumSize().Y - 26)) * k);
        root.AddChild(Effects);

        State.Changed += Refresh;
        Refresh();
    }

    void Refresh()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        var self = State.Self;
        Visible = self != null;
        if (self == null) return;
        // Party control (fork): the frame shows the companion she drives; ⇄ says so.
        _name.Text = (State.Owner != 0 ? "⇄ " : "") + self.Name;
        _portrait.TooltipText = State.Owner != 0 ? UiLanguage.T("You are controlling a companion: double-click your character's portrait to go back") : "Character (C)";
        _level.Text = State.CanLevelUp ? $"{State.Level} ▲" : $"{State.Level}";
        _badge.TooltipText = State.CanLevelUp ? "A new level is waiting: click to level up" : $"Level {State.Level}";
        _hp.Set(Math.Max(0, self.Hp), self.MaxHp, self.TempHp);
        _hp.TextOverride = self.TempHp > 0 ? $"{self.Hp} (+{self.TempHp}) / {self.MaxHp}" : $"{self.Hp} / {self.MaxHp}";
        int span = Math.Max(1, State.XpNext - State.XpLevel);
        _xp.Set(Math.Clamp(State.Xp - State.XpLevel, 0, span), span);
        _xp.TooltipText = $"Experience {State.Xp:N0} / {State.XpNext:N0}";
        string key = self.Portrait + (self.Dead ? "!" : "");
        if (key != _shownPortrait)
        {
            _shownPortrait = key;
            Portraits.Show(_portrait, Session.Content, self.Portrait, self.Dead);
        }
    }

    public override void _Process(double delta)
    {
        using var hudSurface = Palette.On(Surface.Hud);
        if (!State.CanLevelUp)
        {
            if (_glow != null) { _glow = null; _badge.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.45f), 10, Palette.AccentDim, 1, 8, 1)); }
            return;
        }
        _pulse += delta * 3;
        float a = 0.65f + 0.35f * MathF.Sin((float)_pulse);
        _glow ??= Styles.Box(Palette.Accent, 10, Palette.AccentBright, 1, 8, 1);
        _glow.BgColor = Palette.Accent with { A = 0.25f + 0.2f * a };
        if (_badge.GetThemeStylebox("panel") != _glow) _badge.AddThemeStyleboxOverride("panel", _glow);
    }
}

/// <summary>Party members and associates under the player frame: portrait, name and health; click selects.</summary>
public partial class PartyFrames : VBoxContainer
{
    public ClientSession Session = null!;
    public HudState State = null!;
    public Func<uint, bool>? TargetPortrait;
    /// <summary>Right-click on a member: its radial menu (an associate's commands, docs/ASSOCIATE_COMMANDS.md).</summary>
    public Action<uint, Vector2>? OpenRadial;
    string _layout = "";
    readonly Dictionary<uint, (Bar Hp, TextureRect Portrait, Label Name, PanelContainer Row, HBoxContainer Icons, Button Call)> _rows = new();
    /// <summary>每个队友身上的效果（来自 "active-effects" 通知的 party 段），按生物 id。</summary>
    readonly Dictionary<uint, List<(int Spell, int Icon, double Remaining)>> _buffList = new();
    readonly Dictionary<uint, string> _buffSig = new();
    /// <summary>每个队友图标下的倒计时标签（以及服务端给出剩余秒数那一刻的时间戳）。</summary>
    readonly Dictionary<uint, List<(Label Label, double Left)>> _buffTime = new();
    double _buffStamp;

    public override void _Ready()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        AddThemeConstantOverride("separation", 6);
        MouseFilter = MouseFilterEnum.Ignore;
        State.Changed += Refresh;
        Session.NotifyReceived += OnNotify;
        TreeExiting += () => { State.Changed -= Refresh; Session.NotifyReceived -= OnNotify; };
    }

    void OnNotify(Net.NotifyMessage m)
    {
        if (m.Kind != "active-effects") return;
        _buffList.Clear();
        using var doc = JsonDocument.Parse(m.Json);
        if (doc.RootElement.TryGetProperty("party", out var party) && party.ValueKind == JsonValueKind.Array)
        {
            foreach (var p in party.EnumerateArray())
            {
                if (!p.TryGetProperty("id", out var idEl) || !idEl.TryGetUInt32(out uint id)) continue;
                if (!p.TryGetProperty("effects", out var effs) || effs.ValueKind != JsonValueKind.Array) continue;
                var list = new List<(int, int, double)>();
                foreach (var e in effs.EnumerateArray())
                {
                    int spell = e.TryGetProperty("spell", out var sp) ? sp.GetInt32() : -1;
                    int icon = e.TryGetProperty("icon", out var ic) ? ic.GetInt32() : -1;
                    double left = e.TryGetProperty("remaining", out var rm) ? rm.GetDouble() : -1;
                    list.Add((spell, icon, left));
                }
                if (list.Count > 0) _buffList[id] = list;
            }
        }
        ApplyBuffs();
    }

    /// <summary>把每个队友的效果图标重画一遍（同法术合并，最多 5 个，多的显示 +N）。</summary>
    void ApplyBuffs()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        foreach (var (id, row) in _rows)
        {
            var list = _buffList.GetValueOrDefault(id) ?? new();
            var merged = list.GroupBy(b => b.Spell).Select(g => (
                Spell: g.Key,
                Icon: g.First().Icon,
                Remaining: g.Any(b => b.Remaining < 0) ? -1 : g.Max(b => b.Remaining))).ToList();
            string sig = string.Join(",", merged.Select(m => m.Spell + ":" + m.Icon + (m.Remaining < 0 ? ":perm" : "")));
            if (_buffSig.GetValueOrDefault(id) == sig)
            {
                // 图标集没变：只把服务端给的剩余秒数更新进已有倒计时（本地平滑用它），不重建控件。
                // 以前这里直接 continue 却仍重置 _buffStamp，Left 停在第一次读到的秒数，倒计时被每秒拉回。
                if (_buffTime.TryGetValue(id, out var timers0))
                {
                    int i = 0;
                    foreach (var m in merged.Take(8))
                    {
                        if (m.Remaining < 0) continue;
                        if (i >= timers0.Count) break;
                        var (label, _) = timers0[i];
                        if (IsInstanceValid(label)) label.Text = Seconds(m.Remaining);
                        timers0[i] = (label, m.Remaining);
                        i++;
                    }
                }
                continue;
            }
            _buffSig[id] = sig;

            foreach (var c in row.Icons.GetChildren()) { row.Icons.RemoveChild(c); c.QueueFree(); }
            _buffTime.Remove(id);
            var timers = new List<(Label Label, double Left)>();
            foreach (var m in merged.Take(8))
            {
                var tex = EffectIcon(m.Spell, m.Icon);
                // 一列：图标 + 剩余秒数；tooltip 挂在列上（图标本身 MouseFilter=Ignore 就没法弹提示）
                var cell = new VBoxContainer { MouseFilter = MouseFilterEnum.Pass };
                cell.AddThemeConstantOverride("separation", 0);
                var img = new TextureRect
                {
                    Texture = tex, CustomMinimumSize = new Vector2(15, 15),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                cell.AddChild(img);
                string name = EffectName(m.Spell, m.Icon);
                var time = Ui.Text(m.Remaining < 0 ? "" : Seconds(m.Remaining), Ui.TextStyle.Caption, Palette.TextSecondary, 9);
                time.HorizontalAlignment = HorizontalAlignment.Center;
                time.MouseFilter = MouseFilterEnum.Ignore;
                cell.AddChild(time);
                cell.TooltipText = name + (m.Remaining < 0 ? UiLanguage.T(" (permanent)") : "");
                row.Icons.AddChild(cell);
                if (m.Remaining >= 0) timers.Add((time, m.Remaining));
            }
            if (timers.Count > 0) _buffTime[id] = timers;
            if (merged.Count > 8)
                row.Icons.AddChild(Ui.Text($"+{merged.Count - 8}", Ui.TextStyle.Caption, Palette.TextSecondary, 11));
        }
        _buffStamp = Time.GetTicksMsec() / 1000.0;
    }

    /// <summary>剩余秒数到文字：不到一分钟按秒，往上按分、按小时。</summary>
    static string Seconds(double s) => s < 60 ? $"{Math.Ceiling(s):0}s" : s < 3600 ? $"{s / 60:0}m" : $"{s / 3600:0.0}h";

    /// <summary>每秒把倒计时刷一遍（服务端每秒给一次新值，这里做本地平滑）。</summary>
    public override void _Process(double delta)
    {
        using var hudSurface = Palette.On(Surface.Hud);
        if (_buffTime.Count == 0) return;
        double elapsed = Time.GetTicksMsec() / 1000.0 - _buffStamp;
        foreach (var (id, timers) in _buffTime)
        {
            if (!_rows.ContainsKey(id)) continue;
            foreach (var (label, left) in timers)
                if (IsInstanceValid(label)) label.Text = Seconds(Math.Max(0, left - elapsed));
        }
    }

    Texture2D? EffectIcon(int spell, int icon)
    {
        var content = Session.Content;
        if (content == null) return null;
        var spells = content.Resources.TwoDA("spells");
        var icons = content.Resources.TwoDA("effecticons");
        string resref = spells.Get(spell, "IconResRef").ToLowerInvariant();
        if (resref is "****" or "") resref = icons.Get(icon, "Icon").ToLowerInvariant();
        return resref.Length == 0 ? null : content.Textures.Get(resref)?.Texture;
    }

    string EffectName(int spell, int icon)
    {
        var content = Session.Content;
        if (content == null) return "";
        var spells = content.Resources.TwoDA("spells");
        int strref = spells.GetInt(spell, "Name", -1);
        if (strref < 0)
        {
            var icons = content.Resources.TwoDA("effecticons");
            strref = icons.GetInt(icon, "StrRef", -1);
            if (strref < 0) return icons.Get(icon, "Label");
        }
        return NwnText.Strip(content.Resources.TlkString(unchecked((uint)strref)));
    }

    void Refresh()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        var layout = string.Join(",", State.Party.Select(p => p.Id));
        if (layout != _layout)
        {
            _layout = layout;
            foreach (var c in GetChildren()) c.QueueFree();
            _rows.Clear();
            _buffSig.Clear();
            foreach (var p in State.Party) _rows[p.Id] = Build(p);
            ApplyBuffs();
        }
        foreach (var p in State.Party)
        {
            if (!_rows.TryGetValue(p.Id, out var r)) continue;
            r.Hp.Set(Math.Max(0, p.Hp), p.MaxHp);
            // Party control (fork): ◆ marks her own character while she drives a companion.
            bool own = p.Id == State.Owner;
            r.Name.Text = (own ? "◆ " : "") + (p.Id == State.Leader ? "★ " : "") + p.Name;
            r.Row.AddThemeStyleboxOverride("panel", Styles.Hud(6, 8) is var s && State.Selected == p.Id ? WithBorder(s) : own ? WithBorder(s, OwnBorder) : s);
            string kind = UiLanguage.T(p.Associate switch { 1 => "Henchman", 2 => "Animal companion", 3 => "Familiar", 4 => "Summoned", 5 => "Dominated", _ => p.Pc ? "Party member" : "" });
            string hint = State.ControlHint(p.Id);
            r.Row.TooltipText = kind.Length > 0 && hint.Length > 0 ? kind + "\n" + hint : kind + hint;
            Portraits.Show(r.Portrait, Session.Content, p.Portrait, p.Dead);
            r.Call.Visible = State.NameCall.Contains(p.Id);
        }
    }

    /// <summary>Party control (fork): the border on her own character's row while she drives a companion.</summary>
    static readonly Color OwnBorder = new(0.35f, 0.85f, 0.4f);
    static StyleBoxFlat WithBorder(StyleBoxFlat s, Color? color = null) { s.BorderColor = color ?? Palette.Accent; return s; }

    (Bar, TextureRect, Label, PanelContainer, HBoxContainer, Button) Build(Vitals p)
    {
        // 卡片宽度回到原来的 214：效果图标挪到框**外面**了
        var row = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, CustomMinimumSize = new Vector2(214, 0) };
        Ui.Glass(row, Styles.Hud(6, 8));
        uint id = p.Id;
        row.GuiInput += e =>
        {
            // Party control (fork): double-click takes this companion over, or goes back on her own character.
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left, DoubleClick: true } && State.TakeControl(id))
                row.AcceptEvent();
            else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }
                && TargetPortrait?.Invoke(id) != true) State.Select(id);
            else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } right)
            {
                OpenRadial?.Invoke(id, right.GlobalPosition);
                row.AcceptEvent();
            }
        };
        var h = Ui.HBox(8);
        row.AddChild(h);
        var portrait = Portraits.View(new Vector2(30, 38), 5);
        h.AddChild(portrait);
        var col = Ui.VBox(4);
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        col.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        h.AddChild(col);
        var name = Ui.Text(p.Name, Ui.TextStyle.Small, Palette.Text, 13);
        name.ClipText = true;
        col.AddChild(name);
        var bar = new Bar { CustomMinimumSize = new Vector2(0, 7), ShowText = false, Radius = 3 };
        col.AddChild(bar);
        // A16: Say My Name and I Am There - call this 20th-level truenamer to your side; it chooses whether to come
        var call = Ui.Ghost(UiLanguage.T("Call"), () => Session.Request("truename-call", new { target = id }));
        call.Name = "TruenameCall";
        call.Visible = false;
        call.TooltipText = UiLanguage.T("Speak this truenamer's truename: they may come to your side (Say My Name and I Am There).");
        call.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        h.AddChild(call);

        // 效果图标挂在卡片**框外**右侧，从左到右排（框内只留头像/名字/血条）
        var outer = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        outer.AddThemeConstantOverride("separation", 6);
        outer.AddChild(row);
        var icons = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        icons.AddThemeConstantOverride("separation", 2);
        icons.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        outer.AddChild(icons);
        AddChild(outer);
        return (bar, portrait, name, row, icons, call);
    }
}

/// <summary>Top centre: the selected creature or object — name in its attitude colour, level and health.</summary>
public partial class TargetFrame : PanelContainer
{
    public ClientSession Session = null!;
    public HudState State = null!;
    TextureRect _portrait = null!;
    Label _name = null!, _sub = null!;
    Bar _hp = null!;
    string _shownPortrait = "\0";

    public override void _Ready()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        Ui.Glass(this, Styles.Hud(8, Palette.Radius));
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(340, 0);
        var row = Ui.HBox(10);
        AddChild(row);
        _portrait = Portraits.View(new Vector2(40, 40), 20);
        row.AddChild(_portrait);
        var col = Ui.VBox(4);
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(col);
        var top = Ui.HBox(8);
        col.AddChild(top);
        _name = Ui.Text("", Ui.TextStyle.Title, Palette.Text, 16);
        _name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _name.ClipText = true;
        top.AddChild(_name);
        _sub = Ui.Text("", Ui.TextStyle.Caption);
        top.AddChild(_sub);
        _hp = new Bar { CustomMinimumSize = new Vector2(0, 12), FontSize = 10 };
        col.AddChild(_hp);
        State.Changed += Refresh;
        Refresh();
    }

    static readonly string[] HealthWords = ["Dead", "Near death", "Badly wounded", "Wounded", "Slightly wounded", "Healthy"];
    /// <summary>没有生命值/不可破坏的物体（等级 0 且满血）显示这个，而不是"完好"。</summary>
    const string IndestructibleWord = "Indestructible";

    void Refresh()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        var t = State.Target;
        Visible = t != null;
        if (t == null) return;
        var color = t.Attitude switch { "hostile" => Palette.Hostile, "friendly" => Palette.Friendly, "neutral" => Palette.Neutral, _ => Palette.Text };
        _name.Text = t.Name;
        _name.AddThemeColorOverride("font_color", color);
        _sub.Text = t.Level > 0 ? UiLanguage.F("LEVEL {0}", t.Level) : "";
        _hp.Fill = t.Attitude == "friendly" ? Palette.Success.Darkened(0.25f) : t.Attitude == "neutral" ? Palette.Warning.Darkened(0.3f) : Palette.Health;
        _hp.FillTop = _hp.Fill.Lightened(0.35f);
        if (t.Hp >= 0) { _hp.Set(t.Hp, t.MaxHp); _hp.TextOverride = null; }
        else
        {
            _hp.Set(t.Health * 100, 100);
            int word = t.Dead ? 0 : t.Health >= 1 ? 5 : t.Health >= 0.75f ? 4 : t.Health >= 0.5f ? 3 : t.Health >= 0.25f ? 2 : 1;
            _hp.TextOverride = UiLanguage.T(word == 5 && t.Level <= 0 ? IndestructibleWord : HealthWords[word]);
        }
        bool hasPortrait = t.Portrait.Length > 0;
        _portrait.Visible = hasPortrait;
        if (hasPortrait && t.Portrait + t.Dead != _shownPortrait)
        {
            _shownPortrait = t.Portrait + t.Dead;
            Portraits.Show(_portrait, Session.Content, t.Portrait, t.Dead);
        }
    }
}

/// <summary>把玩家框底图按 1:1 像素画出来（不经 TextureRect 的拉伸规则）。</summary>
public partial class PlayerFrameArt : Godot.Control
{
    public Texture2D? Tex;
    public Vector2 Offset;
    public override void _Ready() { MouseFilter = MouseFilterEnum.Ignore; }
    public override void _Draw()
    {
        if (Tex != null) DrawTextureRect(Tex, new Rect2(Offset, Tex.GetSize()), false);
    }
}
