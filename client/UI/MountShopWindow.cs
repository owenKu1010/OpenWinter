using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// Mounts bought, stabled and trained (W027, request 705, J2 ForkOwnedMounts; 設計-W027-坐騎購買與訓練.md; PnP only):
/// opened from the bazaar's "Mounts" button. Two pages: Buy (mount-shop → rows[{row,name,price,size,trained,resref}],
/// mount-buy {row}) and My mounts (mount-owned → mounts[{id,name,row,resref?,hp,max,tricks[],task,stabled,following,
/// training{kind,row,daysLeft}}], stableFee): follow, stable (5 sp a day, settled on retrieval), retrieve, train a trick
/// or a general purpose (mount-train {id} lists them with DC, weeks and why not; mount-train {id,kind,row}), cancel the
/// training, give a command (mount-command {id,cmd}), open its saddlebags (mount-bag {id}: the server's container window), and buy
/// its gear (mount-gear {id} → {saddle, bags, bridle, barding, options[{kind,row,name,price,canBuy,reason}]};
/// mount-gear-buy {id,kind,row}: the old piece is thrown away). Every mount is on the 3D stand, the first one looked at when
/// the page opens. Answers come as notifications of the request's name, or mount-state after a change.
/// </summary>
public partial class MountShopWindow : UiTheme.Window
{
    public sealed record ShopRow(int Row, string Name, int Price, string Size, string Trained, string ResRef);
    public sealed record Training(string Kind, int Row, int DaysLeft);
    public sealed record Owned(int Id, string Name, int Row, string ResRef, int Hp, int Max, List<string> Tricks, string Task, bool Stabled, bool Following, Training? Training);
    public sealed record Lesson(string Kind, int Row, string Name, int Dc, int Weeks, bool Can, string Why);
    public sealed record GearOption(string Kind, int Row, string Name, int Price, bool CanBuy, string Reason);
    public sealed record Gear(int Id, Dictionary<string, string> Worn, List<GearOption> Options);

    /// <summary>The four places a mount wears gear (705 補充三: records on the mount, not items), in the order shown.</summary>
    static readonly (string Kind, string Label)[] GearSlots = [("saddle", "Saddle"), ("bags", "Saddlebags"), ("bridle", "Bit and bridle"), ("barding", "Barding")];

    public static MountShopWindow? Instance { get; private set; }

    ClientSession _session = null!;
    PillTabs _tabs = null!;
    VBoxContainer _list = null!, _detail = null!;
    Label _note = null!;
    PanelContainer _standBox = null!;
    CharGen.CreaturePreview? _stand;
    List<ShopRow> _shop = [];
    List<Owned> _owned = [];
    int _stableFee;
    int _lookedShop = -1, _lookedOwned = -1;
    (int Id, List<Lesson> Lessons)? _lessons;
    Gear? _gear;

    static readonly (string Cmd, string Label)[] Commands = [("attack", "Attack"), ("follow", "Follow"), ("stay", "Stay"), ("guard", "Guard"), ("stop", "Stop")];

    public static MountShopWindow Create(ClientSession session)
    {
        var w = Create<MountShopWindow>(UiLanguage.T("Mounts"), new Vector2(920, 620), "party");
        w._session = session;
        w.MinSize = new Vector2(720, 440);
        w.MaxSize = new Vector2(1600, 1200);
        w.AddResizeHandle();
        w._tabs = new PillTabs();
        w._tabs.Add(UiLanguage.T("Buy"));
        w._tabs.Add(UiLanguage.T("My mounts"));
        w._tabs.Changed += i => w.Ask(i);
        w.Body.AddChild(w._tabs);
        w._note = Ui.Text("", Ui.TextStyle.Caption, Palette.TextMuted);
        w._note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        w.Body.AddChild(w._note);
        var split = Ui.HBox(Palette.Space3);
        split.SizeFlagsVertical = SizeFlags.ExpandFill;
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(300, 0), SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._list = Ui.VBox(Palette.Space1);
        w._list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._list);
        split.AddChild(scroll);
        var right = Ui.VBox(Palette.Space2);
        right.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        w._standBox = new PanelContainer { Name = "MountStand", CustomMinimumSize = new Vector2(0, 230) };
        right.AddChild(w._standBox);
        var detailScroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._detail = Ui.VBox(Palette.Space2);
        w._detail.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        detailScroll.AddChild(w._detail);
        right.AddChild(detailScroll);
        split.AddChild(right);
        w.Body.AddChild(split);
        w.Visible = false;
        Instance = w;
        session.NotifyReceived += w.OnNotify;
        w.TreeExiting += () => { session.NotifyReceived -= w.OnNotify; if (Instance == w) Instance = null; };
        return w;
    }

    /// <summary>The bazaar's button: the Buy page first.</summary>
    public void Open(int page = 0)
    {
        Visible = true;
        WindowStack.Activate(this);
        _tabs.Select(page);   // asks (Changed)
    }

    void Ask(int page)
    {
        _lessons = null;
        _session.Request(page == 0 ? "mount-shop" : "mount-owned", new { });
        Fill();
    }

    internal void OnNotify(NotifyMessage m)
    {
        if (m.Kind is not ("mount-shop" or "mount-owned" or "mount-state" or "mount-train" or "mount-gear")) return;
        using var doc = JsonDocument.Parse(m.Json);
        var e = doc.RootElement;
        if (e.TryGetProperty("rows", out var rows) && rows.ValueKind == JsonValueKind.Array)
            _shop = rows.EnumerateArray().Select(r => new ShopRow(I(r, "row"), S(r, "name"), I(r, "price"), S(r, "size"), S(r, "trained"), S(r, "resref"))).ToList();
        if (e.TryGetProperty("mounts", out var ms) && ms.ValueKind == JsonValueKind.Array)
        {
            _owned = ms.EnumerateArray().Select(ReadOwned).ToList();
            _stableFee = I(e, "stableFee");
        }
        // mount-train {id} without kind: what this mount may learn (tricks and purposes, with DC, weeks and why not)
        if (e.TryGetProperty("lessons", out var ls) && ls.ValueKind == JsonValueKind.Array)
            _lessons = (I(e, "id"), ls.EnumerateArray().Select(l => new Lesson(S(l, "kind"), I(l, "row"), S(l, "name"), I(l, "dc"), I(l, "weeks"), B(l, "can"), S(l, "why"))).ToList());
        // mount-gear {id}: what it wears in each place and what may be bought for it
        if (e.TryGetProperty("options", out var gs) && gs.ValueKind == JsonValueKind.Array)
        {
            var worn = GearSlots.ToDictionary(g => g.Kind, g => e.TryGetProperty(g.Kind, out var v)
                ? v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ValueKind == JsonValueKind.Object ? S(v, "name") : "" : "");
            _gear = new Gear(I(e, "id", _lookedOwned), worn, gs.EnumerateArray().Select(o => new GearOption(S(o, "kind"), I(o, "row"), S(o, "name"), I(o, "price"), B(o, "canBuy"), S(o, "reason"))).ToList());
        }
        if (S(e, "text") is { Length: > 0 } said) _note.Text = UiLanguage.T(said);
        if (m.Kind == "mount-state" && !e.TryGetProperty("mounts", out _)) _session.Request("mount-owned", new { });   // a change without the list: ask for it
        if (Visible) Fill();
    }

    static Owned ReadOwned(JsonElement o)
    {
        Training? t = o.TryGetProperty("training", out var tr) && tr.ValueKind == JsonValueKind.Object ? new Training(S(tr, "kind"), I(tr, "row", -1), I(tr, "daysLeft")) : null;
        var tricks = o.TryGetProperty("tricks", out var ts) && ts.ValueKind == JsonValueKind.Array
            ? ts.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() ?? "" : x.TryGetProperty("name", out var n) ? n.GetString() ?? "" : x.ToString()).ToList()
            : [];
        string task = o.TryGetProperty("task", out var tk) ? tk.ValueKind == JsonValueKind.String ? tk.GetString() ?? "" : tk.ValueKind == JsonValueKind.Object ? S(tk, "name") : "" : "";
        return new Owned(I(o, "id"), S(o, "name"), I(o, "row", -1), S(o, "resref"), I(o, "hp"), I(o, "max"), tricks, task, B(o, "stabled"), B(o, "following"), t);
    }

    void Fill()
    {
        foreach (var c in _list.GetChildren()) c.QueueFree();
        if (_tabs.Selected == 0) FillShop(); else FillOwned();
    }

    void FillShop()
    {
        if (_shop.Count == 0) { _list.AddChild(Ui.Text(UiLanguage.T("No mount for sale."), Ui.TextStyle.Secondary)); Clear(_detail); return; }
        foreach (var r in _shop)
        {
            var row = Row(r.Name, UiLanguage.F("{0} gp", r.Price) + " · " + Trained(r.Trained), r.Row == _lookedShop);
            row.Name = "MountShop" + r.Row;
            var pick = r;
            row.Pressed += () => { _lookedShop = pick.Row; Fill(); };
            _list.AddChild(row);
        }
        var shown = _shop.FirstOrDefault(r => r.Row == _lookedShop) ?? _shop[0];
        _lookedShop = shown.Row;
        Stand(shown.ResRef);
        Clear(_detail);
        _detail.AddChild(Ui.Text(shown.Name, Ui.TextStyle.Strong, Palette.Accent));
        _detail.AddChild(Fact("Price", UiLanguage.F("{0} gp", shown.Price)));
        if (shown.Size.Length > 0) _detail.AddChild(Fact("Size", UiLanguage.T(shown.Size)));
        _detail.AddChild(Fact("Training", Trained(shown.Trained)));
        _detail.AddChild(Ui.Primary(UiLanguage.T("Buy"), () =>
            Dialogs.Confirm(GetParent() ?? this, UiLanguage.T("Buy this mount?"), UiLanguage.F("{0} for {1} gp.", shown.Name, shown.Price), UiLanguage.T("Buy"),
                () => _session.Request("mount-buy", new { row = shown.Row }))));
    }

    void FillOwned()
    {
        if (_owned.Count == 0) { _list.AddChild(Ui.Text(UiLanguage.T("You have no mount."), Ui.TextStyle.Secondary)); Clear(_detail); Stand(""); return; }
        foreach (var o in _owned)
        {
            string state = o.Following ? UiLanguage.T("Following you") : o.Stabled ? UiLanguage.T("In the stable") : UiLanguage.T("Waiting");
            if (o.Training != null) state += " · " + UiLanguage.T("In training");
            var row = Row(o.Name, state, o.Id == _lookedOwned);
            row.Name = "MountOwned" + o.Id;
            var pick = o;
            row.Pressed += () => { _lookedOwned = pick.Id; _lessons = null; _gear = null; Fill(); };
            _list.AddChild(row);
        }
        var m = _owned.FirstOrDefault(o => o.Id == _lookedOwned) ?? _owned[0];
        _lookedOwned = m.Id;
        Stand(m.ResRef.Length > 0 ? m.ResRef : _shop.FirstOrDefault(r => r.Row == m.Row)?.ResRef ?? "");
        Clear(_detail);
        _detail.AddChild(Ui.Text(m.Name, Ui.TextStyle.Strong, Palette.Accent));
        _detail.AddChild(Fact("Hit points", $"{m.Hp} / {m.Max}"));
        _detail.AddChild(Fact("Tricks", m.Tricks.Count == 0 ? UiLanguage.T("None") : string.Join("、", m.Tricks)));
        _detail.AddChild(Fact("General purpose", m.Task.Length == 0 ? UiLanguage.T("None") : m.Task));
        if (m.Training is { } t)
        {
            string what = Lessons(m.Id).FirstOrDefault(l => l.Row == t.Row && l.Kind == t.Kind)?.Name ?? "";
            _detail.AddChild(Fact("In training", (what.Length > 0 ? what + " · " : "") + UiLanguage.F("{0} days left", t.DaysLeft)));
        }

        var acts = new HFlowContainer();
        acts.AddThemeConstantOverride("h_separation", Palette.Space2);
        if (!m.Following && !m.Stabled) acts.AddChild(Ui.Ghost(UiLanguage.T("Follow me"), () => _session.Request("mount-follow", new { id = m.Id })));
        if (!m.Stabled) acts.AddChild(Ui.Ghost(UiLanguage.T("Stable it"), () => _session.Request("mount-stable", new { id = m.Id })));
        else acts.AddChild(Ui.Ghost(_stableFee > 0 ? UiLanguage.F("Take it back ({0} gp owed)", _stableFee) : UiLanguage.T("Take it back"), () => _session.Request("mount-retrieve", new { id = m.Id })));
        acts.AddChild(Ui.Ghost(UiLanguage.T("Gear"), () => _session.Request("mount-gear", new { id = m.Id })));
        if (!m.Stabled) acts.AddChild(Ui.Ghost(UiLanguage.T("Saddlebags' load"), () => _session.Request("mount-bag", new { id = m.Id })));
        if (m.Training == null) acts.AddChild(Ui.Ghost(UiLanguage.T("Train"), () => _session.Request("mount-train", new { id = m.Id })));
        else acts.AddChild(Ui.Ghost(UiLanguage.T("Stop the training"), () =>
            Dialogs.Confirm(GetParent() ?? this, UiLanguage.T("Stop the training?"), UiLanguage.T("The time spent so far is lost."), UiLanguage.T("Stop"),
                () => _session.Request("mount-train-cancel", new { id = m.Id }), danger: true)));
        _detail.AddChild(acts);
        _detail.AddChild(Ui.Text(UiLanguage.T("Stabled mounts cost 5 sp a day, paid when you take them back."), Ui.TextStyle.Caption, Palette.TextMuted));

        if (m.Following)
        {
            _detail.AddChild(Ui.Text(UiLanguage.T("Command"), Ui.TextStyle.Strong));
            var cmds = new HFlowContainer();
            cmds.AddThemeConstantOverride("h_separation", Palette.Space1);
            foreach (var (cmd, label) in Commands)
                cmds.AddChild(Ui.Ghost(UiLanguage.T(label), () => _session.Request("mount-command", new { id = m.Id, cmd })));
            _detail.AddChild(cmds);
            _detail.AddChild(Ui.Text(UiLanguage.T("A trick it knows takes Handle Animal DC 10; one it doesn't, DC 25."), Ui.TextStyle.Caption, Palette.TextMuted));
        }

        if (_gear is { } gear && gear.Id == m.Id) FillGear(m, gear);

        if (_lessons is { } les && les.Id == m.Id && m.Training == null)
        {
            foreach (var (kind, title) in new[] { ("trick", "Tricks to learn"), ("task", "General purposes") })
            {
                var some = les.Lessons.Where(l => l.Kind == kind).ToList();
                if (some.Count == 0) continue;
                _detail.AddChild(Ui.Text(UiLanguage.T(title), Ui.TextStyle.Strong));
                foreach (var l in some) _detail.AddChild(LessonRow(m, l));
            }
        }
    }

    /// <summary>Each place: what it wears now, then what may be bought for it (greyed with the reason); buying replaces the old piece for good.</summary>
    void FillGear(Owned m, Gear gear)
    {
        _detail.AddChild(Ui.Text(UiLanguage.T("Gear"), Ui.TextStyle.Strong));
        foreach (var (kind, label) in GearSlots)
        {
            string worn = gear.Worn.GetValueOrDefault(kind, "");
            _detail.AddChild(Fact(label, worn.Length > 0 ? worn : UiLanguage.T("None")));
            foreach (var o in gear.Options.Where(o => o.Kind == kind))
            {
                var row = Ui.HBox(Palette.Space2);
                var col = Ui.VBox(0);
                col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                var name = Ui.Text("  " + o.Name + "  " + UiLanguage.F("{0} gp", o.Price), Ui.TextStyle.Body, o.CanBuy ? null : Palette.TextMuted);
                col.AddChild(name);
                if (!o.CanBuy && o.Reason.Length > 0) col.AddChild(Ui.Text("  " + UiLanguage.T(o.Reason), Ui.TextStyle.Caption, Palette.Danger));
                row.AddChild(col);
                var buy = Ui.Ghost(UiLanguage.T("Buy"), () =>
                    Dialogs.Confirm(GetParent() ?? this, UiLanguage.T("Buy this gear?"),
                        UiLanguage.F("{0} for {1} gp.", o.Name, o.Price) + (worn.Length > 0 ? "\n" + UiLanguage.F("{0} is thrown away, no refund.", worn) : ""),
                        UiLanguage.T("Buy"), () => _session.Request("mount-gear-buy", new { id = m.Id, kind = o.Kind, row = o.Row })));
                buy.Disabled = !o.CanBuy;
                row.AddChild(buy);
                _detail.AddChild(row);
            }
        }
    }

    List<Lesson> Lessons(int id) => _lessons is { } les && les.Id == id ? les.Lessons : [];

    Control LessonRow(Owned m, Lesson l)
    {
        var row = Ui.HBox(Palette.Space2);
        var col = Ui.VBox(0);
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        col.AddChild(Ui.Text(l.Name, Ui.TextStyle.Body, l.Can ? null : Palette.TextMuted));
        string facts = UiLanguage.F("DC {0}", l.Dc) + (l.Weeks > 0 ? " · " + UiLanguage.F("{0} weeks", l.Weeks) : "");
        col.AddChild(Ui.Text(facts, Ui.TextStyle.Caption, Palette.TextSecondary));
        if (!l.Can && l.Why.Length > 0) col.AddChild(Ui.Text(UiLanguage.T(l.Why), Ui.TextStyle.Caption, Palette.Danger));
        row.AddChild(col);
        var go = Ui.Primary(UiLanguage.T("Train"), () =>
            Dialogs.Confirm(GetParent() ?? this, UiLanguage.T("Start the training?"),
                UiLanguage.F("{0}: {1} weeks, Handle Animal DC {2} halfway through. A failure wastes the time.", l.Name, l.Weeks, l.Dc), UiLanguage.T("Train"),
                () => _session.Request("mount-train", new { id = m.Id, kind = l.Kind, row = l.Row })));
        go.Disabled = !l.Can;
        row.AddChild(go);
        return row;
    }

    /// <summary>The mount on the stand, alive and turnable; a mount with no look shows a horse, the frame never empty.</summary>
    void Stand(string resref)
    {
        if (_session.Content is not { } content) return;
        if (_stand == null)
        {
            _stand = new CharGen.CreaturePreview { Content = content, SizeFlagsVertical = SizeFlags.ExpandFill, TooltipText = UiLanguage.T("Drag to turn · wheel to zoom · double-click to reset") };
            _standBox.AddChild(_stand);
        }
        var look = (resref.Length > 0 ? DM.DmCreatureLook.FromUtc(content, resref) : null) ?? Horse(content);
        if (look != null) _stand.Show(look);
    }

    /// <summary>A horse's look (appearance.2da's first horse row) for a mount whose blueprint isn't installed.</summary>
    static Appearance? Horse(OpenWinter.Client.Views.ClientContent content)
    {
        var t = content.Resources.TwoDA("appearance");
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "LABEL").Contains("horse", StringComparison.OrdinalIgnoreCase)) return new Appearance { Type = r };
        return null;
    }

    static string Trained(string t) => t.ToUpperInvariant() switch
    {
        "WAR" => UiLanguage.T("Trained for war"),
        "RIDE" => UiLanguage.T("Trained for riding"),
        "" or "****" => UiLanguage.T("Untrained"),
        _ => UiLanguage.T(t),
    };

    static Button Row(string name, string sub, bool on)
    {
        var b = new Button { ToggleMode = true, ButtonPressed = on, CustomMinimumSize = new Vector2(0, 46), Alignment = HorizontalAlignment.Left, FocusMode = FocusModeEnum.None };
        var col = Ui.VBox(0);
        col.MouseFilter = MouseFilterEnum.Ignore;
        col.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        col.OffsetLeft = 10;
        col.OffsetTop = 4;
        var a = Ui.Text(name, Ui.TextStyle.Body);
        var c = Ui.Text(sub, Ui.TextStyle.Caption, Palette.TextSecondary);
        a.MouseFilter = c.MouseFilter = MouseFilterEnum.Ignore;
        col.AddChild(a);
        col.AddChild(c);
        b.AddChild(col);
        return b;
    }

    static Control Fact(string key, string value)
    {
        var row = Ui.HBox(Palette.Space2);
        var k = Ui.Text(UiLanguage.T(key), Ui.TextStyle.Body, Palette.TextSecondary);
        k.CustomMinimumSize = new Vector2(110, 0);
        row.AddChild(k);
        var v = Ui.Text(value, Ui.TextStyle.Body);
        v.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        v.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(v);
        return row;
    }

    static void Clear(Node n) { foreach (var c in n.GetChildren()) c.QueueFree(); }
    static int I(JsonElement o, string k, int otherwise = 0) => o.TryGetProperty(k, out var v) && v.TryGetInt32(out int i) ? i : otherwise;
    static string S(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static bool B(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
}
