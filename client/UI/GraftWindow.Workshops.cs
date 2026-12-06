using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay.Logic;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// 移植工坊（需求 468，S；服务端 J）：冒险者手册的「移植工坊」卡打开这一页——不用在地图上找移植师，手册里列出各家移植师，
/// 点一位就进 465 的委托模式。问 graft-shops {}，回通知 graft-shops {shops:[{shop, name, kinds:[类别标签], count,
/// job:{graft, label, name, hoursLeft, hoursAll} 或 null}]}（job＝玩家在这家正在做的委托）；点一位送 graft-shop-open {shop, bearer}，
/// 服务端照 465 发 graft-shop-panel {grafter, bearer} 开委托面板。接受者可选自己或身边的同伴（服务端看 10 米）。
/// 同一个面板（工作流 §19），只多这一页；rules-info 带 graftShops: true 才出手册的卡。
/// </summary>
public partial class GraftWindow
{
    public const string ShopsKind = "graft-shops";

    /// <summary>The party members besides the player's creature (the host sets it): who else a graft can be made for.</summary>
    public static Func<IEnumerable<(uint Id, string Name)>>? Party;

    /// <summary>One workshop of the handbook: its kinds, how many grafts it makes, and the player's commission there.</summary>
    public sealed record Workshop(string Shop, string Name, IReadOnlyList<string> Kinds, int Count, Workshop.Work? Job)
    {
        public sealed record Work(int Graft, string Label, string Name, int HoursLeft, int HoursAll, bool Removal = false, bool Working = true);
    }

    bool _workshops;
    List<Workshop> _shops = [];

    /// <summary>Opens the list of workshops (the handbook's card) and asks the server for it.</summary>
    public void OpenWorkshops()
    {
        _workshops = true;
        _grafter = 0;
        _shop = null;
        if (_bearer == 0) _bearer = _session.ControlledId;
        _note.Visible = false;
        _session.Request(ShopsKind, new { });
        Rebuild();
        if (Position == Vector2.Zero) Position = ((GetViewportRect().Size - Size) / 2).Floor();
        Visible = true;
        MoveToFront();
    }

    /// <summary>The graft-shops notify as workshops.</summary>
    public static List<Workshop> ParseShops(JsonElement d)
    {
        var list = new List<Workshop>();
        if (!d.TryGetProperty("shops", out var shops) || shops.ValueKind != JsonValueKind.Array) return list;
        foreach (var s in shops.EnumerateArray())
        {
            var kinds = new List<string>();
            if (s.TryGetProperty("kinds", out var k) && k.ValueKind == JsonValueKind.Array)
                foreach (var x in k.EnumerateArray()) if (x.ValueKind == JsonValueKind.String) kinds.Add(x.GetString() ?? "");
            Workshop.Work? job = s.TryGetProperty("job", out var j) && j.ValueKind == JsonValueKind.Object
                ? new Workshop.Work(N(j, "graft", -1), T(j, "label"), T(j, "name"), N(j, "hoursLeft"), N(j, "hoursAll"), B(j, "removal"),
                    !(j.TryGetProperty("working", out var wk) && wk.ValueKind == JsonValueKind.False)) : null;
            // fork_graftshop's Shop: a label (a number only from an older draft)
            string shop = s.TryGetProperty("shop", out var sv) ? sv.ValueKind == JsonValueKind.String ? sv.GetString() ?? "" : sv.ToString() : "";
            list.Add(new Workshop(shop, T(s, "name").Length > 0 ? T(s, "name") : shop, kinds, N(s, "count"), job));
        }
        return list;
    }

    /// <summary>Shows the workshops (also used by the screenshot run with made-up ones).</summary>
    public void ReceiveShops(List<Workshop> shops)
    {
        _shops = shops;
        if (_workshops && Visible) Rebuild();
    }

    void BuildWorkshops()
    {
        _only.Visible = false;
        _who.Text = UiLanguage.T("Graft Workshop");
        _chart.Point("");
        _chart.SetWorn([]);
        foreach (var child in _purse.GetChildren()) { _purse.RemoveChild(child); child.QueueFree(); }
        foreach (var child in _job.GetChildren()) { _job.RemoveChild(child); child.QueueFree(); }
        _job.Visible = true;

        // Whose body: the player, or one of the party (the server takes them when they are near).
        var party = Party?.Invoke().ToList() ?? [];
        var row = Ui.HBox(Palette.Space2);
        var l = Ui.Text(UiLanguage.T("Who it is for"), Ui.TextStyle.Body);
        l.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(l);
        var who = new OptionButton { Name = "GraftShopBearer", FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var ids = new List<uint> { _session.ControlledId };
        who.AddItem(UiLanguage.T("Yourself"));
        foreach (var (id, name) in party) { ids.Add(id); who.AddItem(name); }
        who.Selected = Math.Max(0, ids.IndexOf(_bearer));
        who.ItemSelected += i => _bearer = ids[(int)i];
        who.Disabled = ids.Count == 1;
        if (party.Count > 0) who.TooltipText = UiLanguage.T("A companion has to be near you (within 10 m) when the work begins.");
        row.AddChild(who);
        _job.AddChild(row);

        foreach (var child in _list.GetChildren()) { _list.RemoveChild(child); child.QueueFree(); }
        _list.AddChild(GroupHeader(UiLanguage.T("Choose a grafter"), _shops.Count));
        if (_shops.Count == 0) _list.AddChild(Muted(UiLanguage.T("Asking which grafters take commissions…")));
        foreach (var s in _shops) _list.AddChild(WorkshopRow(s));
    }

    Control WorkshopRow(Workshop s)
    {
        var theme = GraftArt.Of(s.Kinds.FirstOrDefault() ?? "");
        var card = GraftArt.Card(theme, false);
        var row = Ui.HBox(Palette.Space3);
        row.MouseFilter = MouseFilterEnum.Pass;
        card.AddChild(row);
        row.AddChild(new GraftArt.Emblem(theme, false));
        var text = Ui.VBox(2);
        text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        text.AddChild(Ui.Text(s.Name, Ui.TextStyle.Strong, Palette.AccentBright, 17));
        if (s.Kinds.Count > 0)
        {
            var kinds = new HFlowContainer { MouseFilter = MouseFilterEnum.Pass };
            kinds.AddThemeConstantOverride("h_separation", Palette.Space3);
            foreach (var k in s.Kinds) kinds.AddChild(Ui.Text(KindName(k), Ui.TextStyle.Caption, GraftArt.Of(k).Main));
            text.AddChild(kinds);
        }
        if (s.Count > 0) text.AddChild(Line(UiLanguage.F("Makes {0} kinds of graft", s.Count), Palette.TextSecondary));
        if (s.Job is { } job)
        {
            int all = Math.Max(1, job.HoursAll), done = Math.Max(0, job.HoursAll - job.HoursLeft);
            string what = GraftName(job.Name, job.Label);
            text.AddChild(Line(job.Removal ? UiLanguage.F("{0} is taking out {1}: {2} of {3} hours.", s.Name, what, done, all)
                : UiLanguage.F("{0} is working on your commission", s.Name) + "  ·  " + what, Palette.Warning));
            text.AddChild(Line(UiLanguage.F("{0} of {1} hours", done, all) + (job.Working ? "" : "  ·  " + UiLanguage.T("stopped")), Palette.TextSecondary));
            var bar = new Bar { Fill = Palette.Warning.Darkened(0.3f), FillTop = Palette.Warning, ShowTrail = false, ShowText = false, Radius = 4, CustomMinimumSize = new Vector2(0, 6) };
            bar.Set(done, all);
            text.AddChild(bar);
        }
        row.AddChild(text);
        var open = Ui.Primary(UiLanguage.T("Visit"), () => _session.Request("graft-shop-open", new { shop = s.Shop, bearer = _bearer }));
        open.Name = $"GraftShop_{s.Shop}";
        open.CustomMinimumSize = new Vector2(96, 40);
        open.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(open);
        return card;
    }
}
