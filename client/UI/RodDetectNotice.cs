using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// 权杖的侦测结果（需求 397，J6；FORK_API 101、103）：通知 rod-detect。没有 kind＝侦测敌人
/// {count, nearest, list:[{id, bearing 正北顺时针度数, distance 米}]}（60 尺内敌意生物）；kind "metal"＝金属与矿物侦测，
/// 每项多 mass（磅）与 mineral。画面上方一张卡：共几个、最近几米，再逐项写方位（由 bearing 换成八方位）与距离，
/// 金属版加重量与「矿物」。12 秒后自己收起，也可以按关闭。
/// 小地图与大地图同时给每一项画一个闪动的圈 6 秒（MapView.Sense；知道那个物件就跟着它，不知道就用方位与距离推算）。
/// </summary>
public partial class RodDetectNotice : PanelContainer
{
    const float Wide = 400;
    const int MaxRows = 8;
    static readonly Color Rim = new("8fb7d8");

    public sealed record Hit(uint Id, double Bearing, double Distance, double Mass, bool Mineral);

    readonly bool _metal;
    readonly int _count;
    readonly double _nearest;
    readonly List<Hit> _hits;

    RodDetectNotice(bool metal, int count, double nearest, List<Hit> hits) { _metal = metal; _count = count; _nearest = nearest; _hits = hits; }

    public static void Watch(ClientSession session, Node over)
    {
        session.NotifyReceived += m =>
        {
            if (m.Kind == "rod-detect") Show(over, m, session);
            else if (m.Kind == "map-sense") Mark(m, session);
        };
    }

    /// <summary>Shows the card for a rod-detect notify (also --verify-rod-detect).</summary>
    public static void Show(Node over, NotifyMessage m, ClientSession? session = null)
    {
        using var doc = JsonDocument.Parse(m.Json);
        var d = doc.RootElement;
        static double Num(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
        bool metal = d.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String && k.GetString() == "metal";
        var hits = new List<Hit>();
        if (d.TryGetProperty("list", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var h in list.EnumerateArray())
                hits.Add(new Hit(h.TryGetProperty("id", out var id) && id.TryGetUInt32(out var u) ? u : 0, Num(h, "bearing"), Num(h, "distance"), Num(h, "mass"),
                    h.TryGetProperty("mineral", out var mi) && mi.ValueKind == JsonValueKind.True));
        int count = d.TryGetProperty("count", out var c) && c.TryGetInt32(out var n) ? n : hits.Count;
        // The minimap and the map mark each one for a few seconds (from where the player stands now).
        if (session?.Controlled is { } me)
            Map.MapView.Sense(hits.Select(h => (h.Id, h.Bearing, h.Distance)), new Vector2(me.Position.X, me.Position.Y), metal);
        over.GetNodeOrNull("RodDetectNotice")?.Free();
        over.AddChild(new RodDetectNotice(metal, count, Num(d, "nearest"), hits) { Name = "RodDetectNotice" });
    }

    /// <summary>map-sense {list:[{id, bearing, distance}]}（传古透视，需求 718）：只在小地图与大地图画圈，不出卡。</summary>
    static void Mark(NotifyMessage m, ClientSession session)
    {
        if (session.Controlled is not { } me) return;
        using var doc = JsonDocument.Parse(m.Json);
        if (!doc.RootElement.TryGetProperty("list", out var list) || list.ValueKind != JsonValueKind.Array) return;
        var hits = new List<(uint, double, double)>();
        foreach (var h in list.EnumerateArray())
            if (h.TryGetProperty("id", out var id) && id.TryGetUInt32(out var u))
                hits.Add((u, h.GetProperty("bearing").GetDouble(), h.GetProperty("distance").GetDouble()));
        Map.MapView.Sense(hits, new Vector2(me.Position.X, me.Position.Y), false);
    }

    /// <summary>A bearing (degrees clockwise from north) as one of eight directions.</summary>
    public static string Direction(double bearing)
    {
        int i = (int)Math.Round(((bearing % 360) + 360) % 360 / 45.0) % 8;
        return UiLanguage.T(new[] { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" }[i]);
    }

    public override void _Ready()
    {
        Theme = GameTheme.Theme;
        ZIndex = 91;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(Wide, 0);
        var frame = Styles.Box(new Color(0.04f, 0.06f, 0.08f, 0.95f), 8, Rim with { A = 0.7f }, 1, 18, 14);
        frame.BorderWidthTop = 3;
        AddThemeStyleboxOverride("panel", frame);
        AnchorLeft = AnchorRight = 0.5f;
        OffsetLeft = -Wide / 2; OffsetRight = Wide / 2; OffsetTop = 110;

        var column = Ui.VBox(Palette.Space2);
        AddChild(column);
        var head = Ui.HBox(Palette.Space2);
        column.AddChild(head);
        var title = Ui.Text(_metal ? "Metal and minerals sensed" : "Enemies sensed", Ui.TextStyle.Heading, Rim);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        head.AddChild(Ui.Ghost("Close", QueueFree));

        column.AddChild(Ui.Text(_count == 0
            ? UiLanguage.T(_metal ? "No metal or minerals within 30 feet." : "No enemies within 60 feet.")
            : UiLanguage.F("{0} in all, the nearest {1:0.#} m away", _count, _nearest), Ui.TextStyle.Body));
        foreach (var h in _hits.Take(MaxRows))
        {
            string line = UiLanguage.F("{0}, {1:0.#} m", Direction(h.Bearing), h.Distance);
            if (_metal) line += "   " + UiLanguage.F("{0:0.#} lb", h.Mass) + (h.Mineral ? "  ·  " + UiLanguage.T("mineral") : "");
            column.AddChild(Ui.Text(line, Ui.TextStyle.Small, Palette.TextSecondary));
        }
        if (_hits.Count > MaxRows) column.AddChild(Ui.Text(UiLanguage.F("and {0} more", _hits.Count - MaxRows), Ui.TextStyle.Caption, Palette.TextMuted));

        var timer = GetTree().CreateTimer(12);
        timer.Timeout += () => { if (IsInstanceValid(this)) QueueFree(); };
        Modulate = Colors.Transparent;
        CreateTween().TweenProperty(this, "modulate", Colors.White, 0.2);
    }
}
