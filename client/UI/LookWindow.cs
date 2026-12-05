using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.CharGen;
using OpenWinter.Client.Views;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// 外观工坊（CCOH 原生化第一批，设计见 專案資料/設計-C-CCOH原生化.md）：改自己（之后是佣兵、同伴）的外观与身上装备的样式、颜色，
/// 中间的 3D 预览即时跟着变，按「确定」才送给服务端（接口需求 459：look-body、look-item）。
/// 「角色」页：头、体型、翅膀、尾巴、18 个身体部件、肤发纹身颜色、缩放。「装备」页：选一件穿着的装备，
/// 盔甲 18 部件加长袍、武器上中下三段、头盔盾牌披风的模型号，与 6 种材质颜色。
/// 服务端接口还没有之前不从 HUD 开（工作流 §21），只由 --verify-look 打开。
/// </summary>
public partial class LookWindow : Control
{
    public required ClientSession Session;

    PanelContainer _panel = null!;
    VBoxContainer _controls = null!;
    PreviewStage _stage = null!;
    OptionButton _target = null!;
    Button[] _pages = [];
    Appearance _original = new(), _look = new();
    uint _subject;
    int _page;   // 0 character, 1 equipment, 2 effects, 3 scabbards and quivers
    int _item = -1;
    int _colourChannel, _itemChannel;
    HashSet<string>? _models;

    /// <summary>Body parts in Appearance.BodyParts order (CreatureFactory.BodyPartFields), with their part-model names.</summary>
    static readonly (string Part, string Label)[] BodyParts =
    {
        ("head", "Head"), ("neck", "Neck (body)"), ("chest", "Chest"), ("pelvis", "Pelvis"), ("belt", "Belt"),
        ("shor", "Right shoulder"), ("shol", "Left shoulder"), ("bicepr", "Right bicep"), ("bicepl", "Left bicep"),
        ("forer", "Right forearm"), ("forel", "Left forearm"), ("handr", "Right hand"), ("handl", "Left hand"),
        ("legr", "Right thigh"), ("legl", "Left thigh"), ("shinr", "Right shin"), ("shinl", "Left shin"),
        ("footr", "Right foot"), ("footl", "Left foot"),
    };

    static readonly string[] SkinNames = { "Skin", "Hair", "Tattoo 1", "Tattoo 2" };
    static readonly string[] SkinPalettes = { "pal_skin01", "pal_hair01", "pal_tattoo01", "pal_tattoo01" };
    static readonly string[] ItemNames = { "Cloth 1", "Cloth 2", "Leather 1", "Leather 2", "Metal 1", "Metal 2" };
    static readonly string[] ItemPalettes = { "pal_cloth01", "pal_cloth01", "pal_leath01", "pal_leath01", "pal_armor01", "pal_armor02" };

    public override void _Ready()
    {
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = GameTheme.Theme;
        _panel = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -500, OffsetRight = 500, OffsetTop = -310, OffsetBottom = 310,
        };
        _panel.AddThemeStyleboxOverride("panel", CraftArt.Window());
        AddChild(_panel);
        var root = Ui.VBox(10);
        _panel.AddChild(Ui.Pad(root, 18, 14, 18, 14));

        // Title, the creature being changed, the two pages.
        var head = Ui.HBox(12);
        root.AddChild(head);
        head.AddChild(Ui.Text("Appearance workshop", Ui.TextStyle.Title));
        head.AddChild(Ui.Spacer());
        head.AddChild(Ui.Text("Who", Ui.TextStyle.Caption, Palette.TextSecondary));
        _target = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(180, 0), TooltipText = "Whose appearance to change" };
        _target.ItemSelected += i => Load((uint)_target.GetItemId((int)i));
        head.AddChild(_target);
        string[] names = ["Character", "Equipment", "Effects", "Scabbards"], ids = ["LookPageBody", "LookPageGear", "LookPageEffects", "LookPageScabbards"];
        _pages = new Button[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            int page = i;
            _pages[i] = Ui.Button(names[i], () => Page(page));
            _pages[i].Name = ids[i];
            _pages[i].ToggleMode = true;
            head.AddChild(_pages[i]);
        }
        _pages[3].TooltipText = "Scabbards and quivers";
        Session.NotifyReceived += OnNotify;

        var body = Ui.HBox(14);
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        root.AddChild(body);
        _stage = PreviewStage.Create(Session.Content, zoomButtons: true);
        _stage.CustomMinimumSize = new Vector2(340, 0);
        _stage.SizeFlagsVertical = SizeFlags.ExpandFill;
        body.AddChild(_stage);
        var scroll = new ScrollContainer { Name = "LookControls", SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        body.AddChild(scroll);
        _controls = Ui.VBox(12);
        _controls.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(Ui.Pad(_controls, 0, 0, 12, 0));
        ((MarginContainer)_controls.GetParent()).SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var foot = Ui.HBox(10);
        foot.Alignment = BoxContainer.AlignmentMode.End;
        root.AddChild(foot);
        foot.AddChild(Ui.Text("Changes show here first; nothing is changed until you confirm.", Ui.TextStyle.Caption, Palette.TextSecondary));
        foot.AddChild(Ui.Spacer());
        var reset = Ui.Ghost("Undo changes", Reset);
        reset.Name = "LookReset";
        foot.AddChild(reset);
        var cancel = Ui.Button("Cancel", () => Visible = false);
        cancel.Name = "LookCancel";
        foot.AddChild(cancel);
        var ok = Ui.Primary("OK", Confirm);
        ok.Name = "LookConfirm";
        foot.AddChild(ok);
    }

    /// <summary>Opens on the controlled creature (later: a henchman or companion picked from the list).</summary>
    public void Open()
    {
        _target.Clear();
        if (Session.Controlled is CreatureView me) _target.AddItem(me.DisplayName.Length > 0 ? me.DisplayName : UiLanguage.T("Yourself"), (int)Session.ControlledId);
        Load(Session.ControlledId);
        Visible = true;
        Ui.AnimateIn(_panel);
    }

    void Load(uint id)
    {
        _subject = id;
        var who = Session.Objects.TryGetValue(id, out var o) ? o as CreatureView : null;
        _original = Copy(who?.CurrentAppearance ?? new Appearance());
        _look = Copy(_original);
        _item = _look.Equipment.Count > 0 ? 0 : -1;
        _misc = null;
        Session.Request("ccoh-misc-list", new { target = id });
        Page(_page);
    }

    void Page(int page)
    {
        _page = page;
        _stage.Preview.Zoom = 0;
        for (int i = 0; i < _pages.Length; i++) _pages[i].SetPressedNoSignal(i == page);
        Rebuild();
    }

    void Reset() { _look = Copy(_original); Rebuild(); }

    public override void _ExitTree() => Session.NotifyReceived -= OnNotify;

    /// <summary>Sends the changes (interface request 459). Only what differs from the original goes.</summary>
    void Confirm()
    {
        var a = _look;
        if (!Same(a, _original, gear: false))
            Session.Request("look-body", new
            {
                target = _subject, head = (int)(a.BodyParts.Length > 0 ? a.BodyParts[0] : 1), pheno = (int)a.Phenotype, wings = a.Wings, tail = a.Tail,
                parts = a.BodyParts.Select(p => (int)p).ToArray(), colors = a.Colors.Select(c => (int)c).ToArray(), scale = a.Scale,
            });
        for (int i = 0; i < a.Equipment.Count && i < _original.Equipment.Count; i++)
        {
            var (now, was) = (a.Equipment[i], _original.Equipment[i]);
            if (now.ModelParts.SequenceEqual(was.ModelParts) && now.Colors.SequenceEqual(was.Colors) && now.ArmorParts.SequenceEqual(was.ArmorParts)) continue;
            Session.Request("look-item", new
            {
                target = _subject, slot = now.Slot,
                parts = now.ModelParts.Select(p => (int)p).ToArray(), colors = now.Colors.Select(c => (int)c).ToArray(),
                armorParts = now.ArmorParts.Select(p => (int)p).ToArray(),
            });
        }
        _original = Copy(a);
        Visible = false;
    }

    static bool Same(Appearance x, Appearance y, bool gear) =>
        x.Phenotype == y.Phenotype && x.Wings == y.Wings && x.Tail == y.Tail && Math.Abs(x.Scale - y.Scale) < 0.001f
        && x.BodyParts.SequenceEqual(y.BodyParts) && x.Colors.SequenceEqual(y.Colors);

    static Appearance Copy(Appearance a)
    {
        var w = new MessageWriter(default);
        a.Write(w);
        var r = new MessageReader(w.ToArray());
        return Appearance.Read(r);
    }

    void Rebuild()
    {
        foreach (var c in _controls.GetChildren()) { _controls.RemoveChild(c); c.QueueFree(); }
        switch (_page)
        {
            case 1: BuildGear(); break;
            case 2: BuildEffects(); break;
            case 3: BuildScabbards(); break;
            default: BuildBody(); break;
        }
        ShowLook();
    }

    void ShowLook()
    {
        _stage.Preview.Content ??= Session.Content;
        _stage.Preview.Show(Copy(_look));
    }

    // ------------------------------------------------------------------ the character page

    void BuildBody()
    {
        var a = _look;
        if (a.BodyParts.Length < BodyParts.Length) a.BodyParts = a.BodyParts.Concat(Enumerable.Repeat((ushort)1, BodyParts.Length - a.BodyParts.Length)).ToArray();
        if (a.Colors.Length < 4) a.Colors = a.Colors.Concat(new byte[4 - a.Colors.Length]).ToArray();
        if (!PartBased())
        {
            _controls.AddChild(Ui.Text("This creature is one whole model: only its scale can change.", Ui.TextStyle.Caption, Palette.TextSecondary));
            BuildScale(Group("Head and body"));
            BuildBodyMisc();
            return;
        }
        var group = Group("Head and body");
        var grid = Grid(group);
        grid.AddChild(Stepper("Head", a.BodyParts[0], PartNumbers("head", zero: false), v => { a.BodyParts[0] = (ushort)v; _stage.Preview.Zoom = 1; Changed(); }));
        var phenos = Phenotypes();
        if (phenos.Count > 1)
        {
            var pheno = new OptionButton { FocusMode = FocusModeEnum.None, TooltipText = "Body type" };
            foreach (var (id, name) in phenos) { pheno.AddItem(name, id); if (id == a.Phenotype) pheno.Select(pheno.ItemCount - 1); }
            pheno.ItemSelected += i => { a.Phenotype = (byte)pheno.GetItemId((int)i); _stage.Preview.Zoom = 0; Rebuild(); };
            grid.AddChild(Labeled("Body type", pheno));
        }
        int wings = Rows("wingmodel"), tails = Rows("tailmodel");
        if (wings > 1) grid.AddChild(Stepper("Wings", a.Wings, WingRows(keep: false), v => { a.Wings = v; Changed(); }, WingText));
        if (tails > 1) grid.AddChild(Stepper("Tail", a.Tail, Enumerable.Range(0, Math.Min(tails, 256)).ToList(), v => { a.Tail = v; Changed(); }));
        BuildScale(group);

        var parts = Group("Body parts");
        parts.AddChild(Ui.Text("Armour covers most of these in play.", Ui.TextStyle.Caption, Palette.TextSecondary));
        var pgrid = Grid(parts);
        for (int i = 1; i < BodyParts.Length; i++)
        {
            int at = i;
            pgrid.AddChild(Stepper(BodyParts[i].Label, a.BodyParts[i], PartNumbers(BodyParts[i].Part, zero: false), v => { a.BodyParts[at] = (ushort)v; Changed(); }));
        }

        var colours = Group("Colours");
        var picker = ColourPicker.Create(Session.Content, SkinNames, SkinPalettes, a.Colors.Select(c => (int)c).ToArray(),
            (ch, v) => { a.Colors[ch] = (byte)v; _colourChannel = ch; ShowLook(); }, _colourChannel);
        picker.ChannelChanged = ch => { _colourChannel = ch; _stage.Preview.Zoom = ch == 1 ? 1 : 0; };
        colours.AddChild(picker);
        BuildBodyMisc();
    }

    void BuildScale(VBoxContainer into)
    {
        var a = _look;
        var slider = new HSlider { MinValue = 0.5, MaxValue = 1.5, Step = 0.01, Value = a.Scale, CustomMinimumSize = new Vector2(220, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var shown = Ui.Text($"{a.Scale:0.00}", Ui.TextStyle.Body);
        slider.ValueChanged += v => { a.Scale = (float)v; shown.Text = $"{v:0.00}"; ShowLook(); };
        var row = Ui.HBox(8);
        row.AddChild(slider);
        row.AddChild(shown);
        into.AddChild(Labeled("Scale", row));
    }

    // ------------------------------------------------------------------ the equipment page

    void BuildGear()
    {
        var a = _look;
        if (a.Equipment.Count == 0)
        {
            _controls.AddChild(Ui.Text("Nothing worn shows on the body.", Ui.TextStyle.Body, Palette.TextSecondary));
            return;
        }
        // Only what shows on the body: helmet, armour, cloak and the two hands (the creature's own skin and claws do not).
        var shown = Enumerable.Range(0, a.Equipment.Count).Where(i => a.Equipment[i].Slot is 0x1 or 0x2 or 0x10 or 0x20 or 0x40).ToList();
        if (shown.Count == 0)
        {
            _controls.AddChild(Ui.Text("Nothing worn shows on the body.", Ui.TextStyle.Body, Palette.TextSecondary));
            return;
        }
        var pick = Group("Item");
        var list = new OptionButton { Name = "LookItem", FocusMode = FocusModeEnum.None };
        foreach (var i in shown) list.AddItem(SlotName(a.Equipment[i]), i);
        if (!shown.Contains(_item)) _item = shown[0];
        list.Select(shown.IndexOf(_item));
        list.ItemSelected += i => { _item = list.GetItemId((int)i); _itemChannel = 0; Rebuild(); };
        pick.AddChild(list);

        var item = a.Equipment[_item];
        if (item.Colors.Length < 6) item.Colors = item.Colors.Concat(new byte[6 - item.Colors.Length]).ToArray();
        var items = Session.Content!.Resources.TwoDA("baseitems");
        string cls = items.Get(item.BaseItem, "ItemClass").ToLowerInvariant();
        int type = items.GetInt(item.BaseItem, "ModelType");
        var shape = Group("Shape");
        var grid = Grid(shape);
        if (item.Slot == 0x2)
        {
            if (item.ArmorParts.Length < 20) item.ArmorParts = item.ArmorParts.Concat(new ushort[20 - item.ArmorParts.Length]).ToArray();
            shape.AddChild(Ui.Text("Part 0 leaves the body's own part showing.", Ui.TextStyle.Caption, Palette.TextSecondary));
            for (int i = 1; i < BodyParts.Length; i++)
            {
                int at = i;
                grid.AddChild(Stepper(BodyParts[i].Label, item.ArmorParts[i], PartNumbers(BodyParts[i].Part, zero: true), v => { item.ArmorParts[at] = (ushort)v; Changed(); }));
            }
            grid.AddChild(Stepper("Robe", item.ArmorParts[19], PartNumbers("robe", zero: true), v => { item.ArmorParts[19] = (ushort)v; Changed(); }));
        }
        else
        {
            if (item.ModelParts.Length < 3) item.ModelParts = item.ModelParts.Concat(Enumerable.Repeat((ushort)1, 3 - item.ModelParts.Length)).ToArray();
            if (type == 2)
                foreach (var (piece, label, at) in new[] { ("t", "Top", 2), ("m", "Middle", 1), ("b", "Bottom", 0) })
                    grid.AddChild(Stepper(label, item.ModelParts[at], Numbered($"{cls}_{piece}_", item.ModelParts[at]), v => { item.ModelParts[at] = (ushort)v; Changed(); }));
            else
            {
                var numbers = item.Slot == 0x40 ? PartNumbers("cloak_", zero: false) : Numbered($"{cls}_", item.ModelParts[0]);
                grid.AddChild(Stepper("Model", item.ModelParts[0], numbers, v => { item.ModelParts[0] = (ushort)v; Changed(); }));
            }
        }

        // Only armour, cloaks and layered models (helmets) take the six material colours; weapons and shields are not dyed.
        if (item.Slot is not (0x2 or 0x40) && type != 1) return;
        var colours = Group("Colours");
        var picker = ColourPicker.Create(Session.Content, ItemNames, ItemPalettes, item.Colors.Select(c => (int)c).ToArray(),
            (ch, v) => { item.Colors[ch] = (byte)v; _itemChannel = ch; ShowLook(); }, _itemChannel);
        picker.ChannelChanged = ch => _itemChannel = ch;
        colours.AddChild(picker);
    }

    string SlotName(ItemVisual item)
    {
        string slot = item.Slot switch
        {
            0x1 => UiLanguage.T("Helmet"), 0x2 => UiLanguage.T("Armour"), 0x40 => UiLanguage.T("Cloak"),
            0x10 => UiLanguage.T("Right hand"), 0x20 => UiLanguage.T("Left hand"), _ => UiLanguage.T("Item"),
        };
        string name = BaseItemName(item.BaseItem);
        return name.Length == 0 || name == slot ? slot : $"{slot} · {name}";
    }

    string BaseItemName(int baseItem)
    {
        if (Session.Content is not { } content) return "";
        int strref = content.Resources.TwoDA("baseitems").GetInt(baseItem, "Name", -1);
        return strref >= 0 && content.Resources.Talk?.Get((uint)strref) is { Length: > 0 } n ? n : "";
    }

    // ------------------------------------------------------------------ models on hand

    void Changed() => ShowLook();

    HashSet<string> Models() => _models ??= Session.Content?.Resources.All(OpenWinter.Aurora.Resources.ResType.Mdl).Select(k => k.ResRef.ToLowerInvariant()).ToHashSet() ?? new();

    bool PartBased() => Session.Content?.Resources.TwoDA("appearance").Get(_look.Type, "MODELTYPE").StartsWith("P", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Part models are p{gender}{race}{phenotype}_{part}NNN (PartBasedBuilder); a phenotype without its own falls back to 0.</summary>
    string PartPrefix(string part)
    {
        string own = $"{BasePrefix()}{_look.Phenotype}_{part}";
        return Models().Any(m => m.StartsWith(own)) ? own : $"{BasePrefix()}0_{part}";
    }

    string BasePrefix()
    {
        var appearance = Session.Content!.Resources.TwoDA("appearance");
        return $"p{OpenWinter.Game.Rules.ForkRaceLooks.PartGender(appearance, _look.Type, _look.Gender)}{appearance.Get(_look.Type, "RACE").ToLowerInvariant()}";
    }

    List<int> PartNumbers(string part, bool zero)
    {
        var list = Numbered(PartPrefix(part), -1);
        if (part == "head") list = OpenWinter.Game.Rules.ForkRaceLooks.Heads(Session.Content!.Resources.TwoDA(OpenWinter.Game.Rules.ForkRaceLooks.Table), RaceOf(), _look.Gender, list);
        if (zero && !list.Contains(0)) list.Insert(0, 0);
        return list.Count > 0 ? list : new List<int> { 1 };
    }

    int RaceOf() => Session.Content?.Resources.TwoDA("racialtypes").Find("Appearance", _look.Type.ToString()) ?? -1;

    /// <summary>The numbers NNN with a model prefixNNN, plus the one worn now.</summary>
    List<int> Numbered(string prefix, int current)
    {
        var list = Models().Where(m => m.StartsWith(prefix) && m.Length == prefix.Length + 3 && int.TryParse(m[prefix.Length..], out _))
            .Select(m => int.Parse(m[prefix.Length..])).ToHashSet();
        if (current >= 0) list.Add(current);
        return list.Order().ToList();
    }

    List<(int Id, string Name)> Phenotypes()
    {
        var t = Session.Content!.Resources.TwoDA("phenotype");
        var talk = Session.Content.Resources.Talk;
        var list = new List<(int, string)>();
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.IsEmpty(r, "Label")) continue;
            // Only body types this race has a skeleton for (p{gender}{race}{phenotype}), and the one worn now.
            if (r != _look.Phenotype && !Models().Contains(BasePrefix() + r)) continue;
            int strref = t.GetInt(r, "Name", -1);
            list.Add((r, strref >= 0 && talk?.Get((uint)strref) is { Length: > 0 } n ? n : t.Get(r, "Label")));
        }
        return list;
    }

    int Rows(string table) => Session.Content?.Resources.TwoDA(table).RowCount ?? 0;

    // ------------------------------------------------------------------ small pieces

    VBoxContainer Group(string title)
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", Styles.Card(12));
        var v = Ui.VBox(8);
        card.AddChild(v);
        v.AddChild(Ui.Section(title));
        _controls.AddChild(card);
        return v;
    }

    static GridContainer Grid(VBoxContainer into)
    {
        var g = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        g.AddThemeConstantOverride("h_separation", 18);
        g.AddThemeConstantOverride("v_separation", 8);
        into.AddChild(g);
        return g;
    }

    static HBoxContainer Labeled(string label, Control c)
    {
        var row = Ui.HBox(8);
        var l = Ui.Text(label, Ui.TextStyle.Caption, Palette.TextSecondary);
        l.CustomMinimumSize = new Vector2(78, 0);
        l.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(l);
        c.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(c);
        return row;
    }

    /// <summary>‹ value › with "n of m": the chargen stepper, in place (the change shows at once).</summary>
    static HBoxContainer Stepper(string label, int value, List<int> values, Action<int> set, Func<int, string>? text = null)
    {
        text ??= v => $"{v}";
        int idx = Math.Max(0, values.IndexOf(value));
        var box = Ui.HBox(6);
        var shown = Ui.Text(text(value), Ui.TextStyle.Body);
        shown.CustomMinimumSize = new Vector2(36, 0);
        shown.HorizontalAlignment = HorizontalAlignment.Center;
        shown.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var count = Ui.Text("", Ui.TextStyle.Caption, Palette.TextSecondary);
        count.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        void Step(int by)
        {
            idx = (idx + by + values.Count) % values.Count;
            shown.Text = text(values[idx]);
            count.Text = UiLanguage.F("{0} of {1}", idx + 1, values.Count);
            set(values[idx]);
        }
        count.Text = UiLanguage.F("{0} of {1}", idx + 1, values.Count);
        var prev = Ui.Button("‹", () => Step(-1));
        var next = Ui.Button("›", () => Step(1));
        prev.TooltipText = "Previous";
        next.TooltipText = "Next";
        box.AddChild(prev);
        box.AddChild(shown);
        box.AddChild(next);
        box.AddChild(count);
        return Labeled(label, box);
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Visible && e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { Visible = false; GetViewport().SetInputAsHandled(); }
    }
}
