using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// 种族的选择（需求 457，J，FORK_API 105，docs/FORK_API.md「种族的选择」）：原书有些种族特性是「建角时从几项里挑」
/// （蠹灵角质挑一种能量、费伊里的类法术能力、阿瓦瑞刺剑或长剑熟练）。问 race-pick-list {}，选 race-pick {group, feat}
/// （feat −1＝就这样定下；不行时服务端回一行讯息），两者都回通知 race-picks {tabletop, groups:[{group, name, count, min,
/// noneLA, picked:[专长], finished, options:[{feat, name}]}]}。选满 count 个或定下就不能再改；一个都不选就定下而 noneLA
/// 有填时等级调整加上它（先确认）。经典规则每组全给，不用选。角色面板换角色时问一次，有组才出「种族选择」按钮，
/// 有没定下的就亮起来。
/// </summary>
public partial class RacePickWindow : UiTheme.Window
{
    public const string Kind = "race-picks";

    public static RacePickWindow? Instance { get; private set; }

    public sealed record Option(int Feat, string Name);
    public sealed record Group(string Id, string Name, int Count, int Min, int NoneLA, List<int> Picked, bool Finished, List<Option> Options)
    {
        public bool Pending => !Finished;
        public bool CanSettle => !Finished && Picked.Count >= Min;
    }

    /// <summary>The server's last answer (empty: the race leaves nothing to choose).</summary>
    public static List<Group> Groups { get; private set; } = [];
    public static bool Tabletop { get; private set; } = true;
    public static event Action? Changed;
    public static bool Any => Groups.Count > 0;
    public static bool AnyPending => Tabletop && Groups.Any(g => g.Pending);

    ClientSession _session = null!;
    VBoxContainer _body = null!;

    static string Str(JsonElement d, string n) => d.TryGetProperty(n, out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ValueKind == JsonValueKind.Number ? v.ToString() : "" : "";
    static int Int(JsonElement d, string n, int dflt = 0) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : dflt;

    /// <summary>Takes a race-picks notice into the cache (window or not).</summary>
    public static void Take(NotifyMessage m)
    {
        if (m.Kind != Kind) return;
        using var d = JsonDocument.Parse(m.Json);
        Groups = Parse(d.RootElement, out bool tabletop);
        Tabletop = tabletop;
        Changed?.Invoke();
        if (Instance != null && IsInstanceValid(Instance) && Instance.Visible) Instance.Rebuild();
    }

    public static List<Group> Parse(JsonElement r, out bool tabletop)
    {
        tabletop = !(r.TryGetProperty("tabletop", out var t) && t.ValueKind == JsonValueKind.False);
        var list = new List<Group>();
        if (!r.TryGetProperty("groups", out var gs) || gs.ValueKind != JsonValueKind.Array) return list;
        foreach (var g in gs.EnumerateArray())
        {
            var options = new List<Option>();
            if (g.TryGetProperty("options", out var os) && os.ValueKind == JsonValueKind.Array)
                foreach (var o in os.EnumerateArray()) options.Add(new Option(Int(o, "feat", -1), Str(o, "name")));
            var picked = new List<int>();
            if (g.TryGetProperty("picked", out var ps) && ps.ValueKind == JsonValueKind.Array)
                foreach (var p in ps.EnumerateArray()) if (p.TryGetInt32(out var f)) picked.Add(f);
            int count = Math.Max(1, Int(g, "count", 1));
            list.Add(new Group(Str(g, "group"), Str(g, "name"), count, Math.Clamp(Int(g, "min", count), 0, count), Int(g, "noneLA"), picked,
                g.TryGetProperty("finished", out var fin) && fin.ValueKind == JsonValueKind.True, options));
        }
        return list;
    }

    public static RacePickWindow Create(ClientSession session)
    {
        var w = Create<RacePickWindow>(UiLanguage.T("Racial choices"), new Vector2(560, 620), "character");
        w._session = session;
        w.MinSize = new Vector2(440, 260);
        w.MaxSize = new Vector2(1000, 1200);
        w.AddResizeHandle();
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._body = Ui.VBox(Palette.Space3);
        w._body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._body);
        w.Body.AddChild(scroll);
        w.TreeExiting += () => { if (Instance == w) Instance = null; };
        Instance = w;
        return w;
    }

    /// <summary>Opens the window under <paramref name="host"/> (made once) and asks again.</summary>
    public static void Show(Node host, ClientSession session)
    {
        if (Instance == null || !IsInstanceValid(Instance)) { var w = Create(session); host.AddChild(w); }
        session.Request("race-pick-list", new { });
        Instance!.Rebuild();
        if (Instance.Position == Vector2.Zero) Instance.Position = ((Instance.GetViewportRect().Size - Instance.Size) / 2).Floor();
        Instance.Visible = true;
        Instance.MoveToFront();
    }

    string FeatName(int feat)
    {
        var res = _session.Content?.Resources;
        if (res == null) return $"#{feat}";
        return uint.TryParse(res.TwoDA("feat").Get(feat, "FEAT"), out var strref) && res.Talk?.Get(strref) is { Length: > 0 } s ? NwnText.Strip(s) : $"#{feat}";
    }

    string Name(Option o) => o.Name.Length > 0 ? o.Name : FeatName(o.Feat);

    public void Rebuild()
    {
        if (!IsInstanceValid(_body)) return;
        foreach (var c in _body.GetChildren()) { _body.RemoveChild(c); c.QueueFree(); }
        var intro = Ui.Text(Tabletop
            ? "Some racial traits are chosen from a few: your race's choices are below. A finished choice cannot be changed."
            : "Classic rules: every option of each choice is yours, nothing to pick.", Ui.TextStyle.Caption, Palette.TextSecondary);
        intro.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        intro.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _body.AddChild(intro);
        if (!Any) { _body.AddChild(Ui.Text("Nothing to choose: your race leaves no choice.", Ui.TextStyle.Body, Palette.TextMuted)); return; }
        foreach (var g in Groups) _body.AddChild(Card(g));
    }

    Control Card(Group g)
    {
        bool open = Tabletop && !g.Finished;
        var card = new PanelContainer { Name = $"RacePick_{g.Id}" };
        card.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg2, Palette.Radius, open ? Palette.AccentBright : Palette.Line, 1, 12, 10));
        var box = Ui.VBox(6);
        card.AddChild(box);
        var head = Ui.HBox(8);
        box.AddChild(head);
        var title = Ui.Text(g.Name.Length > 0 ? g.Name : g.Id, Ui.TextStyle.Strong);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        head.AddChild(Ui.Text(!Tabletop ? "All given" : g.Finished ? "Settled" : "To choose", Ui.TextStyle.Caption, open ? Palette.AccentBright : Palette.Success));

        if (Tabletop)
        {
            string rule = g.Min == g.Count ? UiLanguage.F("Choose {0}.", g.Count)
                : g.Min == 0 ? UiLanguage.F("Choose up to {0}; you may also take none.", g.Count)
                : UiLanguage.F("Choose {0} to {1}.", g.Min, g.Count);
            if (g.NoneLA > 0) rule += "  " + UiLanguage.F("Taking none raises your level adjustment by {0}.", g.NoneLA);
            var r = Ui.Text(rule, Ui.TextStyle.Caption, Palette.TextSecondary);
            r.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            r.CustomMinimumSize = new Vector2(300, 0);
            box.AddChild(r);
            if (g.Finished && g.Picked.Count == 0)
                box.AddChild(Ui.Text(g.NoneLA > 0 ? UiLanguage.F("Settled with none: level adjustment +{0}.", g.NoneLA) : UiLanguage.T("Settled with none."), Ui.TextStyle.Body, Palette.TextSecondary));
        }

        foreach (var o in g.Options)
        {
            bool have = !Tabletop || g.Picked.Contains(o.Feat);
            var row = Ui.HBox(8);
            var l = Ui.Text((have ? "✓  " : "") + Name(o), Ui.TextStyle.Body, have ? Palette.Success : Palette.Text);
            l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            l.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            row.AddChild(l);
            if (open && !have)
            {
                var b = Ui.Button("Choose", () => _session.Request("race-pick", new { group = g.Id, feat = o.Feat }));
                b.Name = $"RacePick_{g.Id}_{o.Feat}";
                b.Disabled = g.Picked.Count >= g.Count;
                row.AddChild(b);
            }
            box.AddChild(row);
        }

        if (open && g.Count > 1 || open && g.Min == 0)
        {
            var settle = Ui.Primary("Settle it like this", () =>
            {
                void Go() => _session.Request("race-pick", new { group = g.Id, feat = -1 });
                if (g.Picked.Count == 0 && g.NoneLA > 0)
                    Dialogs.Confirm(this, UiLanguage.T("Settle with none?"), UiLanguage.F("Your level adjustment goes up by {0}, and the choice cannot be changed.", g.NoneLA),
                        UiLanguage.T("Settle it like this"), Go, danger: true);
                else Go();
            });
            settle.Name = $"RaceSettle_{g.Id}";
            settle.Disabled = !g.CanSettle;
            settle.TooltipText = g.CanSettle ? UiLanguage.T("Ends this choice: it cannot be changed afterwards.") : UiLanguage.F("Choose at least {0} first.", g.Min);
            box.AddChild(settle);
        }
        return card;
    }
}
