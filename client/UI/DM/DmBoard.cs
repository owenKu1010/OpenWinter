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

    PanelContainer _tabPanel = null!;
    VBoxContainer _page = null!;
    Label _targetLabel = null!;
    readonly Dictionary<string, Button> _tabButtons = new();
    string _tab = "creature";
    uint _target;
    ObjectKind _kind = ObjectKind.Creature;
    VBoxContainer? _players, _limbo, _homes;
    Button? _jumpMe, _jumpAll, _vfxGround, _placeHere;
    Label? _groundLabel;
    int _hourOfDay = 12, _minuteOfHour;

    public static DmBoard Create(ClientSession session, Interaction interaction, DmCreatorWindow creator,
        DmExamineWindow examine, DmPrompt prompt)
    {
        var w = Create<DmBoard>("城主工具台", new Vector2(780, 560));
        w.Session = session;
        w.Interaction = interaction;
        w.Creator = creator;
        w.Examine = examine;
        w.Prompt = prompt;
        w.AnchorLeft = w.AnchorRight = 0.5f;
        w.OffsetLeft = -390; w.OffsetRight = 390; w.OffsetTop = 56;
        w.AddResizeHandle();
        return w;
    }

    public override void _Ready()
    {
        // 目標列：游標物件、清除、目前目標名稱。
        var bar = Ui.HBox(8);
        _targetLabel = UiTheme.Label("", 14, UiTheme.Muted);
        _targetLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _targetLabel.ClipText = true;
        bar.AddChild(_targetLabel);
        bar.AddChild(Btn("取游標物件", PickHovered, "把目前指標指到的物件釘成目標（面板開著也有效）"));
        bar.AddChild(Btn("清除目標", () => SetTarget(0, ObjectKind.Creature), "不指定目標"));
        Body.AddChild(bar);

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
                FocusMode = FocusModeEnum.None, Alignment = HorizontalAlignment.Left, ButtonPressed = key == _tab,
            };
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

        Session.NotifyReceived += OnNotify;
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
        Rebuild();
    }

    public void Show(string tab)
    {
        _tab = tab;
        Rebuild();
    }

    public override void _Process(double delta)
    {
        if (!Visible || _tab != "area") return;
        UpdateGround();
    }

    // ------------------------------------------------------------------ 目標

    void PickHovered()
    {
        if (Interaction.Hovered is { } h) SetTarget(h.ObjectId, h.Kind);
        else ChatFeedback("游標下沒有物件。");
    }

    void SetTarget(uint id, ObjectKind kind)
    {
        _target = id;
        _kind = kind;
        RefreshTargetLabel();
        if (Visible) Rebuild();
    }

    void RefreshTargetLabel()
    {
        if (_target != 0 && Session.Objects.TryGetValue(_target, out var v))
        {
            string name = v.DisplayName.Length > 0 ? v.DisplayName : $"#{_target:x}";
            _targetLabel.Text = $"目標：{name}（{KindName(_kind)}）";
            _targetLabel.AddThemeColorOverride("font_color", Palette.Text);
        }
        else
        {
            if (_target != 0) _target = 0; // 目標已離開世界
            _targetLabel.Text = "目標：（未指定）先按「取游標物件」";
            _targetLabel.AddThemeColorOverride("font_color", UiTheme.Muted);
        }
    }

    static string KindName(ObjectKind kind) => kind switch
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
    };

    // ------------------------------------------------------------------ 分頁

    void Rebuild()
    {
        _players = null;
        _limbo = null;
        _homes = null;
        _jumpMe = _jumpAll = _vfxGround = _placeHere = null;
        _groundLabel = null;
        foreach (var child in _page.GetChildren())
        {
            _page.RemoveChild(child);
            child.QueueFree();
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
        bool pc = has && _kind == ObjectKind.Creature;

        Sec("城主本人");
        var self = Ui.HBox(6);
        self.AddChild(Btn("現身", () => Act(new { action = "appear" }), "讓玩家看見城主化身"));
        self.AddChild(Btn("隱身", () => Act(new { action = "disappear" }), "對玩家隱藏城主化身"));
        self.AddChild(Btn("解除附身", () => Act(new { action = "unpossess" }), "放掉附身的生物，相機回到城主化身"));
        _page.AddChild(self);

        Sec("目標：生命與狀態");
        var life = Grid(3);
        life.AddChild(Btn("治療", () => Act(new { action = "heal", target = _target }), "回滿生命；屍體會先復活", has));
        life.AddChild(Btn("殺死", () => Act(new { action = "kill", target = _target }), "劇情與不死生物由服務端擋下", has));
        life.AddChild(Btn("強制休息", () => Act(new { action = "rest", target = _target }), "讓目標休息（回滿法術）", pc));
        life.AddChild(Btn("切換無敵", () => Act(new { action = "invulnerable", target = _target }), "切換 plot 旗標：腳本與傷害都不再影響它", has));
        life.AddChild(Btn("切換不死", () => Act(new { action = "immortal", target = _target }), "會受傷，但不會低於 1 點生命", pc));
        life.AddChild(Btn("切換 AI", () => Act(new { action = "ai", target = _target }), "關掉 AI 後它站著不動", pc));
        _page.AddChild(life);

        Sec("目標：移動與歸屬");
        var move = Grid(3);
        move.AddChild(Btn("我過去", () => Act(new { action = "goto", target = _target }), "城主跳到目標旁邊", has));
        move.AddChild(Btn("召喚到此", () => Act(new { action = "summon", target = _target }), "把目標拉到城主身邊", has));
        move.AddChild(Btn("附身", () => Act(new { action = "possess", target = _target }), "用目標的身體行動（只能附身生物）", pc));
        move.AddChild(Btn("送入 Limbo", () => Act(new { action = "limbo", target = _target }), "把目標移出世界，之後可在「區域」帶回", has));
        move.AddChild(Btn("摧毀", () => Act(new { action = "destroy", target = _target }), "永久刪除（玩家與城主化身由服務端擋下）", has));
        _page.AddChild(move);

        Sec("目標：給予");
        var give = Grid(3);
        give.AddChild(Btn("給經驗…", () => Ask("給經驗", "經驗值（負數收回）：", "1000",
            n => Act(new { action = "give-xp", target = _target, amount = n })), "CreatureRules.GiveXP／SetXP", pc));
        give.AddChild(Btn("給等級…", () => Ask("給等級", "等級增減（負數降級）：", "1",
            n => Act(new { action = "give-level", target = _target, amount = n })), "直接改寫成該等級所需的經驗值", pc));
        give.AddChild(Btn("給金幣…", () => Ask("給金幣", "金幣（負數收回）：", "100",
            n => Act(new { action = "give-gold", target = _target, amount = n })), "加入目標的金幣", pc));
        _page.AddChild(give);

        Sec("目標：聊天與連線");
        var chat = Grid(3);
        chat.AddChild(Btn("禁言", () => Act(new { action = "mute", target = _target }), "擋掉目標玩家的聊天", pc));
        chat.AddChild(Btn("解禁", () => Act(new { action = "unmute", target = _target }), "恢復目標玩家的聊天", pc));
        chat.AddChild(Btn("踢出…", () => Prompt.Ask("踢出玩家", "理由：", "被城主移出遊戲。",
            r => Act(new { action = "boot", target = _target, reason = r })), "斷線並顯示理由", pc));
        _page.AddChild(chat);

        Note("找不到對應服務端能力（未做）：改陣營／聲望、改外觀或體型、改屬性值、直接編輯 tag 與本地變數。");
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

        if (sel is { } s1 && showable && Session.Content is { } content)
        {
            var preview = DmBlueprintPreview.Make(content);
            preview.CustomMinimumSize = new Vector2(0, 220);
            _page.AddChild(preview);
            preview.Show(s1.Kind, s1.ResRef, s1.Name);
            _page.AddChild(Btn("重新整理預覽", Rebuild, "在創造者裡換了選取藍圖之後按一下"));
        }
        else
        {
            Note(sel is { } only
                ? $"目前藍圖：{only.Name}（{only.Kind}／{only.ResRef}）——這個類型沒有模型可看。"
                : "目前沒有選取藍圖：按上方「瀏覽物品」或「瀏覽可放置物」，選中就會在這裡畫出模型。");
        }

        _placeHere = Btn("放置藍圖到游標落點", PlaceHere, "dm-spawn：在游標指到的地面建立藍圖", sel != null);
        _page.AddChild(_placeHere);

        Sec("給物與取物");
        var give = Grid(2);
        give.AddChild(Btn(sel is { } s2 ? $"把「{s2.Name}」給目標" : "把目前藍圖給目標",
            () =>
            {
                if (Creator.Selected is not { } s) return;
                Act(new { action = "give-item", target = _target, resref = s.ResRef });
            }, "dm-action give-item：在目標背包建立該藍圖", hasTarget && isItem));
        give.AddChild(Btn("檢視目標…", () => Examine.Examine(_target), "背包在檢視視窗裡，逐件按「Take」取走", hasTarget));
        _page.AddChild(give);
        Note("取走物品（take-item）需要物品 Id，只能從檢視視窗的背包列點「Take」，所以這裡只提供入口。");
        Note("找不到對應服務端能力（未做）：複製／複寫既有物件、修改藍圖內容、批次給物。");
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
        _page.AddChild(obj);

        Sec("Limbo");
        var top = Ui.HBox(6);
        top.AddChild(Btn("重新整理", () => Session.Request("dm-limbo", new { }), "dm-limbo"));
        _page.AddChild(top);
        _limbo = Ui.VBox(4);
        _page.AddChild(_limbo);
        Session.Request("dm-limbo", new { });

        UpdateGround();
        Note("找不到對應服務端能力（未做）：重新載入區域、切換區域晝夜環境、建立／刪除區域。");
    }

    void UpdateGround()
    {
        if (_groundLabel == null) return;
        bool has = Interaction.GroundPosition != null;
        _groundLabel.Text = has
            ? $"游標下地面：{Rendering.Convert.N(Interaction.GroundPosition!.Value)}"
            : "把游標移到地面上，才會取得落點。";
        if (_jumpMe != null) _jumpMe.Disabled = !has;
        if (_jumpAll != null) _jumpAll.Disabled = !has;
        if (_vfxGround != null) _vfxGround.Disabled = !has;
        if (_placeHere != null) _placeHere.Disabled = !has || Creator.Selected == null;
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

    void PlaceHere()
    {
        if (Interaction.GroundPosition is not { } g) return;
        Creator.SpawnAt(Rendering.Convert.N(g));
    }

    // ------------------------------------------------------------------ 時間天氣

    void BuildTime()
    {
        Sec("時刻");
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
        Note("找不到對應服務端能力（未做）：時間流速、環境光、霧與音景設定。");
    }

    // ------------------------------------------------------------------ 玩家

    void BuildPlayers()
    {
        Sec("連線玩家");
        var top = Ui.HBox(6);
        top.AddChild(Btn("重新整理", () => Session.Request("dm-players", new { }), "dm-players"));
        _page.AddChild(top);
        _players = Ui.VBox(4);
        _page.AddChild(_players);
        Session.Request("dm-players", new { });
        Note("單一玩家移動：召喚是「把他拉到城主身邊」；服務端沒有「把某人送到某座標」，全班可用「區域」的分頁。");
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
            row.AddChild(label);
            row.AddChild(Btn("前往", () => { Act(new { action = "goto", target = id }); RefreshPlayers(); }));
            row.AddChild(Btn("召喚", () => { Act(new { action = "summon", target = id }); }));
            row.AddChild(Btn(muted ? "解禁" : "禁言", () =>
            {
                Act(new { action = muted ? "unmute" : "mute", target = id });
                RefreshPlayers();
            }));
            row.AddChild(Btn("踢出", () =>
            {
                Act(new { action = "boot", target = id, reason = "被城主移出遊戲。" });
                RefreshPlayers();
            }));
            _players.AddChild(row);
        }
    }

    void RefreshPlayers() => Session.Request("dm-players", new { });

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
            row.AddChild(label);
            row.AddChild(Btn("帶回身邊", () =>
            {
                Act(new { action = "from-limbo", target = id });
                Session.Request("dm-limbo", new { });
            }));
            row.AddChild(Btn("檢視", () => Examine.Examine(id)));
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

        Note("找不到對應服務端能力（未做）：直接編輯 tag／本地變數、改外觀、複製物件。");
    }

    // ------------------------------------------------------------------ 通知

    void OnNotify(NotifyMessage m)
    {
        if (!Visible) return;
        switch (m.Kind)
        {
            case "dm-players" when _tab == "players":
                FillPlayers(JsonDocument.Parse(m.Json).RootElement.GetProperty("players"));
                break;
            case "dm-homes" when _tab == "homes":
                FillHomes(JsonDocument.Parse(m.Json).RootElement.GetProperty("homes"));
                break;
            case "dm-limbo" when _tab == "area":
                FillLimbo(JsonDocument.Parse(m.Json).RootElement.GetProperty("creatures"));
                break;
        }
    }

    // ------------------------------------------------------------------ 小工具

    void Sec(string title) => _page.AddChild(Ui.Section(title));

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

    static Button Btn(string caption, Action pressed, string? tip = null, bool enabled = true)
    {
        var b = new Button
        {
            Text = caption, FocusMode = FocusModeEnum.None, Disabled = !enabled,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        if (tip != null) b.TooltipText = tip;
        b.Pressed += pressed;
        return b;
    }

    void Ask(string title, string text, string initial, Action<int> done) =>
        Prompt.Ask(title, text, initial, v => { if (int.TryParse(v.Trim(), out var n)) done(n); });

    void Act(object payload) => Session.Request("dm-action", payload);

    static void ChatFeedback(string text) => GD.Print("[dm] " + text);
}
