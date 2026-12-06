using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Client.Views;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI.DM;

/// <summary>
/// 城主統一工具台：左側分類、右側面板，把 <c>dm-*</c> 請求與 <see cref="DmUi"/> 原本分散在各窗口的
/// 動作集中到一處，城主不必記住每個窗口的快捷鍵。只在 IsDM 為真時由 DmUi 開啟（工具列的「工具台」
/// 或 Ctrl+D 綁定 dm_board）。
///
/// 面板只送出服務端真的有的東西：動作字串與參數都照 <c>DMRequests.cs</c> 的 <c>dm-action</c>
/// 分派（heal、kill、invulnerable、immortal、ai、rest、limbo、lock、destroy、goto、summon、
/// jump-point、jump-all、give-xp、give-level、give-gold、give-item、take-item、vfx、possess、
/// unpossess、appear、disappear、mute、unmute、boot、set-time、set-weather、from-limbo）與
/// <c>dm-spawn</c>／<c>dm-palette</c>／<c>dm-examine</c>／<c>dm-limbo</c>／<c>dm-players</c>。
/// 服務端沒有的能力不硬造請求，在各分類裡以「服務端未提供」列出來。
///
/// 單一目標（生物／物品／區域／檢視都用它）：先「取游標物件」把當下指標指到的物件釘住，
/// 之後滑鼠移到面板上按鈕也不會弄丟目標。
/// </summary>
public partial class DmBoard : UiTheme.Window
{
    public ClientSession Session = null!;
    public Interaction Interaction = null!;
    public DmCreatorWindow Creator = null!;
    public DmExamineWindow Examine = null!;
    /// <summary>共用的單行輸入框（數量、等級、踢出理由、效果列號）。</summary>
    public DmPrompt Prompt = null!;
    /// <summary>玩家／Limbo 名單的共用快取（分頁就地渲染、判斷目標是不是玩家都讀它）。</summary>
    public DmLists Lists = null!;

    /// <summary>分類（左側）。Key 只用於內部切換，Title 是介面文字。</summary>
    static readonly (string Key, string Title, string Tip)[] Tabs =
    [
        ("creature", "生物", "治療、殺死、無敵、不死、AI、休息、經驗、等級、金幣、附身、禁言、踢出"),
        ("item", "物品", "藍圖給物、在落點建立物件、取走物品（經檢視視窗）"),
        ("area", "區域", "跳躍到游標落點、全體玩家、上鎖、Limbo"),
        ("time", "時間天氣", "設定時分與本區域天候"),
        ("players", "玩家", "連線玩家：前往、召喚、禁言、踢出"),
        ("homes", "家園", "目前載入的家：主人、在內人數、家具件數、存檔／清空／重置"),
        ("inspect", "檢視", "完整檢視目標：屬性、旗標、本地變數、背包"),
    ];

    PanelContainer _tabPanel = null!, _targetCard = null!;
    ColorRect _targetBadge = null!;
    Label _targetKindLabel = null!;
    VBoxContainer _page = null!;
    Label _targetLabel = null!;
    readonly Dictionary<string, Button> _tabButtons = new();
    string _tab = "creature";
    uint _target;
    ObjectKind _kind = ObjectKind.Creature;
    VBoxContainer? _players, _limbo, _homes;
    Button? _jumpMe, _jumpAll, _vfxGround, _placeHere, _sendTarget, _copyTarget;
    Label? _groundLabel;
    int _hourOfDay = 12, _minuteOfHour;
    /// <summary>物品分頁的藍圖預覽：整個工具台只建一個，換分頁只是搬進搬出，不重建模型。</summary>
    DmBlueprintPreview? _preview;
    (string Kind, string ResRef, string Name)? _shownBlueprint;
    static readonly StyleBoxFlat FocusRing = MakeFocusRing();

    static Color TabColor(string key) => key switch
    {
        "creature" => Palette.Success, "item" => Palette.Warning, "area" => Palette.Info,
        "time" => Palette.Mana, "players" => Palette.ChatTell, _ => Palette.Xp,
    };

    static void StyleTab(Button b, Color tone)
    {
        b.CustomMinimumSize = new Vector2(0, 42);
        b.AddThemeStyleboxOverride("normal", Card(Colors.Transparent, Colors.Transparent, 5, 0));
        b.AddThemeStyleboxOverride("hover", Card(Palette.Bg3, tone.Darkened(0.4f), 5, 0));
        b.AddThemeStyleboxOverride("pressed", Card(tone.Darkened(0.6f), tone, 5, 0));
        b.AddThemeStyleboxOverride("hover_pressed", Card(tone.Darkened(0.6f), tone, 5, 0));
        b.AddThemeStyleboxOverride("focus", Card(Colors.Transparent, Palette.AccentBright, 5, 2));
        b.AddThemeColorOverride("font_color", Palette.TextSecondary);
        b.AddThemeColorOverride("font_pressed_color", Colors.White);
        b.AddThemeColorOverride("font_hover_pressed_color", Colors.White);
        b.AddThemeColorOverride("font_hover_color", Palette.Text);
        b.AddThemeFontSizeOverride("font_size", 16);
    }

    static StyleBoxFlat MakeFocusRing() => new()
    {
        BgColor = Colors.Transparent, BorderColor = UiTheme.Title,
        BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
        CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3,
    };

    public static DmBoard Create(ClientSession session, Interaction interaction, DmCreatorWindow creator,
        DmExamineWindow examine, DmPrompt prompt, DmLists lists)
    {
        var w = Create<DmBoard>("城主工具台", new Vector2(780, 560));
        w.Session = session;
        w.Interaction = interaction;
        w.Creator = creator;
        w.Examine = examine;
        w.Prompt = prompt;
        w.Lists = lists;
        w.AnchorLeft = w.AnchorRight = 0.5f;
        w.OffsetLeft = -390; w.OffsetRight = 390; w.OffsetTop = 56;
        w.AddResizeHandle();
        return w;
    }

    public override void _Ready()
    {
        // 目標列：游標物件、清除、目前目標名稱。
        _tone = Palette.Accent;
        _targetCard = new PanelContainer();
        var bar = Ui.HBox(12);
        _targetBadge = new ColorRect { CustomMinimumSize = new Vector2(6, 0), MouseFilter = MouseFilterEnum.Ignore };
        bar.AddChild(_targetBadge);
        var names = Ui.VBox(0);
        names.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        names.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _targetKindLabel = UiTheme.Label("", 12, UiTheme.Muted);
        names.AddChild(_targetKindLabel);
        _targetLabel = UiTheme.Label("", 20, UiTheme.Muted);
        _targetLabel.ClipText = true;
        names.AddChild(_targetLabel);
        bar.AddChild(names);
        var pick = Btn("取游標物件", PickHovered, "把目前指標指到的物件釘成目標（面板開著也有效）");
        pick.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        var clear = Btn("清除目標", () => SetTarget(0, ObjectKind.Creature), "不指定目標");
        clear.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        bar.AddChild(pick);
        bar.AddChild(clear);
        _targetCard.AddChild(Ui.Pad(bar, 10, 8, 10, 8));
        Body.AddChild(_targetCard);

        var split = Ui.HBox(12);
        split.SizeFlagsVertical = SizeFlags.ExpandFill;
        Body.AddChild(split);

        // 左側分類。
        _tabPanel = new PanelContainer { CustomMinimumSize = new Vector2(132, 0) };
        _tabPanel.AddThemeStyleboxOverride("panel", UiTheme.Frame(UiTheme.Slot, 6));
        split.AddChild(_tabPanel);
        var left = Ui.VBox(4);
        left.Alignment = BoxContainer.AlignmentMode.Begin;
        _tabPanel.AddChild(Ui.Pad(left, 6));
        var group = new ButtonGroup();
        foreach (var (key, title, tip) in Tabs)
        {
            var b = new Button
            {
                Text = title, TooltipText = tip, ToggleMode = true, ButtonGroup = group,
                FocusMode = FocusModeEnum.All, Alignment = HorizontalAlignment.Left, ButtonPressed = key == _tab,
            };
            StyleTab(b, TabColor(key));
            b.Pressed += () => Show(key);
            _tabButtons[key] = b;
            left.AddChild(b);
        }

        // 右側面板。
        var scroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        split.AddChild(scroll);
        _page = Ui.VBox(8);
        _page.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(_page);

        Lists.PlayersChanged += OnPlayersChanged;
        Lists.LimboChanged += OnLimboChanged;
        Session.NotifyReceived += OnHomesNotify;
        RefreshTargetLabel();
    }

    // ------------------------------------------------------------------ 進出

    /// <summary>工具列的「工具台」：同一個鍵再按一次收起。</summary>
    public void Toggle()
    {
        if (Visible) Close();
        else Open(_tab);
    }

    public void Open(string tab = "creature")
    {
        _tab = tab;
        if (_tabButtons.TryGetValue(tab, out var b)) b.ButtonPressed = true;
        Visible = true;
        if (_target == 0 && Interaction.Hovered is { } h) SetTarget(h.ObjectId, h.Kind);
        RefreshTargetLabel();
        Lists.Request("dm-players");
        Rebuild();
    }

    public override void _ExitTree()
    {
        if (_preview != null && IsInstanceValid(_preview) && _preview.GetParent() == null) _preview.QueueFree();
    }

    /// <summary>收起時放掉鍵盤焦點，免得按 Space／Enter 時還按到面板上的鈕。</summary>
    public override void _Notification(int what)
    {
        base._Notification(what);
        if (what == NotificationVisibilityChanged && !Visible && GetViewport()?.GuiGetFocusOwner() is { } owner && IsAncestorOf(owner))
            owner.ReleaseFocus();
    }

    public void Show(string tab)
    {
        _tab = tab;
        if (_tabButtons.TryGetValue(tab, out var b)) b.ButtonPressed = true;
        Rebuild();
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;

        // 目標被摧毀、進了 Limbo、離開區域：Session.Objects 裡找不到就放掉，別讓按鈕指向已消失的 Id。
        if (_target != 0 && !Session.Objects.ContainsKey(_target)) SetTarget(0, ObjectKind.Creature);

        // 在創造者裡換選了藍圖：物品分頁自己跟上，不必手動重新整理。
        if (_tab == "item" && Creator.Selected != _shownBlueprint) Rebuild();

        if (_tab is "area" or "item") UpdateGround();
    }

    // ------------------------------------------------------------------ 目標

    void PickHovered()
    {
        if (Interaction.Hovered is { } h) SetTarget(h.ObjectId, h.Kind);
        else ChatFeedback("游標下沒有物件。");
    }

    /// <summary>直接把某物件釘成目標（截圖腳本用）。</summary>
    public void Pin(uint id, ObjectKind kind) => SetTarget(id, kind);

    void SetTarget(uint id, ObjectKind kind)
    {
        _target = id;
        _kind = kind;
        RefreshTargetLabel();
        if (id != 0 && kind == ObjectKind.Creature && Visible) Lists.Request("dm-players");
        if (Visible) Rebuild();
    }

    void RefreshTargetLabel()
    {
        if (_target != 0 && Session.Objects.TryGetValue(_target, out var v))
        {
            string name = v.DisplayName.Length > 0 ? v.DisplayName : $"#{_target:x}";
            _targetLabel.Text = name;
            _targetLabel.AddThemeFontSizeOverride("font_size", 20);
            _targetKindLabel.Text = UiLanguage.T("目標") + " · " + KindName(_kind);
            _targetLabel.AddThemeColorOverride("font_color", Palette.Text);
            var c = KindColor(_kind);
            _targetBadge.Color = c;
            _targetCard.AddThemeStyleboxOverride("panel", Card(Palette.Bg2, c.Darkened(0.4f), 1, 1));
        }
        else
        {
            if (_target != 0) _target = 0; // 目標已離開世界
            _targetLabel.Text = "（未指定）先按「取游標物件」";
            _targetKindLabel.Text = UiLanguage.T("目標");
            _targetLabel.AddThemeColorOverride("font_color", UiTheme.Muted);
            _targetLabel.AddThemeFontSizeOverride("font_size", 15);
            _targetBadge.Color = Palette.TextMuted;
            _targetCard.AddThemeStyleboxOverride("panel", Card(Palette.Bg1, Palette.Line, 1, 1));
        }
    }

    static Color KindColor(ObjectKind kind) => kind switch
    {
        ObjectKind.Creature => Palette.Success,
        ObjectKind.Item => Palette.Warning,
        ObjectKind.Placeable => Palette.Info,
        ObjectKind.Door => Palette.Accent,
        _ => Palette.Plot,
    };

    static string KindName(ObjectKind kind) => UiLanguage.T(kind switch
    {
        ObjectKind.Creature => "生物",
        ObjectKind.Item => "物品",
        ObjectKind.Placeable => "可放置物",
        ObjectKind.Door => "門",
        ObjectKind.Trigger => "觸發器",
        ObjectKind.Waypoint => "路徑點",
        ObjectKind.Store => "商店",
        ObjectKind.Encounter => "遭遇",
        _ => kind.ToString(),
    });

    // ------------------------------------------------------------------ 分頁

    void Rebuild()
    {
        _players = null;
        _limbo = null;
        _homes = null;
        _jumpMe = _jumpAll = _vfxGround = _placeHere = _sendTarget = _copyTarget = null;
        _groundLabel = null;
        foreach (var child in _page.GetChildren())
        {
            _page.RemoveChild(child);
            if (child != _preview) child.QueueFree();
        }
        if (!Visible) return;
        RefreshTargetLabel();
        switch (_tab)
        {
            case "item": BuildItem(); break;
            case "area": BuildArea(); break;
            case "time": BuildTime(); break;
            case "players": BuildPlayers(); break;
            case "homes": BuildHomes(); break;
            case "inspect": BuildInspect(); break;
            default: BuildCreature(); break;
        }
    }

    // ------------------------------------------------------------------ 生物

    void BuildCreature()
    {
        bool has = _target != 0;
        bool creature = has && _kind == ObjectKind.Creature;
        // 禁言／解禁／踢出只對玩家角色有意義；玩家也是 Creature，所以用 dm-players 名單分辨（名單還沒到之前先不亮）。
        bool player = creature && Lists.IsPlayer(_target);

        Sec("城主本人");
        var self = Ui.HBox(6);
        self.AddChild(Btn("現身", () => Act(new { action = "appear" }), "讓玩家看見城主化身"));
        self.AddChild(Btn("隱身", () => Act(new { action = "disappear" }), "對玩家隱藏城主化身"));
        self.AddChild(Btn("解除附身", () => Act(new { action = "unpossess" }), "放掉附身的生物，相機回到城主化身"));
        _page.AddChild(self);

        Sec("目標：生命與狀態");
        var life = Grid(3);
        life.AddChild(Btn("治療", () => Act(new { action = "heal", target = _target }), "回滿生命；屍體會先復活", has));
        life.AddChild(Btn("殺死", () => Confirm("殺死目標", "確定要殺死目前的目標嗎？", "殺死", () => Act(new { action = "kill", target = _target })), "劇情與不死生物由服務端擋下", has));
        life.AddChild(Btn("強制休息", () => Act(new { action = "rest", target = _target }), "讓目標休息（回滿法術）", creature));
        life.AddChild(Btn("切換無敵", () => Act(new { action = "invulnerable", target = _target }), "切換 plot 旗標：腳本與傷害都不再影響它", has));
        life.AddChild(Btn("切換不死", () => Act(new { action = "immortal", target = _target }), "會受傷，但不會低於 1 點生命", creature));
        life.AddChild(Btn("切換 AI", () => Act(new { action = "ai", target = _target }), "關掉 AI 後它站著不動", creature));
        _page.AddChild(life);

        Sec("目標：移動與歸屬");
        var move = Grid(3);
        move.AddChild(Btn("我過去", () => Act(new { action = "goto", target = _target }), "城主跳到目標旁邊", has));
        move.AddChild(Btn("召喚到此", () => Act(new { action = "summon", target = _target }), "把目標拉到城主身邊", has));
        move.AddChild(Btn("附身", () => Act(new { action = "possess", target = _target }), "用目標的身體行動（只能附身生物）", creature));
        move.AddChild(Btn("送入 Limbo", () => Act(new { action = "limbo", target = _target }), "把目標移出世界，之後可在「區域」帶回", has));
        move.AddChild(Btn("摧毀", () => Confirm("摧毀目標", "摧毀是永久刪除，無法復原（送入 Limbo 才找得回來）。確定嗎？", "摧毀", () => Act(new { action = "destroy", target = _target })), "永久刪除（玩家與城主化身由服務端擋下）", has));
        _page.AddChild(move);

        Sec("目標：給予");
        var give = Grid(3);
        give.AddChild(Btn("給經驗…", () => Ask("給經驗", "經驗值（負數收回）：", "1000",
            n => Act(new { action = "give-xp", target = _target, amount = n })), "CreatureRules.GiveXP／SetXP", creature));
        give.AddChild(Btn("給等級…", () => Ask("給等級", "等級增減（負數降級）：", "1",
            n => Act(new { action = "give-level", target = _target, amount = n })), "直接改寫成該等級所需的經驗值", creature));
        give.AddChild(Btn("給金幣…", () => Ask("給金幣", "金幣（負數收回）：", "100",
            n => Act(new { action = "give-gold", target = _target, amount = n })), "加入目標的金幣", creature));
        _page.AddChild(give);

        Sec("目標：陣營與外觀");
        bool npc = creature && !player;
        var look = Grid(3);
        foreach (var (name, value) in new[] { ("陣營：敵對", 0), ("陣營：平民", 1), ("陣營：商人", 2), ("陣營：守衛", 3) })
        {
            int faction = value;
            look.AddChild(Btn(name, () => Act(new { action = "set-faction", target = _target, value = faction }),
                "dm-action set-faction：改成標準陣營（只對非玩家生物）", npc));
        }
        look.AddChild(Btn("對玩家聲望…", () => AskSeq("設定聲望", [("標準陣營（0 敵對、1 平民、2 商人、3 守衛）：", "1"), ("該陣營對這位玩家的聲望 0–100：", "50")],
            a => { if (TryInt(a[0], out var f) && TryInt(a[1], out var amount)) Act(new { action = "set-reputation", target = _target, value = f, amount }); }),
            "dm-action set-reputation：只對玩家角色", player));
        look.AddChild(Btn("改外觀…", () => AskSeq("改外觀", [("appearance 列號（-1＝不改）：", "-1"), ("整體縮放（0＝不改，1＝原大）：", "0")],
            a =>
            {
                if (!TryInt(a[0], out var row)) return;
                var d = new Dictionary<string, object> { ["action"] = "set-appearance", ["target"] = _target, ["value"] = row };
                if (float.TryParse(a[1].Trim(), out var scale) && scale > 0) d["scale"] = scale;
                Act(d);
            }), "dm-action set-appearance：生物或可放置物", has && _kind is ObjectKind.Creature or ObjectKind.Placeable));
        _page.AddChild(look);

        Sec("目標：標籤與本地變數");
        var vars = Grid(3);
        vars.AddChild(Btn("改 tag…", () => Prompt.Ask("改 tag", "新的 tag（最多 63 字）：", "", t => Act(new { action = "set-tag", target = _target, name = t })),
            "dm-action set-tag", has));
        vars.AddChild(Btn("設本地變數…", () => AskSeq("設本地變數", [("變數名稱：", ""), ("型別（int／float／string）：", "int"), ("值：", "")],
            a => Act(new { action = "set-local", target = _target, name = a[0], type = a[1].ToLowerInvariant(), text = a[2] })),
            "dm-action set-local", has));
        vars.AddChild(Btn("刪本地變數…", () => Prompt.Ask("刪本地變數", "變數名稱：", "",
            n => Act(new { action = "set-local", target = _target, name = n, type = "delete", text = "" })), "dm-action set-local type=delete", has));
        _page.AddChild(vars);

        Sec("目標：聊天與連線");
        var chat = Grid(3);
        chat.AddChild(Btn("禁言", () => Act(new { action = "mute", target = _target }), "擋掉目標玩家的聊天（只對玩家）", player));
        chat.AddChild(Btn("解禁", () => Act(new { action = "unmute", target = _target }), "恢復目標玩家的聊天（只對玩家）", player));
        chat.AddChild(Btn("踢出…", () => Prompt.Ask("踢出玩家", "理由：", UiLanguage.T("被城主移出遊戲。"),
            r => Act(new { action = "boot", target = _target, reason = r })), "斷線並顯示理由（只對玩家）", player));
        _page.AddChild(chat);

        if (creature && !player) Note("目標是 NPC：禁言、解禁、踢出、對玩家聲望只對玩家角色開放；陣營只對 NPC 開放。");
        Note("找不到對應服務端能力（未做）：改屬性值。");
    }

    // ------------------------------------------------------------------ 物品

    void BuildItem()
    {
        bool hasTarget = _target != 0;
        var sel = Creator.Selected;
        bool isItem = sel is { } picked && picked.Kind == "item";
        bool showable = sel is { } pickable && pickable.Kind is "item" or "placeable" or "creature";

        Sec("藍圖");
        var blue = Ui.HBox(6);
        blue.AddChild(Btn("瀏覽物品", () => Creator.Open("item"), "物品藍圖：分類樹、搜尋，選中就在右邊畫出模型"));
        blue.AddChild(Btn("瀏覽可放置物", () => Creator.Open("placeable"), "可放置物藍圖：分類樹、搜尋，選中就在右邊畫出模型"));
        blue.AddChild(Btn("瀏覽生物", () => Creator.Open("creature"), "生物藍圖：分類樹、搜尋，選中就在右邊畫出人形與裝備"));
        _page.AddChild(blue);

        _shownBlueprint = sel;
        if (sel is { } s1 && showable && Session.Content is { } content)
        {
            if (_preview == null || !IsInstanceValid(_preview))
            {
                _preview = DmBlueprintPreview.Make(content);
                _preview.CustomMinimumSize = new Vector2(0, 220);
            }
            _page.AddChild(_preview);
            _preview.Show(s1.Kind, s1.ResRef, s1.Name);
        }
        else
        {
            Note(sel is { } only
                ? UiLanguage.F("目前藍圖：{0}（{1}／{2}）——這個類型沒有模型可看。", only.Name, only.Kind, only.ResRef)
                : "目前沒有選取藍圖：按上方「瀏覽物品」「瀏覽可放置物」或「瀏覽生物」，選中就會在這裡畫出模型。");
        }

        _groundLabel = UiTheme.Label("", 14, UiTheme.Muted);
        _page.AddChild(_groundLabel);
        _placeHere = Btn("放置藍圖到游標落點", PlaceHere, "dm-spawn：在游標指到的地面建立藍圖", false);
        _page.AddChild(_placeHere);
        UpdateGround();

        Sec("給物與取物");
        var give = Grid(3);
        give.AddChild(Btn(sel is { } s2 ? UiLanguage.F("把「{0}」給目標", s2.Name) : "把目前藍圖給目標",
            () =>
            {
                if (Creator.Selected is not { } s) return;
                Act(new { action = "give-item", target = _target, resref = s.ResRef });
            }, "dm-action give-item：在目標背包建立該藍圖", hasTarget && isItem));
        give.AddChild(Btn("給目標多份…", () => Ask("給多份", "份數（1–99，可堆疊的會疊在一起）：", "5",
            n => { if (Creator.Selected is { } s) Act(new { action = "give-item", target = _target, resref = s.ResRef, count = Math.Clamp(n, 1, 99) }); }),
            "dm-action give-item 帶 count", hasTarget && isItem));
        give.AddChild(Btn("檢視目標…", () => Examine.Examine(_target), "背包在檢視視窗裡，逐件按「Take」取走", hasTarget));
        _page.AddChild(give);
        Note("取走物品（take-item）需要物品 Id，只能從檢視視窗的背包列點「Take」，所以這裡只提供入口。");
        Note("複製既有物件請到「區域」分頁（複製目標到落點）。找不到對應服務端能力（未做）：修改藍圖內容。");
    }

    // ------------------------------------------------------------------ 區域

    void BuildArea()
    {
        bool has = _target != 0;
        Sec("游標落點");
        _groundLabel = UiTheme.Label("", 14, UiTheme.Muted);
        _page.AddChild(_groundLabel);
        var jump = Grid(3);
        _jumpMe = Btn("我跳到落點", JumpMe, "dm-action jump-point：城主移到落點");
        _jumpAll = Btn("全體玩家跳到落點", JumpAll, "dm-action jump-all：所有非城主玩家移到落點");
        _vfxGround = Btn("在落點播放視覺效果…", () => Ask("視覺效果", "visualeffects.2da 列號：", "20",
            n => ActAt("vfx", n)), "dm-action vfx 搭配 pos");
        jump.AddChild(_jumpMe);
        jump.AddChild(_jumpAll);
        jump.AddChild(_vfxGround);
        _page.AddChild(jump);

        Sec("目標物件");
        var obj = Grid(3);
        obj.AddChild(Btn("切換上鎖", () => Act(new { action = "lock", target = _target }), "只能用在門與可放置物",
            has && _kind is ObjectKind.Door or ObjectKind.Placeable));
        obj.AddChild(Btn("在目標上播放視覺效果…", () => Ask("視覺效果", "visualeffects.2da 列號：", "20",
            n => Act(new { action = "vfx", target = _target, value = n })), "dm-action vfx 搭配 target", has));
        obj.AddChild(Btn("送入 Limbo", () => Act(new { action = "limbo", target = _target }), "把目標移出世界", has));
        _sendTarget = Btn("目標傳送到落點", () => AtGround("jump-to", true), "dm-action jump-to：目標生物（不能是城主）跳到游標落點，跨區域也行", false);
        _copyTarget = Btn("複製目標到落點", () => AtGround("copy", true), "dm-action copy：連同本地變數複製到落點（不能是玩家、城主、區域）", false);
        obj.AddChild(_sendTarget);
        obj.AddChild(_copyTarget);
        obj.AddChild(Btn("重新載入區域", () => Act(new { action = "reload-area" }), "dm-action reload-area：把區域腳本做出的狀態重新送給區域內所有玩家"));
        _page.AddChild(obj);

        Sec("Limbo");
        var top = Ui.HBox(6);
        top.AddChild(Btn("重新整理", () => Lists.Request("dm-limbo", true), "dm-limbo"));
        _page.AddChild(top);
        _limbo = Ui.VBox(4);
        _page.AddChild(_limbo);
        if (Lists.Limbo is { } cached) FillLimbo(cached);
        Lists.Request("dm-limbo");

        UpdateGround();
        Note("切換區域：用「目標傳送到落點」或玩家分頁的「前往」，帶目標可跨區域。找不到對應服務端能力（未做）：建立／刪除區域。區域狀態不隨存檔。");
    }

    void UpdateGround()
    {
        if (_groundLabel == null) return;
        bool has = Interaction.GroundPosition != null;
        _groundLabel.Text = has
            ? UiLanguage.F("游標下地面：{0}", Rendering.Convert.N(Interaction.GroundPosition!.Value))
            : "把游標移到地面上，才會取得落點。";
        if (_jumpMe != null) _jumpMe.Disabled = !has;
        if (_jumpAll != null) _jumpAll.Disabled = !has;
        if (_vfxGround != null) _vfxGround.Disabled = !has;
        if (_placeHere != null) _placeHere.Disabled = !has || Creator.Selected == null;
        if (_sendTarget != null) _sendTarget.Disabled = !has || _target == 0 || _kind != ObjectKind.Creature;
        if (_copyTarget != null) _copyTarget.Disabled = !has || _target == 0;
        if (_tab == "item" && _groundLabel != null && !has) _groundLabel.Text = "把游標移到地面上，才能放置藍圖。";
    }

    void JumpMe()
    {
        if (Interaction.GroundPosition is not { } g) return;
        var p = Rendering.Convert.N(g);
        Act(new { action = "jump-point", pos = new[] { p.X, p.Y, p.Z } });
    }

    void JumpAll()
    {
        if (Interaction.GroundPosition is not { } g) return;
        var p = Rendering.Convert.N(g);
        Act(new { action = "jump-all", pos = new[] { p.X, p.Y, p.Z } });
    }

    /// <summary>在游標落點播放效果：dm-action vfx 搭配 pos。</summary>
    void ActAt(string action, int value)
    {
        if (Interaction.GroundPosition is not { } g) return;
        var p = Rendering.Convert.N(g);
        Act(new { action, value, pos = new[] { p.X, p.Y, p.Z } });
    }

    /// <summary>落點加目標的動作（jump-to、copy）：落點在按下的當下才取。</summary>
    void AtGround(string action, bool withTarget)
    {
        if (Interaction.GroundPosition is not { } g) return;
        var p = Rendering.Convert.N(g);
        Act(new Dictionary<string, object>
        {
            ["action"] = action, ["target"] = _target, ["pos"] = new[] { p.X, p.Y, p.Z },
        });
    }

    void PlaceHere()
    {
        if (Interaction.GroundPosition is not { } g) return;
        Creator.SpawnAt(Rendering.Convert.N(g));
    }

    // ------------------------------------------------------------------ 時間天氣

    void BuildTime()
    {
        Sec("時刻");
        // 欄位預設帶入目前遊戲時刻，城主只要微調；不必每次從 12:00 開始撥。
        if (Session.Area is { } area)
        {
            int now = (int)area.ClockMinutes % (24 * 60);
            _hourOfDay = now / 60;
            _minuteOfHour = now % 60;
            _page.AddChild(UiTheme.Label(UiLanguage.F("目前遊戲時刻：{0:00}:{1:00}", _hourOfDay, _minuteOfHour), 14, UiTheme.Muted));
        }
        var row = Ui.HBox(8);
        row.AddChild(UiTheme.Label("時", 15));
        var hour = new SpinBox { MinValue = 0, MaxValue = 23, Value = _hourOfDay, CustomMinimumSize = new Vector2(84, 0) };
        hour.ValueChanged += v => _hourOfDay = (int)v;
        row.AddChild(hour);
        row.AddChild(UiTheme.Label("分", 15));
        var minute = new SpinBox { MinValue = 0, MaxValue = 59, Value = _minuteOfHour, CustomMinimumSize = new Vector2(84, 0) };
        minute.ValueChanged += v => _minuteOfHour = (int)v;
        row.AddChild(minute);
        row.AddChild(Btn("套用", () =>
            Act(new { action = "set-time", value = _hourOfDay, minute = _minuteOfHour }),
            "dm-action set-time：比目前時刻早則推進到隔天"));
        _page.AddChild(row);

        Sec("本區域天候");
        var weather = Ui.HBox(6);
        foreach (var (name, value) in new[] { ("晴朗", 0), ("下雨", 1), ("下雪", 2), ("區域預設", -1) })
        {
            int v = value;
            weather.AddChild(Btn(name, () => Act(new { action = "set-weather", value = v }), "dm-action set-weather"));
        }
        _page.AddChild(weather);
        Note("室內區域的天候由服務端拒絕（Area.IsInterior）。");

        Sec("時間流速");
        var scale = Ui.HBox(6);
        scale.AddChild(Btn("暫停時間", () => Act(new { action = "set-time-scale", value = 0 }), "set-time-scale 0：行事曆停住（腳本與設定時刻仍能動它）"));
        scale.AddChild(Btn("設流速…", () => Ask("時間流速", "真實分鐘／遊戲小時（1 以上；0＝暫停；原版 2）：", "2",
            n => Act(new { action = "set-time-scale", value = n })), "set-time-scale"));
        _page.AddChild(scale);

        Sec("區域環境");
        var env = Grid(3);
        env.AddChild(Btn("環境光…", () => AskSeq("環境光", [("類型（0 月環境、1 月漫射、2 日環境、3 日漫射）：", "2"), ("顏色 RRGGBB：", "FFFFFF")],
            a => { if (TryInt(a[0], out var t) && TryColor(a[1], out var c)) Act(new { action = "set-ambient", type = t, color = c }); }), "set-ambient"));
        env.AddChild(Btn("霧…", () => AskSeq("霧", [("範圍（0 日夜、1 日、2 夜）：", "0"), ("濃度 0–100（-1＝不改）：", "30"), ("顏色 RRGGBB（-1＝不改）：", "-1")],
            a => { if (TryInt(a[0], out var t) && TryInt(a[1], out var amt) && TryColor(a[2], out var c)) Act(new { action = "set-fog", type = t, amount = amt, color = c }); }), "set-fog"));
        env.AddChild(Btn("音景…", () => AskSeq("音景", [("白天 ambientsound 列號（-1＝不改）：", "-1"), ("夜晚列號（-1＝不改）：", "-1"), ("音量 0–100：", "50"), ("播放（1 開、0 關）：", "1")],
            a => { if (TryInt(a[0], out var d) && TryInt(a[1], out var n) && TryInt(a[2], out var v) && TryInt(a[3], out var pl)) Act(new { action = "set-sound", day = d, night = n, volume = v, play = pl }); }), "set-sound"));
        _page.AddChild(env);
        Note("區域狀態不隨存檔；暫停時客戶端只會收到新比例與時間。");
    }

    // ------------------------------------------------------------------ 玩家

    void BuildPlayers()
    {
        Sec("連線玩家");
        var top = Ui.HBox(6);
        top.AddChild(Btn("重新整理", () => Lists.Request("dm-players", true), "dm-players"));
        _page.AddChild(top);
        _players = Ui.VBox(4);
        _page.AddChild(_players);
        if (Lists.Players is { } cached) FillPlayers(cached);
        Lists.Request("dm-players");
        Note("單一玩家移動：召喚＝拉到城主身邊；送到落點＝先把游標移到地面再按（面板蓋住的那一格不算），全體玩家用「區域」分頁。");
    }

    void FillPlayers(JsonElement list)
    {
        if (_players == null || !IsInstanceValid(_players)) return;
        foreach (var child in _players.GetChildren())
        {
            _players.RemoveChild(child);
            child.QueueFree();
        }
        if (list.GetArrayLength() == 0)
        {
            _players.AddChild(UiTheme.Label("沒有連線玩家。", 14, UiTheme.Muted));
            return;
        }
        foreach (var e in list.EnumerateArray())
        {
            uint id = e.GetProperty("id").GetUInt32();
            bool dm = e.GetProperty("dm").GetBoolean();
            bool muted = e.GetProperty("muted").GetBoolean();
            var row = Ui.HBox(4);
            var label = UiTheme.Label(
                $"{e.GetProperty("name").GetString()}（{e.GetProperty("player").GetString()}{(dm ? "，城主" : "")}）"
                + $"  {e.GetProperty("area").GetString()}{(muted ? "  · 已禁言" : "")}", 14);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            label.ClipText = true;
            label.CustomMinimumSize = new Vector2(180, 0);
            row.AddChild(label);
            row.AddChild(RowBtn("前往", () => { Act(new { action = "goto", target = id }); RefreshPlayers(); }));
            row.AddChild(RowBtn("召喚", () => { Act(new { action = "summon", target = id }); }));
            row.AddChild(RowBtn("送到落點", () =>
            {
                if (Interaction.GroundPosition is not { } g) { ChatFeedback("游標下沒有落點。"); return; }
                var p = Rendering.Convert.N(g);
                Act(new { action = "jump-to", target = id, pos = new[] { p.X, p.Y, p.Z } });
            }));
            row.AddChild(RowBtn(muted ? "解禁" : "禁言", () =>
            {
                Act(new { action = muted ? "unmute" : "mute", target = id });
                RefreshPlayers();
            }));
            row.AddChild(RowBtn("踢出…", () => Prompt.Ask("踢出玩家", "理由：", UiLanguage.T("被城主移出遊戲。"), r =>
            {
                Act(new { action = "boot", target = id, reason = r });
                RefreshPlayers();
            })));
            _players.AddChild(row);
        }
    }

    void RefreshPlayers() => Lists.Request("dm-players", true);

    void FillLimbo(JsonElement list)
    {
        if (_limbo == null || !IsInstanceValid(_limbo)) return;
        foreach (var child in _limbo.GetChildren())
        {
            _limbo.RemoveChild(child);
            child.QueueFree();
        }
        if (list.GetArrayLength() == 0)
        {
            _limbo.AddChild(UiTheme.Label("Limbo 是空的。", 14, UiTheme.Muted));
            return;
        }
        foreach (var e in list.EnumerateArray())
        {
            uint id = e.GetProperty("id").GetUInt32();
            var row = Ui.HBox(4);
            var label = UiTheme.Label(e.GetProperty("name").GetString() ?? "", 14);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            label.ClipText = true;
            label.CustomMinimumSize = new Vector2(180, 0);
            row.AddChild(label);
            row.AddChild(RowBtn("帶回身邊", () =>
            {
                Act(new { action = "from-limbo", target = id });
                Lists.Request("dm-limbo", true);
            }));
            row.AddChild(RowBtn("檢視", () => Examine.Examine(id)));
            _limbo.AddChild(row);
        }
    }

    // ------------------------------------------------------------------ 家園

    void BuildHomes()
    {
        Sec("載入中的家");
        Note("這裡列的是記憶體裡已經開過的家。主人在線時隨時能回去；離線的主人要等維護輪把家寫出來（每 20 秒掃一輪）。");
        _page.AddChild(Btn("重新讀取", RefreshHomes, "dm-homes：列出目前載入的所有家"));
        _homes = Ui.VBox(4);
        _page.AddChild(_homes);
        _homes.AddChild(UiTheme.Label("讀取中…", 14, UiTheme.Muted));
        RefreshHomes();
        Note("找不到對應服務端能力（未做）：換房型、直接刪掉某個主人的存檔（要玩家鍵，重置只影響已載入的區域）。");
    }

    void RefreshHomes() => Session.Request("dm-homes", new { });

    void FillHomes(JsonElement list)
    {
        if (_homes == null || !IsInstanceValid(_homes)) return;
        foreach (var child in _homes.GetChildren())
        {
            _homes.RemoveChild(child);
            child.QueueFree();
        }
        if (list.GetArrayLength() == 0)
        {
            _homes.AddChild(UiTheme.Label("目前沒有任何家被載入。玩家第一次按「在此安家」才會建一間。", 14, UiTheme.Muted));
            return;
        }
        foreach (var e in list.EnumerateArray())
        {
            string area = e.GetProperty("area").GetString() ?? "";
            bool saved = e.GetProperty("saved").GetBoolean();
            var row = Ui.HBox(4);
            var label = UiTheme.Label(
                $"{e.GetProperty("owner").GetString()}{(e.GetProperty("online").GetBoolean() ? "" : "（離線）")}"
                + $"  在內 {e.GetProperty("inside").GetInt32()} 人 · 家具 {e.GetProperty("furniture").GetInt32()} 件"
                + (saved ? " · 有存檔" : " · 尚未存檔"), 14);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            label.ClipText = true;
            row.AddChild(label);
            row.AddChild(Btn("存檔", () => Home(area, "save"), "dm-home save：把這間家現在的樣子寫進資料庫"));
            row.AddChild(Btn("清空家具", () => Home(area, "clear"), "dm-home clear：搬走這間家的所有家具"));
            row.AddChild(Btn("重置", () => Home(area, "reset"), "dm-home reset：先存檔再摧毀載入的區域，主人下次回家拿到模板的新房間；有人在內時拒絕"));
            row.AddChild(Btn("刪除家園", () => Home(area, "forget"), "dm-home forget：永久刪掉這個角色的家（存檔、房型、添建的房間與庭院）；主人要在線、別人在內時拒絕。刪了就沒了"));
            _homes.AddChild(row);
        }
    }

    void Home(string area, string action) => Session.Request("dm-home", new { area, action });

    // ------------------------------------------------------------------ 檢視

    void BuildInspect()
    {
        bool has = _target != 0;
        Sec("檢視目標");
        var row = Ui.HBox(6);
        row.AddChild(Btn("檢視目標", () => Examine.Examine(_target), "dm-examine：屬性、豁免、旗標、本地變數、背包", has));
        row.AddChild(Btn("取游標物件並檢視", () =>
        {
            PickHovered();
            if (_target != 0) Examine.Examine(_target);
        }, "重新取一次游標下的物件"));
        _page.AddChild(row);

        Sec("目標摘要");
        if (has && Session.Objects.TryGetValue(_target, out var v))
        {
            _page.AddChild(Ui.Stat("名稱", v.DisplayName.Length > 0 ? v.DisplayName : $"#{_target:x}"));
            _page.AddChild(Ui.Stat("類型", KindName(_kind)));
            _page.AddChild(Ui.Stat("座標", $"{v.GlobalPosition.X:0.0}, {v.GlobalPosition.Y:0.0}, {v.GlobalPosition.Z:0.0}"));
        }
        else Note("尚未指定目標。");

        Note("改 tag、本地變數、外觀、陣營在「生物」分頁；複製在「區域」分頁。");
    }

    // ------------------------------------------------------------------ 通知

    void OnPlayersChanged()
    {
        if (!Visible) return;
        if (_tab == "players" && _players != null) FillPlayers(Lists.Players!.Value);
        else if (_tab == "creature") Rebuild(); // 名單到了，禁言／踢出才知道要不要亮
    }

    void OnLimboChanged()
    {
        if (Visible && _tab == "area" && _limbo != null) FillLimbo(Lists.Limbo!.Value);
    }

    void OnHomesNotify(NotifyMessage m)
    {
        if (m.Kind == "dm-homes" && Visible && _tab == "homes" && _homes != null)
            FillHomes(JsonDocument.Parse(m.Json).RootElement.GetProperty("homes"));
    }

    // ------------------------------------------------------------------ 小工具

    /// <summary>分區標題：前面一塊該區的代表色，之後這區的按鈕都用同一個色條（令牌卡）。</summary>
    void Sec(string title)
    {
        _tone = ToneOf(title);
        var row = Ui.HBox(8);
        row.AddChild(new ColorRect { Color = _tone, CustomMinimumSize = new Vector2(4, 14), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore });
        row.AddChild(Ui.Section(title) is var sec ? Expand(sec) : sec);
        _page.AddChild(row);
    }

    static Control Expand(Control c) { c.SizeFlagsHorizontal = SizeFlags.ExpandFill; return c; }

    /// <summary>目前分區的代表色（<see cref="Btn"/> 讀它畫左側色條）。</summary>
    static Color _tone = Palette.Accent;

    static Color ToneOf(string title) =>
        title.Contains("生命") ? Palette.Success :
        title.Contains("移動") || title.Contains("落點") || title.Contains("連線玩家") ? Palette.Info :
        title.Contains("給予") || title.Contains("給物") || title.Contains("藍圖") ? Palette.Warning :
        title.Contains("陣營") || title.Contains("標籤") ? Palette.Plot :
        title.Contains("聊天") ? Palette.ChatTell :
        title.Contains("天候") || title.Contains("環境") || title.Contains("流速") || title.Contains("時刻") ? Palette.Mana :
        title.Contains("檢視") || title.Contains("摘要") ? Palette.Xp :
        title.Contains("Limbo") ? Palette.Flesh :
        Palette.Accent;

    static readonly string[] DangerCaptions = ["殺死", "摧毀", "踢出"];

    static StyleBoxFlat Card(Color fill, Color border, int left = 5, int others = 1)
    {
        var b = new StyleBoxFlat
        {
            BgColor = fill, BorderColor = border, AntiAliasing = true,
            BorderWidthLeft = left, BorderWidthRight = others, BorderWidthTop = others, BorderWidthBottom = others,
            ContentMarginLeft = 14, ContentMarginRight = 10, ContentMarginTop = 7, ContentMarginBottom = 7,
        };
        b.SetCornerRadiusAll(6);
        return b;
    }

    void Note(string text)
    {
        var l = UiTheme.Label(text, 13, UiTheme.Muted);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _page.AddChild(l);
    }

    static GridContainer Grid(int columns)
    {
        var g = new GridContainer { Columns = columns, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        g.AddThemeConstantOverride("h_separation", 6);
        g.AddThemeConstantOverride("v_separation", 6);
        return g;
    }

    /// <summary>名單列尾端的小鈕：不撐開，名字才有地方。</summary>
    static Button RowBtn(string caption, Action pressed)
    {
        var b = Btn(caption, pressed);
        b.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        return b;
    }

    static Button Btn(string caption, Action pressed, string? tip = null, bool enabled = true)
    {
        var b = new Button
        {
            Text = caption, FocusMode = FocusModeEnum.All, Disabled = !enabled,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        if (tip != null) b.TooltipText = tip;
        Color tone = DangerCaptions.Any(caption.StartsWith) ? Palette.Danger : _tone;
        b.Alignment = HorizontalAlignment.Left;
        b.CustomMinimumSize = new Vector2(0, 36);
        b.AddThemeStyleboxOverride("normal", Card(Palette.Bg3, tone.Darkened(0.35f)));
        b.AddThemeStyleboxOverride("hover", Card(Palette.Bg4, tone));
        b.AddThemeStyleboxOverride("pressed", Card(tone.Darkened(0.55f), tone.Lightened(0.15f)));
        b.AddThemeStyleboxOverride("hover_pressed", Card(tone.Darkened(0.55f), tone.Lightened(0.15f)));
        b.AddThemeStyleboxOverride("disabled", Card(Palette.Bg1, tone.Darkened(0.7f)));
        b.AddThemeStyleboxOverride("focus", Card(Colors.Transparent, Palette.AccentBright, 5, 2));
        b.AddThemeColorOverride("font_color", Palette.Text);
        b.AddThemeColorOverride("font_hover_color", Colors.White);
        b.AddThemeColorOverride("font_disabled_color", Palette.TextMuted);
        b.Pressed += pressed;
        return b;
    }

    void Ask(string title, string text, string initial, Action<int> done) =>
        Prompt.Ask(title, text, initial, v => { if (int.TryParse(v.Trim(), out var n)) done(n); });

    /// <summary>不可逆的動作（殺死、摧毀）先問一次；疊在工具台上，Enter 確認、Esc 取消。</summary>
    void Confirm(string title, string message, string confirmText, Action confirm) =>
        ConfirmOverlay.Show(this, title, message, confirmText, confirm, danger: true);

    /// <summary>連問幾個欄位（共用同一個輸入框，一個接一個）；中途關掉就整個取消。</summary>
    void AskSeq(string title, (string Text, string Initial)[] steps, Action<string[]> done)
    {
        var answers = new string[steps.Length];
        void Step(int i)
        {
            if (i == steps.Length) { done(answers); return; }
            Prompt.Ask(title, steps[i].Text, steps[i].Initial, v => { answers[i] = v; Step(i + 1); });
        }
        Step(0);
    }

    static bool TryInt(string text, out int value) => int.TryParse(text.Trim(), out value);

    /// <summary>顏色：RRGGBB、#RRGGBB、0xRRGGBB，或 -1（不改）。</summary>
    static bool TryColor(string text, out int value)
    {
        text = text.Trim();
        if (text == "-1") { value = -1; return true; }
        if (text.StartsWith('#')) text = text[1..];
        else if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) text = text[2..];
        return int.TryParse(text, System.Globalization.NumberStyles.HexNumber, null, out value);
    }

    void Act(object payload) => Session.Request("dm-action", payload);

    static void ChatFeedback(string text) => GD.Print("[dm] " + text);
}
