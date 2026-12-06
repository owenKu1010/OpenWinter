using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay.Logic;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// 委托模式（需求 465，J6，FORK_API 90）：请移植师收钱代做。移植师的对话发通知 graft-shop-panel {grafter, bearer}，
/// 面板问 graft-shop-offers {grafter, bearer}，回通知 graft-shop-offers {grafter, name, bearer, gold, job, removal, hoursLeft,
/// hoursAll, mine, working, offers:[{graft,label,name,kind,slot,hp,price,hours,code,suits}], worn:[{graft,label,name,slot,hp,removePrice}]}。
/// 按钮：graft-commission（委托制作）、graft-shop-remove（拆除，付 removePrice）、graft-shop-cancel（取消，退没做的部分）、
/// graft-shop-resume（请移植师坐下续做）、graft-shop-wait（等待）；都回 graft-result {op, graft, code, gold}，
/// 放太久自动退款是 op refund {gold, grafter}。玩家付市价、不付经验；移植师要在 10 米内。
/// 同一个面板：身体图、钱包、清单照旧，只换按钮、标题和进行中的工作。
/// </summary>
public partial class GraftWindow
{
    public const string ShopPanelKind = "graft-shop-panel", ShopOffersKind = "graft-shop-offers";

    /// <summary>What the commission mode adds to the offers: the grafter, the work's progress, and what each worn graft costs to take out.</summary>
    public sealed record Shop(uint Grafter, string Name, bool Mine, bool Working, int HoursLeft, int HoursAll, IReadOnlyDictionary<int, int> RemovePrice);

    uint _grafter;
    Shop? _shop;

    /// <summary>Opens the panel in commission mode: <paramref name="grafter"/> makes grafts for <paramref name="bearer"/> (0: the player).</summary>
    public void OpenShop(uint grafter, uint bearer)
    {
        _bearer = bearer == 0 ? _session.ControlledId : bearer;
        _grafter = grafter;
        _shop = null;
        _workshops = false;
        _data = GraftOffers.Empty;
        _note.Visible = false;
        Ask();
        if (Position == Vector2.Zero) Position = ((GetViewportRect().Size - Size) / 2).Floor();
        Visible = true;
        MoveToFront();
    }

    void OnShopNotify(OpenWinter.Net.NotifyMessage m)
    {
        using var doc = JsonDocument.Parse(m.Json);
        var d = doc.RootElement;
        if (m.Kind == ShopPanelKind) { OpenShop(U(d, "grafter"), U(d, "bearer")); return; }
        ReceiveShop(ParseShop(d));
    }

    /// <summary>Shows a commission offer (also used by the screenshot run with a made-up one).</summary>
    public void ReceiveShop((GraftOffers Offers, Shop Shop) data)
    {
        _grafter = data.Shop.Grafter;
        _shop = data.Shop;
        _workshops = false;
        Receive(data.Offers);
    }

    static uint U(JsonElement d, string n) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetUInt32(out var u) ? u : 0;
    static int N(JsonElement d, string n, int dflt = 0) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : dflt;
    static string T(JsonElement d, string n) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static bool B(JsonElement d, string n) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>The graft-shop-offers notify as the panel's offers (the price where the maker's gold would be, no experience) and the shop's own facts.</summary>
    public static (GraftOffers Offers, Shop Shop) ParseShop(JsonElement d)
    {
        var offers = new List<GraftOffers.Offer>();
        if (d.TryGetProperty("offers", out var os) && os.ValueKind == JsonValueKind.Array)
            foreach (var o in os.EnumerateArray())
                offers.Add(new GraftOffers.Offer(N(o, "graft", -1), T(o, "label"), T(o, "name"), T(o, "kind"), T(o, "slot"), N(o, "hp"),
                    N(o, "price"), 0, 0, N(o, "hours"), N(o, "code"), -1, 0, !(o.TryGetProperty("suits", out var s) && s.ValueKind == JsonValueKind.False)));
        var worn = new List<GraftOffers.Worn>();
        var remove = new Dictionary<int, int>();
        if (d.TryGetProperty("worn", out var ws) && ws.ValueKind == JsonValueKind.Array)
            foreach (var w in ws.EnumerateArray())
            {
                int graft = N(w, "graft", -1);
                worn.Add(new GraftOffers.Worn(graft, T(w, "label"), T(w, "name"), T(w, "slot"), N(w, "hp"), 0, T(w, "kind")));
                remove[graft] = N(w, "removePrice");
            }
        var sorted = offers.Select((o, i) => (o, i)).OrderBy(x => x.o.Ready ? 0 : 1).ThenBy(x => x.i).Select(x => x.o).ToList();
        var data = new GraftOffers(U(d, "bearer"), d.TryGetProperty("gold", out var g) && g.TryGetInt64(out var gl) ? gl : 0, 0, false,
            N(d, "job", -1), B(d, "removal"), sorted, worn);
        return (data, new Shop(U(d, "grafter"), T(d, "name"), B(d, "mine"), B(d, "working"), N(d, "hoursLeft"), N(d, "hoursAll"), remove));
    }

    /// <summary>Refusals that read differently when someone else does the work (empty: as in the grafter's own panel).</summary>
    static string ShopReason(int code) => code switch
    {
        -7 => "You do not carry enough gold to pay for it.",
        -9 => "This grafter is already working on another graft.",
        -10 => "You are too far from the grafter.",
        _ => "",
    };

    /// <summary>The work under way at this grafter: how far on and its buttons (when it is the player's), or that the grafter is busy.</summary>
    void ShopJob()
    {
        if (_shop is not { } shop || _data.Job < 0) return;
        if (!shop.Mine)
        {
            _job.AddChild(Line(UiLanguage.T("This grafter is already working on another graft."), Palette.Warning, Ui.TextStyle.Body));
            return;
        }
        string what = _data.Offers.FirstOrDefault(o => o.Graft == _data.Job) is { } offer ? GraftName(offer.Name, offer.Label)
            : _data.WornGrafts.FirstOrDefault(g => g.Graft == _data.Job) is { } worn ? GraftName(worn.Name, worn.Label) : $"#{_data.Job}";
        int all = Math.Max(1, shop.HoursAll), done = Math.Max(0, shop.HoursAll - shop.HoursLeft);
        _job.AddChild(Line(_data.Removal
            ? UiLanguage.F("{0} is taking out {1}: {2} of {3} hours.", shop.Name, what, done, all)
            : UiLanguage.F("{0} is working on your graft: {1} of {2} hours.", shop.Name, done, all) + "  ·  " + what, Palette.Warning, Ui.TextStyle.Body));
        var bar = new Bar { Fill = Palette.Warning.Darkened(0.3f), FillTop = Palette.Warning, ShowTrail = false, ShowText = false, Radius = 4, CustomMinimumSize = new Vector2(0, 8) };
        bar.Set(done, all);
        _job.AddChild(bar);
        if (!shop.Working) _job.AddChild(Line(UiLanguage.T("The grafter has stopped: ask them to sit down to the work again."), Palette.TextSecondary));
        var buttons = Ui.HBox(Palette.Space2);
        _job.AddChild(buttons);
        var resume = Ui.Button(UiLanguage.T("Ask them to sit down to the work"), () => _session.Request("graft-shop-resume", new { grafter = _grafter }));
        resume.Name = "GraftShopResume";
        resume.Disabled = shop.Working;
        buttons.AddChild(resume);
        var wait = Ui.Button(UiLanguage.T("Wait"), () => _session.Request("graft-shop-wait", new { grafter = _grafter }));
        wait.Name = "GraftShopWait";
        wait.TooltipText = UiLanguage.T("Let the time pass while the grafter works (alone and out of a fight).");
        buttons.AddChild(wait);
        var cancel = Ui.Ghost(UiLanguage.T("Cancel the commission"), () => Dialogs.Confirm(this, UiLanguage.T("Cancel the commission"),
            UiLanguage.T("The part of the price not yet worked is paid back."), UiLanguage.T("Cancel the commission"),
            () => _session.Request("graft-shop-cancel", new { grafter = _grafter }), danger: true));
        cancel.Name = "GraftShopCancel";
        buttons.AddChild(cancel);
    }

    /// <summary>What a commission costs, as words (for the confirmation): the price paid now, the hit points, the hours.</summary>
    static string ShopCost(GraftOffers.Offer o)
    {
        var parts = new List<string> { UiLanguage.F("{0} gold, paid now", o.Gold) };
        if (o.HitPoints > 0) parts.Add(UiLanguage.F("{0} hit points given up", o.HitPoints));
        if (o.Hours > 0) parts.Add(UiLanguage.F("{0} hours of work", o.Hours));
        return string.Join("  ·  ", parts);
    }

    Button ShopCommissionButton(GraftOffers.Offer o, string name)
    {
        var start = Ui.Primary(UiLanguage.T("Commission"), () => Dialogs.Confirm(this, UiLanguage.F("Commission {0}?", name),
            ShopCost(o),
            UiLanguage.T("Commission"), () => _session.Request("graft-commission", new { grafter = _grafter, bearer = _bearer, graft = o.Graft })));
        start.Name = $"GraftCommission{o.Graft}";
        start.TooltipText = UiLanguage.T("Commission this graft");
        start.CustomMinimumSize = new Vector2(96, 40);
        start.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        start.Disabled = !o.Ready;
        return start;
    }

    /// <summary>The paid "take it out" of a worn graft; none when this grafter does not work that graft.</summary>
    Button? ShopRemoveButton(GraftOffers.Worn g)
    {
        if (_shop is not { } shop || !shop.RemovePrice.TryGetValue(g.Graft, out int price) || price <= 0) return null;
        string name = GraftName(g.Name, g.Label);
        var remove = Ui.Ghost(UiLanguage.F("Take out ({0} gold)", price), () => Dialogs.Confirm(this, UiLanguage.T("Have this graft taken out"),
            UiLanguage.F("{0} takes out {1} for {2} gold.", shop.Name, name, price), UiLanguage.T("Take out"),
            () => _session.Request("graft-shop-remove", new { grafter = _grafter, bearer = _bearer, graft = g.Graft })));
        remove.Name = $"GraftShopRemove{g.Graft}";
        remove.TooltipText = UiLanguage.T("Have this graft taken out");
        remove.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        remove.Disabled = _data.Job >= 0 || price > _data.Gold;
        if (_data.Job >= 0) remove.TooltipText = UiLanguage.T("This grafter is already working on another graft.");
        else if (price > _data.Gold) remove.TooltipText = UiLanguage.T("You do not carry enough gold to pay for it.");
        return remove;
    }

    /// <summary>A graft-result in commission mode: what happened, then the offers again.</summary>
    void ShopResult(JsonElement d)
    {
        int code = N(d, "code", 1), gold = N(d, "gold");
        string op = T(d, "op");
        bool ok = code == GraftOffers.Ok || op == "refund";
        string text = !ok ? Reason(code, -1) : op switch
        {
            "commission" => UiLanguage.T("The grafter has taken the commission and begun the work."),
            "remove" => UiLanguage.T("The grafter has begun taking the graft out."),
            "cancel" => UiLanguage.F("Commission cancelled: {0} gold returned.", gold),
            "resume" => UiLanguage.T("The grafter sits down to the work."),
            "wait" => UiLanguage.T("You wait while the grafter works."),
            "refund" => UiLanguage.F("The work was left too long: {0} gold returned.", gold),
            _ => UiLanguage.T("Done."),
        };
        Say(text, ok ? Palette.Success : Palette.Danger);
        if (Visible && op != "offers") Ask();   // "offers" is the answer to asking (the grafter is gone): asking again would loop
    }
}
