using System.Text.Json;
using Godot;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// 外观工坊的第二批（CCOH 杂项，接口需求 459 第二批，J4）：「特效」页（加上／拿掉留在身上的视觉效果）、「刀鞘」页
/// （按武器设定装备／收起时翅膀栏换成哪个模型，远程武器没箭时另一套）、角色页底下的神祇与自动鉴定。
/// 状态都由服务端的 ccoh-misc 通知给（打开时送 ccoh-misc-list）；服务端没回就只显示一行说明。
/// </summary>
public partial class LookWindow
{
    sealed record Misc(uint Target, string Deity, HashSet<int> Vfx, int Wings, Dictionary<int, int[]> Scabbards, bool AutoIdentify);

    Misc? _misc;
    string _vfxFilter = "";
    int _vfxGroup;
    bool _supernatural = true;
    int _scabItem = -1;
    int[]? _scabEdit;
    List<(int Row, string Label, string Name)>? _effects;

    /// <summary>The server's notifications (public so development runs can hand it one).</summary>
    public void OnNotify(NotifyMessage m)
    {
        if (OnLook(m)) return;
        if (m.Kind != "ccoh-misc") return;
        using var d = JsonDocument.Parse(m.Json);
        var r = d.RootElement;
        uint target = r.TryGetProperty("target", out var t) && t.TryGetUInt32(out var tv) ? tv : m.Subject;
        if (target != _subject) return;
        var vfx = r.TryGetProperty("vfx", out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(x => x.GetInt32()).ToHashSet() : new HashSet<int>();
        var scabs = new Dictionary<int, int[]>();
        if (r.TryGetProperty("scabbards", out var sc) && sc.ValueKind == JsonValueKind.Array)
            foreach (var e in sc.EnumerateArray())
            {
                int item = e.GetProperty("baseItem").GetInt32();
                var setting = e.GetProperty("setting");
                int[] four = setting.ValueKind == JsonValueKind.Array
                    ? setting.EnumerateArray().Select(x => x.GetInt32()).ToArray()
                    : setting.GetString()!.Split(',').Select(x => int.TryParse(x, out var n) ? n : -1).ToArray();
                scabs[item] = four.Concat(Enumerable.Repeat(-1, 4)).Take(4).ToArray();
            }
        bool first = _misc == null;
        _misc = new Misc(target, r.TryGetProperty("deity", out var de) ? de.GetString() ?? "" : "", vfx,
            r.TryGetProperty("wings", out var w) ? w.GetInt32() : 0, scabs,
            r.TryGetProperty("autoIdentify", out var ai) && ai.ValueKind == JsonValueKind.True);
        // The character page keeps what is being typed; only the first answer fills it in.
        if (Visible && (_page is 2 or 3 || first)) Rebuild();
    }

    /// <summary>A caption that wraps to the width it is given (a long one would widen the window).</summary>
    static Label Note(string text)
    {
        var l = Ui.Text(text, Ui.TextStyle.Caption, Palette.TextSecondary);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        l.CustomMinimumSize = new Vector2(120, 0);
        return l;
    }

    /// <summary>The wing models that exist (wingmodel.2da rows with a label), named in Chinese where cn.tsv knows them ("wing:Label").</summary>
    List<int> WingRows(bool keep)
    {
        var t = Session.Content!.Resources.TwoDA("wingmodel");
        var rows = Enumerable.Range(0, Math.Min(t.RowCount, 1024)).Where(r => r == 0 || t.Get(r, "LABEL").Length > 0 || r == _look.Wings).ToList();
        if (keep) rows.Insert(0, -1);
        return rows;
    }

    string WingText(int v)
    {
        if (v < 0) return UiLanguage.T("Keep");
        string label = Session.Content?.Resources.TwoDA("wingmodel").Get(v, "LABEL") ?? "";
        if (label.Length == 0) return $"{v}";
        string zh = UiLanguage.T("wing:" + label);
        return zh != "wing:" + label ? zh : label;
    }

    Label NoServer() => Note("The server has not answered: these settings need a newer server.");

    // ------------------------------------------------------------------ character page: deity, auto-identify

    void BuildBodyMisc()
    {
        var group = Group("Other");
        if (_misc == null) { group.AddChild(NoServer()); return; }
        var deity = new LineEdit { Name = "LookDeity", Text = _misc.Deity, PlaceholderText = UiLanguage.T("None"), MaxLength = 64, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var set = Ui.Button("Set", () => Session.Request("deity-set", new { target = _subject, name = deity.Text.Trim() }));
        set.Name = "LookDeitySet";
        deity.TextSubmitted += _ => set.EmitSignal(BaseButton.SignalName.Pressed);
        var row = Ui.HBox(8);
        row.AddChild(deity);
        row.AddChild(set);
        group.AddChild(Labeled("Deity", row));
        if (_subject == Session.ControlledId)
        {
            var auto = new CheckBox { Name = "LookAutoIdentify", Text = UiLanguage.T("Identify items when picked up"), ButtonPressed = _misc.AutoIdentify, FocusMode = FocusModeEnum.None };
            auto.Toggled += on => Session.Request("autoident-set", new { on });
            group.AddChild(auto);
        }
    }

    // ------------------------------------------------------------------ effects

    void BuildEffects()
    {
        if (_misc == null) { _controls.AddChild(NoServer()); return; }
        var top = Group("Effects");
        top.AddChild(Note("Lasting effects stay on the body until removed here. Click one to add it, click again to remove it."));
        var bar = Ui.HBox(8);
        top.AddChild(bar);
        var search = new LineEdit { Name = "LookVfxSearch", Text = _vfxFilter, PlaceholderText = UiLanguage.T("Search"), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        bar.AddChild(search);
        var kinds = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (var k in new[] { "All", "Glowing eyes", "Lights", "Auras and glows", "Other" }) kinds.AddItem(k);
        kinds.Select(_vfxGroup);
        bar.AddChild(kinds);
        var super = new CheckBox { Text = UiLanguage.T("Supernatural"), ButtonPressed = _supernatural, FocusMode = FocusModeEnum.None, TooltipText = "Supernatural effects cannot be dispelled." };
        super.Toggled += on => _supernatural = on;
        bar.AddChild(super);
        var clear = Ui.Ghost("Remove all", () => Session.Request("vfx-clear", new { target = _subject }));
        clear.Disabled = _misc.Vfx.Count == 0;
        bar.AddChild(clear);

        var effects = Effects();
        if (_misc.Vfx.Count > 0)
        {
            var on = Group("On now");
            var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            flow.AddThemeConstantOverride("h_separation", 6);
            flow.AddThemeConstantOverride("v_separation", 6);
            on.AddChild(flow);
            foreach (var id in _misc.Vfx.Order())
            {
                string name = effects.FirstOrDefault(e => e.Row == id).Name ?? $"#{id}";
                var chip = Ui.Button($"{name}  ✕", () => Toggle(id));
                chip.TooltipText = UiLanguage.T("Remove");
                flow.AddChild(chip);
            }
        }

        var listBox = Group("Choose");
        var list = Ui.VBox(4);
        listBox.AddChild(list);
        void Fill()
        {
            foreach (var c in list.GetChildren()) { list.RemoveChild(c); c.QueueFree(); }
            var shown = effects.Where(e => InGroup(e.Label, _vfxGroup)
                && (_vfxFilter.Length == 0 || e.Name.Contains(_vfxFilter, StringComparison.OrdinalIgnoreCase) || e.Label.Contains(_vfxFilter, StringComparison.OrdinalIgnoreCase))).ToList();
            var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            grid.AddThemeConstantOverride("h_separation", 6);
            grid.AddThemeConstantOverride("v_separation", 4);
            list.AddChild(grid);
            foreach (var e in shown.Take(200))
            {
                var b = Ui.Button(e.Name, () => Toggle(e.Row));
                b.Name = $"LookVfx{e.Row}";
                b.ToggleMode = true;
                b.SetPressedNoSignal(_misc.Vfx.Contains(e.Row));
                b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                b.Alignment = HorizontalAlignment.Left;
                b.ClipText = true;
                b.TooltipText = $"{e.Name}\n{e.Label} (#{e.Row})";
                grid.AddChild(b);
            }
            if (shown.Count > 200) list.AddChild(Ui.Text(UiLanguage.F("Showing 200 of {0}; search to narrow it.", shown.Count), Ui.TextStyle.Caption, Palette.TextSecondary));
            if (shown.Count == 0) list.AddChild(Note("Nothing matches."));
        }
        search.TextChanged += t => { _vfxFilter = t.Trim(); Fill(); };
        kinds.ItemSelected += i => { _vfxGroup = (int)i; Fill(); };
        Fill();
    }

    void Toggle(int vfx) => Session.Request("vfx-toggle", new { target = _subject, vfx, supernatural = _supernatural });

    static bool InGroup(string label, int group)
    {
        bool eyes = label.Contains("EYES"), light = label.Contains("LIGHT"), aura = label.Contains("AURA") || label.Contains("GLOW");
        return group switch { 1 => eyes, 2 => light && !eyes, 3 => aura && !eyes && !light, 4 => !eyes && !light && !aura, _ => true };
    }

    /// <summary>Lasting effects (visualeffects.2da Type_FD = D; only those stay on the body), named from their labels.</summary>
    List<(int Row, string Label, string Name)> Effects()
    {
        if (_effects != null) return _effects;
        _effects = new();
        if (Session.Content is not { } content) return _effects;
        var t = content.Resources.TwoDA("visualeffects");
        for (int r = 0; r < t.RowCount; r++)
        {
            string label = t.Get(r, "Label").ToUpperInvariant();
            if (t.Get(r, "Type_FD") != "D" || label.Length == 0 || label.Contains("RESERVED")) continue;
            _effects.Add((r, label, VfxName(label)));
        }
        return _effects;
    }

    /// <summary>
    /// The effects have no names of their own, only labels (VFX_DUR_AURA_RED): the words we know are put in Chinese
    /// (cn.tsv, "vfx:WORD"), the rest stay as they are, so the list reads 光环 红 rather than VFX_DUR_AURA_RED.
    /// </summary>
    static readonly HashSet<string> Colours = new(StringComparer.Ordinal)
    {
        "BLUE", "RED", "GREEN", "YELLOW", "YEL", "WHITE", "WHT", "ORANGE", "ORG", "PURPLE", "PUR", "CYAN", "CYN", "MAGENTA", "BLACK",
        "GREY", "BROWN", "PINK", "INDIGO", "VIOLET", "GOLD", "JADE", "LIME", "ROSE", "TURQUOISE", "LAVENDER", "PALEBLUE", "PALEGREEN", "GR",
    };
    static readonly HashSet<string> Who = new(StringComparer.Ordinal) { "HUMAN", "ELF", "DWARF", "GNOME", "HALFLING", "HALFORC", "TROGLODYTE", "MALE", "FEMALE" };

    /// <summary>
    /// The effects have no names of their own, only labels: the words we know are put in Chinese (cn.tsv "vfx:WORD"), in
    /// Chinese order: colour first (LIGHT/BRIGHT/DARK before a colour shade it), then the thing, then whose eyes in brackets,
    /// then the number. VFX_DUR_GLOW_LIGHT_BLUE reads 浅蓝光晕; VFX_EYES_RED_FLAME_HUMAN_MALE reads 红火焰眼（人类男）.
    /// Words we do not know stay in English, with spaces round them.
    /// </summary>
    static string VfxName(string label)
    {
        var words = label.Split('_', StringSplitOptions.RemoveEmptyEntries).Where(w => w is not ("VFX" or "DUR" or "FNF" or "COM")).ToList();
        static string Zh(string w) { string key = "vfx:" + w, zh = UiLanguage.T(key); return zh != key ? zh : ""; }
        string shade = "", colours = "", who = "", numbers = "";
        var things = new List<string>();
        bool eyes = false;
        for (int i = 0; i < words.Count; i++)
        {
            string w = words[i];
            if (w is "LIGHT" or "BRIGHT" or "DARK" && i > 0 && i + 1 < words.Count && Colours.Contains(words[i + 1])) { shade = w switch { "LIGHT" => "浅", "BRIGHT" => "亮", _ => "深" }; continue; }
            if (Colours.Contains(w)) { colours += (Zh(w) is { Length: > 0 } c ? c : w.ToLowerInvariant()); continue; }
            if (Who.Contains(w)) { who += Zh(w); continue; }
            if (w.All(char.IsDigit)) { numbers += (numbers.Length > 0 ? " " : "") + w.TrimStart('0').PadLeft(1, '0'); continue; }
            if (w == "EYES") { eyes = true; continue; }
            things.Add(Zh(w) is { Length: > 0 } z ? z : " " + w.ToLowerInvariant() + " ");
        }
        if (eyes) things.Add(Zh("EYES"));
        string name = (shade.Length > 0 && colours.Length > 0 ? UiLanguage.IsChinese ? shade + colours : colours : colours) + string.Concat(things);
        name = System.Text.RegularExpressions.Regex.Replace(name.Trim(), " +", " ");
        if (who.Length > 0) name += $"（{who}）";
        if (numbers.Length > 0) name += " " + numbers;
        return name.Length > 0 ? name : label;
    }

    // ------------------------------------------------------------------ scabbards and quivers

    void BuildScabbards()
    {
        if (_misc == null) { _controls.AddChild(NoServer()); return; }
        var content = Session.Content!;
        var items = content.Resources.TwoDA("baseitems");
        var weapons = new List<(int Id, string Name)> { (-1, UiLanguage.T("All weapons (default)")) };
        for (int r = 0; r < items.RowCount; r++)
        {
            if (items.GetInt(r, "WeaponType", 0) <= 0) continue;
            string slots = items.Get(r, "EquipableSlots");
            int bits = slots.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && int.TryParse(slots[2..], System.Globalization.NumberStyles.HexNumber, null, out var b) ? b : 0;
            if ((bits & 0x10) == 0) continue;
            if (BaseItemName(r) is { Length: > 0 } name) weapons.Add((r, name));
        }
        if (!weapons.Any(w => w.Id == _scabItem)) _scabItem = -1;

        var pick = Group("Scabbards and quivers");
        pick.AddChild(Note("When this weapon is drawn or put away, the wing slot takes the model below (a scabbard, a quiver). Ranged weapons have a second pair for when there is no ammunition. −1 keeps what is there."));
        var list = new OptionButton { Name = "LookScabItem", FocusMode = FocusModeEnum.None };
        foreach (var (id, name) in weapons)
        {
            list.AddItem((_misc.Scabbards.ContainsKey(id) ? "● " : "") + name, id);
            if (id == _scabItem) list.Select(list.ItemCount - 1);
        }
        list.ItemSelected += i => { _scabItem = list.GetItemId((int)i); _scabEdit = null; Rebuild(); };
        pick.AddChild(Labeled("Weapon", list));

        _scabEdit ??= _misc.Scabbards.TryGetValue(_scabItem, out var have) ? (int[])have.Clone() : [-1, -1, -1, -1];
        var edit = _scabEdit;
        var values = WingRows(keep: true);
        string Text(int v) => WingText(v);
        bool ranged = _scabItem >= 0 && items.GetInt(_scabItem, "RangedWeapon", 0) > 0;
        var models = Group("Models");
        string[] labels = ["Drawn", "Put away", "Drawn, no ammunition", "Put away, no ammunition"];
        for (int i = 0; i < (ranged || _scabItem < 0 ? 4 : 2); i++)
        {
            int at = i;
            var row = Stepper(labels[i], edit[i], values, v => { edit[at] = v; _look.Wings = v < 0 ? _original.Wings : v; ShowLook(); }, Text);
            models.AddChild(row);
        }
        var buttons = Ui.HBox(8);
        buttons.Alignment = BoxContainer.AlignmentMode.End;
        models.AddChild(buttons);
        var clear = Ui.Ghost("Clear this weapon", () =>
        {
            Session.Request("scabbard-set", new { target = _subject, baseItem = _scabItem, onEquip = -1, onUnequip = -1, noAmmoEquip = -1, noAmmoUnequip = -1, clear = true });
            _scabEdit = null;
        });
        clear.Disabled = !_misc.Scabbards.ContainsKey(_scabItem);
        buttons.AddChild(clear);
        var save = Ui.Primary("Save for this weapon", () =>
        {
            Session.Request("scabbard-set", new { target = _subject, baseItem = _scabItem, onEquip = edit[0], onUnequip = edit[1], noAmmoEquip = edit[2], noAmmoUnequip = edit[3], clear = false });
            _look.Wings = _original.Wings;
            _scabEdit = null;
        });
        save.Name = "LookScabSave";
        buttons.AddChild(save);

        if (_misc.Scabbards.Count > 0)
        {
            var now = Group("Set now");
            foreach (var (id, four) in _misc.Scabbards.OrderBy(k => k.Key))
            {
                string name = weapons.FirstOrDefault(w => w.Id == id).Name ?? $"#{id}";
                now.AddChild(Ui.Text(UiLanguage.F("{0}: drawn {1}, put away {2}", name, Text(four[0]), Text(four[1]))
                    + (four[2] >= 0 || four[3] >= 0 ? UiLanguage.F("; no ammunition {0} / {1}", Text(four[2]), Text(four[3])) : ""), Ui.TextStyle.Caption));
            }
        }
    }
}
