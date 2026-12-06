using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.Gameplay.Logic;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// The graft panel (server: OpenWinter.Game.Players.ForkGraftPanel, request 234): a ledger of the grafts the player's
/// creature could make for a body, each with what it costs (hit points given up, gold, experience, hours of work) and why
/// it cannot be started now, and the grafts the body already bears, which can be taken out. The work under way and its
/// buttons are also rows of the status channel (the class panel's "Grafts" group); the panel repeats them at the top.
/// Opened by a script (OW_GraftPanel → "graft-panel") or from the class panel's Grafts group.
/// </summary>
public partial class GraftWindow : UiTheme.Window
{
    public const string PanelKind = "graft-panel", OffersKind = "graft-offers", ResultKind = "graft-result";

    /// <summary>The panel of this client (the action bar's button and the radial menu's "Graft for them" open it).</summary>
    public static GraftWindow? Instance { get; private set; }
    /// <summary>The creature the player drives can make at least one kind of graft, or has a spare at hand (hud self.canGraft, request 334).</summary>
    public static bool CanGraft { get; private set; }
    public static event Action? CanGraftChanged;

    ClientSession _session = null!;
    uint _bearer;
    GraftOffers _data = GraftOffers.Empty;
    bool _onlyReady;
    CheckBox _only = null!;
    Label _who = null!, _note = null!;
    VBoxContainer _purse = null!;
    GraftBodyChart _chart = null!;
    VBoxContainer _job = null!;
    VBoxContainer _list = null!;

    public static GraftWindow Create(ClientSession session)
    {
        var w = Create<GraftWindow>(UiLanguage.T("Grafts"), new Vector2(780, 620), "heal");
        w._session = session;
        w.MinSize = new Vector2(620, 420);
        w.MaxSize = new Vector2(1400, 1400);
        w.AddResizeHandle();

        // Left page: the anatomy chart, what its marks mean, and the maker's purse.
        var columns = Ui.HBox(Palette.Space5);
        columns.SizeFlagsVertical = SizeFlags.ExpandFill;
        w.Body.AddChild(columns);
        var left = Ui.VBox(Palette.Space2);
        left.CustomMinimumSize = new Vector2(190, 0);
        columns.AddChild(left);
        w._chart = new GraftBodyChart { SizeFlagsVertical = SizeFlags.ExpandFill };
        left.AddChild(w._chart);
        left.AddChild(Legend(Palette.Flesh, true, "Bears a graft"));
        left.AddChild(Legend(new Color("c8643a"), false, "Where the graft pointed at goes"));
        left.AddChild(new Divider { Color = Palette.AccentDim, Fade = Divider.FadeMode.Both, CustomMinimumSize = new Vector2(0, 1) });
        w._purse = Ui.VBox(Palette.Space1);
        left.AddChild(w._purse);
        columns.AddChild(new ColorRect { Color = Palette.AccentDim with { A = 0.45f }, CustomMinimumSize = new Vector2(1, 0), MouseFilter = MouseFilterEnum.Ignore });

        // Right page: whose body, the work under way, the ledger.
        var right = Ui.VBox(Palette.Space2);
        right.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        columns.AddChild(right);
        w._who = Ui.Text("", Ui.TextStyle.Heading);
        right.AddChild(w._who);
        w._job = Ui.VBox(Palette.Space2);
        right.AddChild(w._job);
        w._only = new CheckBox { Text = UiLanguage.T("Only what can be started now"), FocusMode = FocusModeEnum.None };
        w._only.Toggled += on => { w._onlyReady = on; w.Rebuild(); };
        right.AddChild(w._only);

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._list = Ui.VBox(Palette.Space2);
        w._list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        w._list.MouseExited += () => w._chart.Point("");
        scroll.AddChild(w._list);
        right.AddChild(scroll);

        w._note = Ui.Text("", Ui.TextStyle.Body);
        w._note.AutowrapMode = ClassPanelWindow.Wrap;
        w._note.Visible = false;
        right.AddChild(w._note);

        session.NotifyReceived += w.OnNotify;
        w.TreeExiting += () => { session.NotifyReceived -= w.OnNotify; if (Instance == w) Instance = null; };
        Instance = w;
        return w;
    }

    /// <summary>Opens the panel on a body (0 or the player's own creature: itself) and asks what can be made for it.</summary>
    public void Open(uint bearer)
    {
        _bearer = bearer == 0 ? _session.ControlledId : bearer;
        _grafter = 0;
        _shop = null;
        _workshops = false;
        _note.Visible = false;
        Ask();
        if (Position == Vector2.Zero) Position = ((GetViewportRect().Size - Size) / 2).Floor();
        Visible = true;
        MoveToFront();
    }

    /// <summary>The act of the button the class panel's Grafts group gets; handled here, never sent to the server.</summary>
    public const string OpenAct = "graft-open-panel";

    /// <summary>The status rows with a button that opens this panel added to the Grafts group, when that group is there.</summary>
    public static IReadOnlyList<StatusEntry> WithOpenRow(IReadOnlyList<StatusEntry> rows)
    {
        if (!rows.Any(r => r.Group == "graft")) return rows;
        var name = rows.First(r => r.Group == "graft").GroupName;
        return [.. rows, new StatusEntry { Id = "graft/open", Group = "graft", GroupName = name, Kind = 4, Title = "Open the graft panel", Act = OpenAct }];
    }

    public void ShowOnlyReady(bool on) => _only.ButtonPressed = on;

    /// <summary>Rings a place on the chart as pointing at a graft would (for the screenshot run).</summary>
    public void PointAt(string slot) => _chart.Point(slot);

    /// <summary>Made-up offers for the screenshot run (--capture-graft): no fork_graft rows ship with the engine yet.</summary>
    public static GraftOffers Sample(bool empty = false) => empty
        ? GraftOffers.Empty with { Gold = 120 }
        : new GraftOffers(0, 4200, 1500, false, -1, false,
        [
            new(1, "DARKSIGHT_EYES", "", "ILLITHID", "EYES", 0, 12000, 960, 960, 192, 1, -1, 0, true),
            new(5, "CHITIN_PLATING", "Chitin Plating", "SILTHILAR", "SKIN", 0, 0, 0, 0, 8, 1, -1, 18, true),
            new(2, "INKSAC", "Inksac", "ABOLETH", "BELLY", 0, 4500, 360, 360, 72, -3, -1, 0, false),
            new(7, "SILTHILAR_HEART", "Silthilar Heart", "SILTHILAR", "HEART", 0, 45500, 3640, 0, 728, -13, 168, 0, true),
            new(9, "EXTENDED_LEGS", "Extended Legs", "SILTHILAR", "LEGS", 0, 45500, 3640, 1500, 728, -7, -1, 0, true),
            new(21, "MIGHTY_ARMS", "Mighty Arms", "CONSTRUCT", "ARMS", 0, 9000, 720, 720, 144, 1, -1, 0, true),
            new(22, "HEART_OF_STEEL", "Heart of Steel", "CONSTRUCT", "HEART", 4, 16000, 1280, 0, 256, -3, -1, 0, true),
        ],
        [
            new(4, "FLEXIBLE_SPINE", "Flexible Spine", "BACK", 0, 0, "YUAN-TI"),
            new(8, "AMPHIBIOUS_SKIN", "Amphibious Skin", "SKIN", 0, 36, "ABOLETH"),
            new(23, "HEAVY_LEGS", "Heavy Legs", "LEGS", 2, 0, "CONSTRUCT"),
        ]);

    void Ask()
    {
        if (_grafter != 0) _session.Request(ShopOffersKind, new { grafter = _grafter, bearer = _bearer });
        else _session.Request(OffersKind, new { bearer = _bearer });
    }

    void OnNotify(OpenWinter.Net.NotifyMessage m)
    {
        if (m.Kind == "hud")
        {
            if (m.Subject != _session.ControlledId) return;
            using var hud = JsonDocument.Parse(m.Json);
            bool can = hud.RootElement.TryGetProperty("self", out var self) && self.TryGetProperty("canGraft", out var cg) && cg.ValueKind == JsonValueKind.True;
            if (can != CanGraft) { CanGraft = can; CanGraftChanged?.Invoke(); }
            return;
        }
        if (m.Kind is ShopPanelKind or ShopOffersKind) { OnShopNotify(m); return; }
        if (m.Kind == ShopsKind) { using var shops = JsonDocument.Parse(m.Json); ReceiveShops(ParseShops(shops.RootElement)); return; }
        if (m.Kind is not (PanelKind or OffersKind or ResultKind)) return;
        using var doc = JsonDocument.Parse(m.Json);
        var d = doc.RootElement;
        switch (m.Kind)
        {
            case PanelKind:
                Open(d.TryGetProperty("bearer", out var b) && b.ValueKind == JsonValueKind.Number ? b.GetUInt32() : 0);
                break;
            case OffersKind:
                Receive(GraftOffers.Parse(d));
                break;
            case ResultKind when _grafter != 0 || (d.TryGetProperty("op", out var shopOp) && shopOp.GetString() == "refund"):
                ShopResult(d);
                break;
            case ResultKind:
                int code = d.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt32() : 0;
                string op = d.TryGetProperty("op", out var o) ? o.GetString() ?? "" : "";
                Say(code == GraftOffers.Ok ? UiLanguage.T(GraftOffers.Done(op)) : Reason(code, -1), code == GraftOffers.Ok ? Palette.Success : Palette.Danger);
                if (Visible) Ask();
                break;
        }
    }

    /// <summary>Shows what the server sent (also used by the screenshot run with made-up offers).</summary>
    public void Receive(GraftOffers data)
    {
        _data = data;
        _bearer = data.Bearer != 0 ? data.Bearer : _bearer;
        Rebuild();
    }

    void Say(string text, Color color)
    {
        _note.Text = text;
        _note.AddThemeColorOverride("font_color", color);
        _note.Visible = text.Length > 0;
    }

    string Reason(int code, int missingSpell)
    {
        if (_grafter != 0 && ShopReason(code) is { Length: > 0 } shop) return UiLanguage.T(shop);
        string key = GraftOffers.Reason(code);
        if (code != -13) return UiLanguage.T(key);
        string spell = missingSpell >= 0 ? SpellName(missingSpell) : "";
        return UiLanguage.F(key, spell);
    }

    string SpellName(int spell)
    {
        var res = _session.Content?.Resources;
        if (res == null) return spell.ToString();
        string strref = res.TwoDA("spells").Get(spell, "Name");
        return uint.TryParse(strref, out uint s) && res.TlkString(s) is { Length: > 0 } name ? name : res.TwoDA("spells").Get(spell, "Label");
    }

    string BodyName()
    {
        if (_bearer == 0 || _bearer == _session.ControlledId) return UiLanguage.T("Yourself");
        return _session.Objects.TryGetValue(_bearer, out var v) && v.DisplayName.Length > 0 ? v.DisplayName : UiLanguage.T("Someone nearby");
    }

    /// <summary>A graft's name in the player's language: its Name (or Label) key, or that label read as words.</summary>
    static string GraftName(string name, string label)
    {
        string shown = "";
        foreach (var key in GraftOffers.NameKeys(name.Length > 0 ? name : label))
        {
            string t = UiLanguage.T(key);
            if (t != key) return t;
            shown = key;   // untranslated: the last key, as words, reads better than a label
        }
        return shown;
    }

    /// <summary>A place on the body in the player's language: by the chart's place when it knows it, else the Slot as written.</summary>
    static string SlotName(string slot) =>
        GraftOffers.SpotKey(GraftOffers.SpotOf(slot)) is { Length: > 0 } key ? UiLanguage.T(key) : UiLanguage.T(slot);

    static string KindName(string kind) =>
        GraftOffers.KindKey(kind) is { Length: > 0 } key ? UiLanguage.T(key) : UiLanguage.T(kind);

    void Rebuild()
    {
        if (_workshops) { BuildWorkshops(); return; }
        _only.Visible = true;
        _who.Text = _shop is { } who ? UiLanguage.F("Grafter: {0}", who.Name) + "   ·   " + UiLanguage.F("Grafting for: {0}", BodyName()) : UiLanguage.F("Grafting for: {0}", BodyName());
        _chart.Point("");
        foreach (var child in _purse.GetChildren()) { _purse.RemoveChild(child); child.QueueFree(); }
        _purse.AddChild(Stat("gold", Palette.Accent, UiLanguage.F("Gold {0}", _data.Gold), "The gold you carry"));
        if (_data.Pool > 0) _purse.AddChild(Stat("levelup", Palette.Xp, UiLanguage.F("Graft pool {0}", _data.Pool),
            "Experience set aside for grafts: spent first (at most half of the cost when grafting someone else)"));
        _chart.SetWorn(_data.WornGrafts.Select(g => g.Slot));

        foreach (var child in _job.GetChildren()) { _job.RemoveChild(child); child.QueueFree(); }
        _job.Visible = _data.Job >= 0;
        if (_shop != null) ShopJob();
        else if (_data.Job >= 0)
        {
            string what = GraftName(_data.Offers.FirstOrDefault(o => o.Graft == _data.Job)?.Name ?? _data.WornGrafts.FirstOrDefault(g => g.Graft == _data.Job)?.Name ?? "", $"#{_data.Job}");
            var line = Ui.Text(UiLanguage.F(_data.Removal ? "Under way: taking out {0}" : "Under way: making {0}", what), Ui.TextStyle.Body, Palette.Warning);
            line.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            line.AutowrapMode = ClassPanelWindow.Wrap;
            _job.AddChild(line);
            var buttons = Ui.HBox(Palette.Space2);
            _job.AddChild(buttons);
            buttons.AddChild(Ui.Button(UiLanguage.T("Sit down to the work"), () => Act("graft-resume", "graft/job/resume")));
            buttons.AddChild(Ui.Button(UiLanguage.T("Pass the time"), () => Act("graft-skip", "graft/job/skip")));
            buttons.AddChild(Ui.Ghost(UiLanguage.T("Give up the work"), () => Dialogs.Confirm(this, UiLanguage.T("Give up the work"),
                UiLanguage.T("What was paid is lost."), UiLanguage.T("Give up the work"), () => Act("graft-cancel", "graft/job/cancel"), danger: true)));
        }

        foreach (var child in _list.GetChildren()) { _list.RemoveChild(child); child.QueueFree(); }

        _list.AddChild(GroupHeader(UiLanguage.T("Grafts this body bears"), _data.WornGrafts.Count));
        if (_data.WornGrafts.Count == 0) _list.AddChild(Muted(UiLanguage.T("This body bears no grafts.")));
        foreach (var g in _data.WornGrafts) _list.AddChild(WornRow(g));

        var offers = _onlyReady ? _data.Offers.Where(o => o.Ready).ToList() : _data.Offers.ToList();
        _list.AddChild(GroupHeader(_shop is { } shop ? UiLanguage.F("Grafts {0} can make for you", shop.Name) : UiLanguage.T("Grafts you can make"), offers.Count));
        if (_shop != null && _data.Offers.Count == 0)
            _list.AddChild(Muted(UiLanguage.T("This grafter offers no grafts.")));
        else if (_data.Offers.Count == 0)
            _list.AddChild(Muted(UiLanguage.T("You know no grafts. Grafts you learn to make, and spare ones you have taken out, appear here.")));
        else if (offers.Count == 0)
            _list.AddChild(Muted(UiLanguage.T("Nothing can be started now. Clear the box above to see why.")));
        foreach (var o in offers) _list.AddChild(OfferRow(o));
    }

    /// <summary>A part of the ledger: the display face at a readable size, how many, and a hairline after it (as the class panel's group heading).</summary>
    static Control GroupHeader(string title, int count)
    {
        var row = Ui.HBox(10);
        row.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(Ui.Text(title, Ui.TextStyle.Heading, null, 16));
        var n = Ui.Text(count.ToString(), Ui.TextStyle.Caption, Palette.TextMuted);
        n.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(n);
        row.AddChild(new Divider { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, Fade = Divider.FadeMode.End, Color = Palette.LineStrong });
        return Ui.Pad(row, 0, Palette.Space2, 0, 0);
    }

    /// <summary>A line of the chart's key: a flesh mark or a gold ring, and what it means.</summary>
    static Control Legend(Color color, bool filled, string text)
    {
        var row = Ui.HBox(Palette.Space2);
        var mark = new Control { CustomMinimumSize = new Vector2(14, 14), MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        mark.Draw += () =>
        {
            if (filled) mark.DrawCircle(new Vector2(7, 7), 5, color);
            else mark.DrawArc(new Vector2(7, 7), 5.5f, 0, Mathf.Tau, 24, color, 2, true);
        };
        row.AddChild(mark);
        var l = Ui.Text(UiLanguage.T(text), Ui.TextStyle.Small, Palette.TextSecondary);
        l.AutowrapMode = ClassPanelWindow.Wrap;
        l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        l.CustomMinimumSize = new Vector2(166, 0);   // a wrapping label needs a width, or it grows a line per character
        row.AddChild(l);
        return row;
    }

    /// <summary>An icon and a number, with what it is on the pointer.</summary>
    static HBoxContainer Stat(string icon, Color tint, string text, string tip)
    {
        var row = Ui.HBox(6);
        row.TooltipText = UiLanguage.T(tip);
        row.MouseFilter = MouseFilterEnum.Pass;
        var i = Icons.Rect(icon, 16, tint);
        i.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(i);
        row.AddChild(Ui.Text(text, Ui.TextStyle.Body, Palette.Text));
        return row;
    }

    /// <summary>One cost of a graft: icon, number, and on the pointer what it is.</summary>
    static HBoxContainer Chip(string icon, Color tint, string text, string tip, bool dim)
    {
        var row = Ui.HBox(4);
        row.TooltipText = tip;
        row.MouseFilter = MouseFilterEnum.Pass;
        var i = Icons.Rect(icon, 14, dim ? tint with { A = 0.55f } : tint);
        i.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(i);
        row.AddChild(Ui.Text(text, Ui.TextStyle.Small, dim ? Palette.TextSecondary : Palette.Text));
        return row;
    }

    void Act(string act, string id) => _session.Request("status-act", new { act, id, arg = _data.Job });

    static Label Muted(string text)
    {
        var l = Ui.Text(text, Ui.TextStyle.Secondary, Palette.TextMuted);
        l.AutowrapMode = ClassPanelWindow.Wrap;
        l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return l;
    }

    static Label Line(string text, Color color, Ui.TextStyle style = Ui.TextStyle.Small)
    {
        var l = Ui.Text(text, style, color);
        l.AutowrapMode = ClassPanelWindow.Wrap;
        l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return l;
    }

    /// <summary>The name, then where on the body it sits (the panel's one accent) and its kind.</summary>
    static HBoxContainer TitleLine(string name, string slot, string kind, bool dim = false)
    {
        var line = Ui.HBox(Palette.Space2);
        // A size up: the bold UI face has no Chinese, so a Chinese name falls back to the regular weight.
        line.AddChild(Ui.Text(name, Ui.TextStyle.Strong, dim ? Palette.TextSecondary : Palette.AccentBright, 17));
        if (slot.Length > 0) line.AddChild(ItemTooltip.Tag(SlotName(slot), Palette.Flesh));
        if (kind.Length > 0)
        {
            var k = Ui.Text(KindName(kind), Ui.TextStyle.Caption, GraftArt.Of(kind).Main with { A = dim ? 0.6f : 0.95f });
            k.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            line.AddChild(k);
        }
        return line;
    }

    Control WornRow(GraftOffers.Worn g)
    {
        var theme = GraftArt.Of(g.Kind);
        var card = GraftArt.Card(theme, false);
        var row = Ui.HBox(Palette.Space3);
        row.MouseFilter = MouseFilterEnum.Pass;
        card.AddChild(row);
        row.AddChild(new GraftArt.Emblem(theme, false, 40));
        var text = Ui.VBox(2);
        text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        text.AddChild(TitleLine(GraftName(g.Name, g.Label), g.Slot, g.Kind));
        if (g.HitPoints > 0) text.AddChild(Line(UiLanguage.F("{0} hit points given up", g.HitPoints), Palette.TextSecondary));
        if (g.WitherLeft > 0) text.AddChild(Line(UiLanguage.F("Drops off in {0} hours", g.WitherLeft), Palette.Warning));
        row.AddChild(text);
        if (_shop != null)
        {
            if (ShopRemoveButton(g) is { } paid) row.AddChild(paid);
            card.MouseEntered += () => _chart.Point(g.Slot, itsOwn: true);
            return card;
        }
        var remove = Ui.Ghost(UiLanguage.T("Take out"), () => Dialogs.Confirm(this, UiLanguage.T("Take out"),
            UiLanguage.F("Taking out {0} is 8 hours of work at one sitting.", GraftName(g.Name, g.Label)), UiLanguage.T("Take out"),
            () => _session.Request("graft-remove", new { bearer = _bearer, graft = g.Graft })));
        remove.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        remove.Disabled = _data.Job >= 0;
        if (remove.Disabled) remove.TooltipText = UiLanguage.T(GraftOffers.Reason(-9));
        row.AddChild(remove);
        card.MouseEntered += () => _chart.Point(g.Slot, itsOwn: true);
        return card;
    }

    /// <summary>What a graft costs, as words (for the confirmation).</summary>
    static string Cost(GraftOffers.Offer o)
    {
        var parts = new List<string>();
        if (o.HitPoints > 0) parts.Add(UiLanguage.F("{0} hit points given up", o.HitPoints));
        if (o.Spare > 0) parts.Add(UiLanguage.T("No gold or experience: a spare at hand"));
        else
        {
            parts.Add(UiLanguage.F("{0} gold", o.Gold));
            if (o.Xp > 0) parts.Add(o.FromPool > 0 ? UiLanguage.F("{0} experience ({1} from the graft pool)", o.Xp, o.FromPool) : UiLanguage.F("{0} experience", o.Xp));
        }
        if (o.Hours > 0) parts.Add(UiLanguage.F("{0} hours of work", o.Hours));
        return string.Join("  ·  ", parts);
    }

    /// <summary>What a graft costs, as a row of icons and numbers.</summary>
    static HFlowContainer CostChips(GraftOffers.Offer o)
    {
        bool dim = !o.Ready;
        var flow = new HFlowContainer { MouseFilter = MouseFilterEnum.Pass, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        flow.AddThemeConstantOverride("h_separation", Palette.Space4);
        flow.AddThemeConstantOverride("v_separation", 2);
        if (o.HitPoints > 0) flow.AddChild(Chip("heart", Palette.Health, $"−{o.HitPoints}", UiLanguage.F("{0} hit points given up", o.HitPoints), dim));
        if (o.Spare > 0) flow.AddChild(Chip("bag", Palette.Info, UiLanguage.T("Spare at hand"), UiLanguage.T("No gold or experience: a spare at hand"), dim));
        else
        {
            flow.AddChild(Chip("gold", Palette.Accent, $"{o.Gold}", UiLanguage.F("{0} gold", o.Gold), dim));
            if (o.Xp > 0) flow.AddChild(Chip("levelup", Palette.Xp, o.FromPool > 0 ? UiLanguage.F("{0} (pool {1})", o.Xp, o.FromPool) : $"{o.Xp}",
                o.FromPool > 0 ? UiLanguage.F("{0} experience ({1} from the graft pool)", o.Xp, o.FromPool) : UiLanguage.F("{0} experience", o.Xp), dim));
        }
        if (o.Hours > 0) flow.AddChild(Chip("hourglass", Palette.TextSecondary, UiLanguage.F("{0} h", o.Hours), UiLanguage.F("{0} hours of work", o.Hours), dim));
        return flow;
    }

    Control OfferRow(GraftOffers.Offer o)
    {
        var theme = GraftArt.Of(o.Kind);
        var card = GraftArt.Card(theme, !o.Ready);
        var row = Ui.HBox(Palette.Space3);
        row.MouseFilter = MouseFilterEnum.Pass;
        card.AddChild(row);
        row.AddChild(new GraftArt.Emblem(theme, !o.Ready));
        var text = Ui.VBox(2);
        text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        string name = GraftName(o.Name, o.Label);
        text.AddChild(TitleLine(name, o.Slot, o.Kind, !o.Ready));
        text.AddChild(CostChips(o));
        if (o.Spare > 0) text.AddChild(Line(UiLanguage.F("The spare lives {0} more hours", o.Spare), Palette.Info));
        if (!o.Suits) text.AddChild(Line(UiLanguage.T("This body is not one it is meant for: it will drop off after some days."), Palette.Warning));
        if (!o.Ready) text.AddChild(Line(Reason(o.Code, o.MissingSpell), Palette.Danger));
        row.AddChild(text);
        if (_shop != null)
        {
            row.AddChild(ShopCommissionButton(o, name));
            card.MouseEntered += () => _chart.Point(o.Slot);
            return card;
        }
        var start = Ui.Primary(UiLanguage.T("Begin"), () => Dialogs.Confirm(this, UiLanguage.F("Make {0}?", name),
            Cost(o), UiLanguage.T("Begin"), () => _session.Request("graft-begin", new { bearer = _bearer, graft = o.Graft })));
        start.CustomMinimumSize = new Vector2(96, 40);
        start.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        start.Disabled = !o.Ready;
        row.AddChild(start);
        card.MouseEntered += () => _chart.Point(o.Slot);
        return card;
    }
}
