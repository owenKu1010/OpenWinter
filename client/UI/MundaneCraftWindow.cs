using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// 手艺制作窗（U 线，取代 PRC8「制造物品」里的普通物品）：照 3.5 PHB「制作」技能做普通武器、护甲、盾牌。
/// 问 mcraft-open {}，服务端回 mcraft {gold, takesTime, classic, items[], materials[], jobs[]}；选一件后问 mcraft-quote
/// {baseItem, material, masterwork, hurry}，回 mcraft-quote {price, rawGold, dc, masterworkGold, masterworkDc, rank, weeks, instant, problems[]}；
/// 「开始制作」送 mcraft-start（同参数），收 mcraft。做不了的写原因、按钮变灰。价格、检定、周数都由服务端算（MundaneCraft）。
/// </summary>
public partial class MundaneCraftWindow : UiTheme.Window
{
    public const string Kind = "mcraft", QuoteKind = "mcraft-quote";
    public static MundaneCraftWindow? Instance { get; private set; }

    ClientSession _session = null!;
    VBoxContainer _list = null!, _side = null!;
    JsonElement _data;
    bool _has;
    string _key = "";
    string _material = "";
    bool _masterwork, _hurry;
    JsonElement _quote;
    bool _hasQuote;

    public static void Watch(ClientSession session) => session.NotifyReceived += m =>
    {
        if (Instance == null || !IsInstanceValid(Instance)) return;
        if (m.Kind == Kind) Instance.TakeList(m);
        else if (m.Kind == QuoteKind) Instance.TakeQuote(m);
    };

    public static void Show(Node host, ClientSession session)
    {
        if (Instance == null || !IsInstanceValid(Instance))
        {
            var w = Create<MundaneCraftWindow>(UiLanguage.T("Craft an item"), new Vector2(760, 560), "cog");
            w._session = session;
            w.MinSize = new Vector2(600, 360);
            w.AddResizeHandle();
            w.Build();
            w.TreeExiting += () => { if (Instance == w) Instance = null; };
            Instance = w;
            host.AddChild(w);
        }
        var me = Instance!;
        session.Request("mcraft-open", new { });
        if (me.Position == Vector2.Zero) me.Position = ((me.GetViewportRect().Size - me.Size) / 2).Floor();
        me.Visible = true;
        WindowStack.Activate(me);
    }

    void Build()
    {
        var row = Ui.HBox(12);
        row.SizeFlagsVertical = SizeFlags.ExpandFill;
        Body.AddChild(row);
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(300, 0), SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _list = Ui.VBox(Palette.Space1);
        _list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(_list);
        row.AddChild(scroll);
        var sideScroll = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _side = Ui.VBox(Palette.Space2);
        _side.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        sideScroll.AddChild(_side);
        row.AddChild(sideScroll);
        Rebuild();
    }

    static string Str(JsonElement d, string n) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static int Int(JsonElement d, string n) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : 0;
    static bool Bool(JsonElement d, string n) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;

    void TakeList(NotifyMessage m)
    {
        _data = JsonDocument.Parse(m.Json).RootElement.Clone();
        _has = true;
        Rebuild();
        if (_key.Length > 0) AskQuote();
    }

    void TakeQuote(NotifyMessage m)
    {
        _quote = JsonDocument.Parse(m.Json).RootElement.Clone();
        _hasQuote = Str(_quote, "key") == _key;
        RebuildSide();
    }

    void AskQuote() => _session.Request("mcraft-quote", new { key = _key, material = _material, masterwork = _masterwork, hurry = _hurry });

    static string PartName(string part) => part switch { "armor" => UiLanguage.T("Armor"), "shield" => UiLanguage.T("Shields"), "alchemical" => UiLanguage.T("Alchemical items"), _ => UiLanguage.T("Weapons") };

    void Rebuild()
    {
        if (!IsInstanceValid(_list)) return;
        foreach (var c in _list.GetChildren()) { _list.RemoveChild(c); c.QueueFree(); }
        if (!_has) { _list.AddChild(Ui.Text(UiLanguage.T("Asking…"), Ui.TextStyle.Body, Palette.TextMuted)); RebuildSide(); return; }
        var items = _data.GetProperty("items").EnumerateArray().ToList();
        if (items.Count == 0) _list.AddChild(Ui.Text(UiLanguage.T("This module has no plain item to make."), Ui.TextStyle.Body, Palette.TextMuted));
        foreach (var group in items.GroupBy(i => Str(i, "part")))
        {
            _list.AddChild(Ui.Text(PartName(group.Key), Ui.TextStyle.Strong, Palette.Accent));
            foreach (var it in group)
            {
                string key = Str(it, "key");
                var b = Ui.Button($"{Str(it, "name")}  ·  {Int(it, "price")}", () => { _key = key; _hasQuote = false; AskQuote(); RebuildSide(); });
                b.Name = $"McraftItem{key}";
                b.Alignment = HorizontalAlignment.Left;
                b.ClipText = true;
                b.Disabled = key == _key;
                b.TooltipText = UiLanguage.F("DC {0} · {1}: {2}", Int(it, "dc"), UiLanguage.T(Str(it, "skillName")), Int(it, "rank"));
                _list.AddChild(b);
            }
        }
        RebuildSide();
    }

    void RebuildSide()
    {
        if (!IsInstanceValid(_side)) return;
        foreach (var c in _side.GetChildren()) { _side.RemoveChild(c); c.QueueFree(); }
        if (!_has) return;
        bool takesTime = Bool(_data, "takesTime"), classic = Bool(_data, "classic");
        _side.AddChild(Ui.Stat(UiLanguage.T("Gold"), $"{Int(_data, "gold")}", Palette.Accent));
        var hint = Ui.Text(UiLanguage.T(takesTime
            ? "Ordinary items are made with the Craft skill: a check each week adds its result times the DC in silver until the price is reached. The raw materials cost a third of the price."
            : "Ordinary items are made with the Craft skill: one check at the DC. The raw materials cost a third of the price."), Ui.TextStyle.Caption, Palette.TextMuted);
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _side.AddChild(hint);
        if (_key.Length == 0)
        {
            _side.AddChild(Ui.Text(UiLanguage.T("Pick an item on the left."), Ui.TextStyle.Body, Palette.TextSecondary));
        }
        else
        {
            string name = _data.GetProperty("items").EnumerateArray().Where(i => Str(i, "key") == _key).Select(i => Str(i, "name")).FirstOrDefault() ?? "";
            _side.AddChild(Ui.Section(name));
            bool alch = _key.StartsWith("alch:");
            var mw = new CheckBox { Name = "McraftMasterwork", Text = UiLanguage.T("Masterwork"), ButtonPressed = _masterwork, FocusMode = FocusModeEnum.None };
            mw.Toggled += on => { _masterwork = on; _hasQuote = false; AskQuote(); };
            if (!alch) _side.AddChild(mw);
            if (takesTime)
            {
                var hurry = new CheckBox { Name = "McraftHurry", Text = UiLanguage.T("Hurry (DC +10)"), ButtonPressed = _hurry, FocusMode = FocusModeEnum.None };
                hurry.Toggled += on => { _hurry = on; _hasQuote = false; AskQuote(); };
                _side.AddChild(hurry);
            }
            var pickLabel = Ui.Text(UiLanguage.T("Material"), Ui.TextStyle.Caption, Palette.TextSecondary);
            var pick = new OptionButton { Name = "McraftMaterial", FocusMode = FocusModeEnum.None };
            pick.AddItem(UiLanguage.T("Ordinary"));
            var keys = new List<string> { "" };
            foreach (var m in _data.GetProperty("materials").EnumerateArray()) { pick.AddItem(UiLanguage.T(Str(m, "name"))); keys.Add(Str(m, "key")); }
            pick.Selected = Math.Max(0, keys.IndexOf(_material));
            pick.ItemSelected += i => { _material = keys[(int)i]; _hasQuote = false; AskQuote(); };
            pick.Disabled = classic;
            if (!alch) { _side.AddChild(pickLabel); _side.AddChild(pick); }
            if (_hasQuote) QuoteLines(takesTime);
            else _side.AddChild(Ui.Text(UiLanguage.T("Asking…"), Ui.TextStyle.Caption, Palette.TextMuted));
        }
        var jobs = _data.GetProperty("jobs").EnumerateArray().ToList();
        if (jobs.Count > 0)
        {
            _side.AddChild(Ui.Section(UiLanguage.T("Work in progress")));
            foreach (var j in jobs)
            {
                string part = Int(j, "component") == 1 ? UiLanguage.T("Masterwork part") : UiLanguage.T("The item");
                var t = Ui.Text($"{Str(j, "name")} · {part} · {Int(j, "progress") / 10}/{Int(j, "price") / 10} {UiLanguage.T("gp worth")}", Ui.TextStyle.Caption, Palette.TextSecondary);
                t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                _side.AddChild(t);
            }
        }
    }

    void QuoteLines(bool takesTime)
    {
        _side.AddChild(Ui.Stat(UiLanguage.T("Price"), $"{Int(_quote, "price") + Int(_quote, "masterworkGold")}"));
        _side.AddChild(Ui.Stat(UiLanguage.T("Raw materials (paid now)"), $"{Int(_quote, "rawGold")}", Palette.Accent));
        _side.AddChild(Ui.Stat(UiLanguage.T("Craft check DC"), Int(_quote, "masterworkDc") > 0 ? $"{Int(_quote, "dc")} / {Int(_quote, "masterworkDc")}" : $"{Int(_quote, "dc")}"));
        _side.AddChild(Ui.Stat(UiLanguage.T("Your skill"), $"{Int(_quote, "rank")}"));
        if (takesTime && !Bool(_quote, "instant")) _side.AddChild(Ui.Stat(UiLanguage.T("Weeks (average)"), $"{Int(_quote, "weeks")}"));
        var problems = _quote.GetProperty("problems").EnumerateArray().Select(p => p.GetString() ?? "").ToList();
        foreach (var p in problems)
        {
            var t = Ui.Text(CraftWindow.Problem(p), Ui.TextStyle.Caption, Palette.Danger);
            t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _side.AddChild(t);
        }
        var go = Ui.Primary(UiLanguage.T("Start work"), () => { _session.Request("mcraft-start", new { key = _key, material = _material, masterwork = _masterwork, hurry = _hurry }); });
        go.Name = "McraftStart";
        go.Disabled = problems.Count > 0;
        _side.AddChild(go);
    }
}
